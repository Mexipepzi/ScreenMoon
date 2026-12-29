// Zeichnet die Felder "KI" und "Benachrichtigungen" im Bildschirmschoner und legt ihre Knöpfe an.
// Copyright (C) 2026 Mexipepzi and contributors
// SPDX-License-Identifier: GPL-3.0-only

using System;
using System.Collections.Generic;
using System.Drawing;
using System.Windows.Forms;

namespace ScreenMoon
{

// Was die Felder vom Bildschirmschoner wissen müssen
class FeedView
{
    public bool Example;                                // Vorschau: Beispiele statt echter Nachrichten
    public Func<bool> Private = () => false;            // Passwort gesetzt und noch nicht eingegeben
    public Action<IntPtr> Open = h => { };              // Fenster über den Bildschirmschoner holen
}

static class Feed
{
    const int PageLines = 12;
    const float SmallSize = 0.74f;

    // Baut ein Feld von oben nach unten auf, danach wird es als Ganzes an seinen Platz geschoben
    class Sheet
    {
        public readonly ItemPainter.Block Block = new ItemPainter.Block();
        public readonly SceneItem Item;
        public readonly float Em, W;
        float y;
        public Sheet(SceneItem item, Size stage, float wide)
        {
            Item = item;
            Em = (float)(item.Size * Math.Min(stage.Height, stage.Width / 1.6));
            W = Em * wide;
        }
        public float Small { get { return Em * SmallSize; } }
        public void Gap(float em) { if (Block.Parts.Count > 0) y += em * Em; }

        // ganze Zeile; rechts steht zum Beispiel die Uhrzeit. Kind: M = normal, m = blasser
        public void Line(string text, float em, int font, bool pale, string right = "")
        {
            float side = right.Length == 0 ? 0 : ItemPainter.TextWidth(font, right) * em;
            Block.Parts.Add(new ItemPainter.Part { Kind = pale ? 'm' : 'M', Text = text, Em = em, Font = font, Y = y, W = W - (side > 0 ? side + em : 0) });
            if (side > 0) Block.Parts.Add(new ItemPainter.Part { Kind = 'm', Text = right, Em = em, Font = font, X = W - side, Y = y, W = side * 1.05f });
            y += em * ItemPainter.LineHeight(font);
        }

        float x, rowHigh;
        public void Button(string id, string text, bool guarded, Action click, bool wide = false)
        {
            float em = Small, h = em * 2, w = wide ? W : Math.Min(W, ItemPainter.TextWidth(Item.SmallFont, text) * em + em * 1.6f);
            if (x > 0 && x + w > W) EndRow();
            Block.Parts.Add(new ItemPainter.Part { Kind = 'A', Id = id, Text = text, Em = em, Font = Item.SmallFont, X = x, Y = y, W = w, H = h, Click = click, Guarded = guarded, Value = wide ? 1 : 0 });
            x += w + em * 0.6f;
            rowHigh = h;
        }
        public void EndRow() { if (x > 0) y += rowHigh + Small * 0.5f; x = 0; }

        public ItemPainter.Block Finish(Size stage)
        {
            EndRow();
            if (Block.Parts.Count == 0) return Block;
            float pad = Em * (Item.Back.A > 0 ? 0.8f : 0.2f), left = (float)(Item.X * stage.Width) - W / 2, top = (float)(Item.Y * stage.Height) - y / 2;
            Block.Box = new RectangleF(left - pad, top - pad, W + 2 * pad, y + 2 * pad);
            var key = new System.Text.StringBuilder();
            foreach (var p in Block.Parts)
            {
                p.X += left;
                p.Y += top;
                key.Append(p.Kind).Append(p.Id).Append('\t').Append(p.Text).Append(p.Click == null).Append('\n');
            }
            Block.Key = key.ToString();
            return Block;
        }
    }

    public static ItemPainter.Block Build(SceneItem it, Size stage, FeedView view)
    {
        return it.Notices ? BuildNotices(it, stage, view) : BuildAgents(it, stage, view);
    }

    // ---------- Text in Zeilen
    static readonly Dictionary<string, List<string>> wrapped = new Dictionary<string, List<string>>();

    // em = Zeichenbreite 1, wide = verfügbare Breite in em. Lange Wörter (Pfade, Befehle) werden umgebrochen, nichts fällt weg.
    internal static List<string> Wrap(string text, int font, float wide)
    {
        string key = font + "|" + wide + "|" + text;
        List<string> lines;
        if (wrapped.TryGetValue(key, out lines)) return lines;
        lines = new List<string>();
        foreach (var raw in text.Split('\n'))
        {
            int start = 0, space = -1;
            float w = 0;
            for (int i = 0; i < raw.Length; i++)
            {
                w += ItemPainter.TextWidth(font, raw[i].ToString());
                if (w > wide && i > start)
                {
                    int cut = space > start ? space + 1 : char.IsLowSurrogate(raw[i]) && i - 1 > start ? i - 1 : i;
                    lines.Add(raw.Substring(start, cut - start));
                    start = cut;
                    space = -1;
                    w = ItemPainter.TextWidth(font, raw.Substring(start, i - start + 1));
                }
                if (raw[i] == ' ') space = i;
            }
            lines.Add(raw.Substring(start));
        }
        if (wrapped.Count > 60) wrapped.Clear();
        return wrapped[key] = lines;
    }

    static string Clock(DateTime t) { return Local.Time(t, Local.Culture()); }

    // ---------- Benachrichtigungen
    static ItemPainter.Block BuildNotices(SceneItem it, Size stage, FeedView view)
    {
        var s = new Sheet(it, stage, 17);
        var list = view.Example ? Notices.Example() : Notices.Get();
        if (list.Count == 0)
        {
            // sonst sucht man den Fehler vergeblich
            if (!view.Example && (Notices.State == Notices.Access.Denied || Notices.State == Notices.Access.Missing)) s.Line(Lang.T("Kein Zugriff auf Benachrichtigungen"), s.Small, it.SmallFont, true);
            return s.Finish(stage);
        }
        if (!it.Words || (!it.Wind && view.Private()))
        {
            // nur, von welchem Programm und wie viele
            var apps = new List<KeyValuePair<string, int>>();
            foreach (var n in list)
            {
                int i = apps.FindIndex(a => a.Key == n.App);
                if (i < 0) apps.Add(new KeyValuePair<string, int>(n.App, 1)); else apps[i] = new KeyValuePair<string, int>(n.App, apps[i].Value + 1);
            }
            for (int i = 0; i < apps.Count && i < it.Precision; i++) s.Line(apps[i].Key.Length == 0 ? "Windows" : apps[i].Key, s.Em, it.Font, false, apps[i].Value.ToString());
            return s.Finish(stage);
        }
        for (int i = 0; i < list.Count && i < it.Precision; i++)
        {
            var n = list[i];
            s.Gap(0.7f);
            s.Line(n.App, s.Small, it.SmallFont, true, Clock(n.Time));
            if (n.Title.Length > 0) s.Line(n.Title, s.Em, it.Font, false);
            if (n.Text.Length == 0) continue;
            var lines = Wrap(n.Text, it.SmallFont, s.W / s.Small);
            for (int k = 0; k < lines.Count && k < 2; k++) s.Line(lines[k].TrimEnd() + (k == 1 && lines.Count > 2 ? " …" : ""), s.Small, it.SmallFont, false);
        }
        return s.Finish(stage);
    }

    // ---------- KI
    static int shown, seen;             // gezeigte Meldung; seen = bis zu dieser Seite wurde sie gelesen
    static DateTime since;
    internal static double Settle = 0.7;        // so lange steht eine Rückfrage schon da, bevor ERLAUBEN geht, sonst träfe ein Klick die falsche

    static AgentCard Pick(List<AgentCard> cards)
    {
        var card = cards.Find(c => c.Id == shown);
        if (card == null || (!card.Asks && cards[0].Asks)) card = cards[0];        // eine neue Rückfrage geht vor
        if (card.Id != shown) Show(card);
        return card;
    }

    static void Show(AgentCard card) { shown = card.Id; since = DateTime.UtcNow; seen = 0; card.Page = 0; }

    static ItemPainter.Block BuildAgents(SceneItem it, Size stage, FeedView view)
    {
        var s = new Sheet(it, stage, 21);
        var cards = view.Example ? Agents.Example() : Agents.All(it.Words);
        if (cards.Count > 0)
        {
            if (!view.Example && !it.Wind && view.Private())
            {
                int asks = cards.FindAll(c => c.Asks).Count;
                s.Line("Claude Code", s.Small, it.SmallFont, true, Clock(cards[0].Time));
                s.Line(asks > 0 ? Lang.T("Wartet auf deine Antwort") + (asks > 1 ? " (" + asks + ")" : "") : Lang.T("Ist fertig"), s.Em, it.Font, false);
                s.Gap(0.4f);
                s.Button("ki-zeigen", Lang.T("ANZEIGEN"), true, () => { });
                s.EndRow();
            }
            else Card(s, view.Example ? cards[0] : Pick(cards), cards, view);
        }
        var apps = !it.Range ? new List<KeyValuePair<string, IntPtr>>()
            : view.Example ? new List<KeyValuePair<string, IntPtr>> { new KeyValuePair<string, IntPtr>("ChatGPT", IntPtr.Zero), new KeyValuePair<string, IntPtr>("Claude", IntPtr.Zero) } : AgentWindows.Apps();
        if (apps.Count > 0)
        {
            s.Gap(0.3f);
            foreach (var a in apps) { var window = a.Value; s.Button("ki-app-" + a.Key, a.Key + " ↗", true, () => view.Open(window)); }
        }
        return s.Finish(stage);
    }

    static void Card(Sheet s, AgentCard card, List<AgentCard> cards, FeedView view)
    {
        var it = s.Item;
        int at = cards.IndexOf(card);
        string id = "ki-" + card.Id + "-";
        s.Line("Claude Code" + (card.Project.Length > 0 ? " · " + card.Project : ""), s.Small, it.SmallFont, true, (cards.Count > 1 ? at + 1 + "/" + cards.Count + "   " : "") + Clock(card.Time));

        float room = s.W / s.Small;
        var question = card.Question;
        string head = question != null ? question.Text : card.Asks ? Lang.T("Darf Claude {0} benutzen?", card.Tool) : Lang.T("Ist fertig");
        foreach (var l in Wrap(head, it.Font, s.W / s.Em)) s.Line(l, s.Em, it.Font, false);
        if (card.Title.Length > 0) foreach (var l in Wrap(card.Title, it.SmallFont, room)) s.Line(l, s.Small, it.SmallFont, true);

        // Erst wenn der ganze Text zu sehen war, lässt er sich erlauben
        var lines = question != null || card.Text.Length == 0 ? new List<string>() : Wrap(card.Text, it.SmallFont, room);
        int pages = Math.Max(1, (lines.Count + PageLines - 1) / PageLines);
        card.Page = Math.Min(card.Page, pages - 1);
        if (!view.Example) seen = Math.Max(seen, card.Page);
        if (lines.Count > 0) s.Gap(0.3f);
        for (int i = card.Page * PageLines; i < lines.Count && i < (card.Page + 1) * PageLines; i++) s.Line(lines[i], s.Small, it.SmallFont, false);
        s.Gap(0.5f);

        bool ready = view.Example || (DateTime.UtcNow - since).TotalSeconds >= Settle;
        if (question != null)
        {
            for (int i = 0; i < question.Options.Count; i++)
            {
                var o = question.Options[i];
                string mark = question.Many ? (card.Marked.Contains(o.Key) ? "[x] " : "[ ] ") : "";
                s.Button(id + card.Answers.Count + "-" + i, mark + o.Key, true, ready ? () => { Agents.Choose(card, o.Key); if (!question.Many) since = DateTime.UtcNow; } : (Action)null, true);
                s.EndRow();
                foreach (var l in Wrap(o.Value, it.SmallFont, room)) if (l.Length > 0) s.Line(l, s.Small, it.SmallFont, true);
                if (o.Value.Length > 0) s.Gap(0.4f);
            }
            if (question.Many) s.Button(id + card.Answers.Count + "-ok", "OK", true, ready && card.Marked.Count > 0 ? () => { Agents.ChooseMarked(card); since = DateTime.UtcNow; } : (Action)null);
        }
        else if (card.Asks)
        {
            s.Button(id + "ja", Lang.T("ERLAUBEN"), true, ready && (view.Example || seen >= pages - 1) ? () => Agents.Allow(card) : (Action)null);
            s.Button(id + "nein", Lang.T("ABLEHNEN"), true, ready ? () => Agents.Deny(card) : (Action)null);
        }
        if (pages > 1) s.Button(id + "seite", Lang.T("SEITE") + " " + (card.Page + 1) + "/" + pages, false, () => card.Page = (card.Page + 1) % pages);
        if (!view.Example)
        {
            IntPtr window = AgentWindows.For(card);
            if (window != IntPtr.Zero) s.Button(id + "fenster", Lang.T("ÖFFNEN") + " ↗", true, () => view.Open(window));
            if (!card.Asks) s.Button(id + "weg", Lang.T("GELESEN"), false, () => Agents.Remove(card));
        }
        if (cards.Count > 1) s.Button(id + "nächste", Lang.T("NÄCHSTE"), false, () => Show(cards[(at + 1) % cards.Count]));
        s.EndRow();
    }

    // ---------- Zeichnen
    public static void Draw(Graphics g, SceneItem it, ItemPainter.Part p, Brush brush, string hot)
    {
        var font = ItemPainter.Get(p.Font, p.Em);
        float line = font.GetHeight(g) * 1.1f, lift = ItemPainter.Lift(p.Font) * p.Em;
        using (var f = new StringFormat(ItemPainter.Tight) { Trimming = StringTrimming.EllipsisCharacter })
        {
            if (p.Kind != 'A')
            {
                using (var pale = new SolidBrush(Color.FromArgb(150, it.Fore))) g.DrawString(p.Text, font, p.Kind == 'm' ? pale : brush, new RectangleF(p.X, p.Y + lift, p.W + p.Em * 0.3f, line), f);
                return;
            }
            bool on = p.Click != null, light = on && p.Id == hot;
            using (var ink = new SolidBrush(Color.FromArgb(on ? 255 : 90, it.Fore)))
            {
                using (var pen = new Pen(ink.Color, Math.Max(1, p.Em * 0.07f))) g.DrawRectangle(pen, p.X, p.Y, p.W, p.H);
                if (light) using (var fill = new SolidBrush(Color.FromArgb(60, it.Fore))) g.FillRectangle(fill, p.X, p.Y, p.W, p.H);
                float pad = p.Em * 0.8f;
                f.LineAlignment = StringAlignment.Center;
                g.DrawString(p.Text, font, ink, new RectangleF(p.X + pad, p.Y, p.W - 1.5f * pad, p.H), f);
            }
        }
    }
}

}
