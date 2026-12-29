// Zeichnet die Felder "KI" und "Benachrichtigungen" im Bildschirmschoner und legt ihre Knöpfe an.
// Copyright (C) 2026 Mexipepzi and contributors
// SPDX-License-Identifier: GPL-3.0-only

using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace ScreenMoon
{

// Was die Felder vom Bildschirmschoner wissen müssen
class FeedView
{
    public bool Example;                                // Vorschau: Beispiele statt echter Nachrichten
    public Func<bool> Private = () => false;            // Passwort gesetzt und noch nicht eingegeben
    public Action<IntPtr> Open = h => { };              // Fenster über den Bildschirmschoner holen
    public Action<Chat, bool> Write = (c, copy) => { };  // Nachricht tippen; true = in eine Kopie des Chats
    public Action<string, string> Launch = (n, path) => { };            // KI starten und ihr Fenster darüber holen
    public int From;                                    // erster Chat in der Liste, sie lässt sich blättern
    public bool Menu;                                   // UNTERHALTUNGEN ist aufgeklappt
    public string Starting = "";                        // wird gerade gestartet
    public string Writing;                              // in diesem Chat wird gerade getippt
    public string ChatId;                               // gewählter Chat, null = der neueste
    public float Scroll, High;                          // vom Ende aus nach oben, und wie hoch der Verlauf zuletzt war
}

static class Feed
{
    const int PageLines = 12;
    const float SmallSize = 0.74f;

    // so sehen Flächen und Knöpfe aus, steht in Part.Value
    const int Card = 0, Bubble = 1, Inset = 2, Own = 3, Solid = 4;
    const int Quiet = 0, Strong = 1, Option = 2, Unticked = 3, Ticked = 4, Entry = 5;
    public const string EntryId = "ki-text";

    // Baut ein Feld von oben nach unten auf, danach wird es als Ganzes an seinen Platz geschoben
    class Sheet
    {
        struct Frame { public int At; public float Y, X, W, Widest, Pad; }

        public readonly ItemPainter.Block Block = new ItemPainter.Block();
        public readonly SceneItem Item;
        public readonly float Em;
        public float W { get; private set; }        // Platz in der Fläche, die gerade offen ist
        readonly float whole;
        readonly Stack<Frame> open = new Stack<Frame>();
        float left, y, widest;
        public readonly Size Stage;
        public bool Inside;                         // nie über den Rand des Bildschirms hinaus
        public bool Left;                           // Knöpfe links, auch bei Chatblasen
        public Sheet(SceneItem item, Size stage, float wide)
        {
            Stage = stage;
            Item = item;
            Em = (float)(item.Size * Math.Min(stage.Height, stage.Width / 1.6));
            whole = W = Em * wide;
        }
        public float High { get { return y; } }
        public float Small { get { return Em * SmallSize; } }
        public void Gap(float em) { if (Block.Parts.Count > 0) y += em * Em; }
        public void Narrow(float em) { W -= em * Em; }
        public void Indent(float em) { left += em * Em; W -= em * Em; }

        public void Open(float pad)
        {
            pad += Pixel(Item, Em) * 0.5f / Em;
            open.Push(new Frame { At = Block.Parts.Count, Y = y, X = left, W = W, Widest = widest, Pad = pad * Em });
            left += pad * Em;
            W -= 2 * pad * Em;
            y += pad * Em;
            widest = 0;
        }

        // narrow = nur so breit wie der Inhalt
        public void Close(int look, bool narrow)
        {
            EndRow();
            var f = open.Pop();
            y += f.Pad;
            float w = narrow ? Math.Min(f.W, widest + 2 * f.Pad) : f.W, px = Pixel(Item, Em);
            if (px > 0 && look != Inset)
            {
                // ganze Pixel, dann passt auch der Abstand zu dem, was folgt
                w = Math.Min((float)Math.Ceiling(w / px), (float)Math.Floor(f.W / px)) * px;
                y = f.Y + (float)Math.Ceiling((y - f.Y) / px) * px;
            }
            Block.Parts.Insert(f.At, new ItemPainter.Part { Kind = 'P', Text = "", Em = Em, X = f.X, Y = f.Y, W = w, H = y - f.Y, Value = look });
            left = f.X;
            W = f.W;
            widest = Math.Max(f.Widest, w);
            // eigene Nachrichten stehen rechts
            if (look == Own) for (int i = f.At; i < Block.Parts.Count; i++) Block.Parts[i].X += f.W - w;
        }

        // Ausschnitt mit eigenem Inhalt, der sich scrollen lässt
        public void Window(string key, List<ItemPainter.Part> inside, float content, float high, FeedView view)
        {
            high = Math.Min(high, content);
            float most = Math.Max(0, content - high);
            // wer gerade weiter oben liest, bleibt dort, wenn unten etwas dazukommt
            if (view.Scroll > 0 && view.High > 0 && content > view.High) view.Scroll += content - view.High;
            view.High = content;
            view.Scroll = Math.Max(0, Math.Min(view.Scroll, most));
            float from = content - high - view.Scroll;
            Block.Parts.Add(new ItemPainter.Part { Kind = 'V', Text = key + "/" + (int)from, Em = Em, X = left, Y = y, W = W, H = high, Inside = inside, Value = from, Content = content });
            widest = W;
            y += high;
        }

        // Kreis mit Anfangsbuchstaben links neben der letzten Zeile einer Blase
        public void Face(string name)
        {
            float d = Em * 1.7f;
            Block.Parts.Add(new ItemPainter.Part { Kind = 'O', Text = name.Length == 0 ? "?" : char.IsHighSurrogate(name[0]) && name.Length > 1 ? name.Substring(0, 2) : name.Substring(0, 1).ToUpperInvariant(), Em = Em * 0.85f, Font = Item.SmallFont, X = left - Em * 2.2f - Tail(Item, Em), Y = y - d, W = d, H = d, Value = FaceColor(name).ToArgb() });
        }

        // ganze Zeile; rechts steht zum Beispiel die Uhrzeit. Kind: M = normal, m = blasser
        public void Line(string text, float em, int font, bool pale, string right = "")
        {
            float side = right.Length == 0 ? 0 : ItemPainter.TextWidth(font, right) * em;
            Block.Parts.Add(new ItemPainter.Part { Kind = pale ? 'm' : 'M', Text = text, Em = em, Font = font, X = left, Y = y, W = W - (side > 0 ? side + em : 0) });
            if (side > 0) Block.Parts.Add(new ItemPainter.Part { Kind = 'm', Text = right, Em = em, Font = font, X = left + W - side, Y = y, W = side * 1.05f });
            widest = Math.Max(widest, side > 0 ? W : Math.Min(W, ItemPainter.TextWidth(font, text) * em));
            y += em * ItemPainter.LineHeight(font);
        }

        // Knöpfe stehen nebeneinander, bei Chatblasen rechts wie eigene Nachrichten
        float x, rowHigh;
        readonly List<ItemPainter.Part> row = new List<ItemPainter.Part>();
        void Place(ItemPainter.Part p)
        {
            if (x > 0 && x + p.W > W) EndRow();
            p.X = left + x;
            p.Y = y;
            Block.Parts.Add(p);
            row.Add(p);
            x += p.W + Small * 0.6f;
            rowHigh = p.H;
        }
        public void Button(string id, string text, bool guarded, Action click, int look = Quiet)
        {
            float em = Small;
            Place(new ItemPainter.Part { Kind = 'A', Id = id, Text = text, Em = em, Font = Item.SmallFont, W = Math.Min(W, ItemPainter.TextWidth(Item.SmallFont, text) * em + em * 2.4f), H = em * 2.4f, Click = click, Guarded = guarded, Value = look });
        }
        // Antwort zum Auswählen über die ganze Breite, darunter blasser ihre Beschreibung
        public void Choice(string id, string text, string note, Action click, int look)
        {
            float em = Small, wide = W / em - 2 - (look == Option ? 0 : 1.8f);
            var lines = Wrap(text, Item.SmallFont, wide);
            var more = note.Length == 0 ? new List<string>() : Wrap(note, Item.SmallFont, wide);
            Place(new ItemPainter.Part { Kind = 'A', Id = id, Text = string.Join("\n", lines.ToArray()), Note = string.Join("\n", more.ToArray()), Em = em, Font = Item.SmallFont, W = W, H = em * (1.1f + (lines.Count + more.Count) * ItemPainter.LineHeight(Item.SmallFont)), Click = click, Guarded = true, Value = look });
            EndRow();
        }
        // Feld zum Schreiben, getippt wird in ein echtes Textfeld darüber
        public void Field(string text, Action click)
        {
            Place(new ItemPainter.Part { Kind = 'A', Id = EntryId, Text = text, Em = Small, Font = Item.SmallFont, W = W, H = Small * 2.4f, Click = click, Guarded = true, Value = Entry });
            EndRow();
        }
        public void EndRow()
        {
            if (x > 0) y += rowHigh + Small * 0.6f;
            if (Item.Bubbles && !Left) foreach (var p in row) p.X += W - (x - Small * 0.6f);
            row.Clear();
            x = 0;
        }

        public ItemPainter.Block Finish(Size stage)
        {
            EndRow();
            if (Block.Parts.Count == 0) return Block;
            float pad = Em * 0.2f, dx = (float)(Item.X * stage.Width) - whole / 2, dy = (float)(Item.Y * stage.Height) - y / 2;
            if (Inside) dy = Math.Max(2 * pad, Math.Min(dy, stage.Height - y - 2 * pad));
            Block.Box = new RectangleF(dx - pad, dy - pad, whole + 2 * pad, y + 2 * pad);
            var key = new System.Text.StringBuilder();
            foreach (var p in Block.Parts)
            {
                p.X += dx;
                p.Y += dy;
                key.Append(p.Kind).Append(p.Id).Append('\t').Append(p.Text).Append('\t').Append(p.Note).Append(p.Value).Append(p.Click == null).Append('\n');
            }
            Block.Key = key.ToString();
            return Block;
        }
    }

    static readonly Color[] Faces = { Color.FromArgb(94, 129, 244), Color.FromArgb(38, 166, 154), Color.FromArgb(171, 104, 214), Color.FromArgb(229, 115, 115), Color.FromArgb(76, 155, 92), Color.FromArgb(214, 140, 50) };
    static Color FaceColor(string name)
    {
        if (name.StartsWith("Claude")) return Color.FromArgb(204, 112, 82);
        int n = 0;
        foreach (char ch in name) n = (n * 31 + ch) & 0xFFFF;
        return Faces[n % Faces.Length];
    }

    // Die Übersetzungen sind groß geschrieben wie im Fenster, auf den Knöpfen hier steht es normal
    static string Soft(string s)
    {
        s = Lang.T(s);
        return s.Substring(0, 1) + s.Substring(1).ToLower(Lang.Culture);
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
    static string When(DateTime t) { return t.Date == DateTime.Today ? Clock(t) : t.ToString("d", Local.Culture()) + " " + Clock(t); }

    // Eine Meldung: bei Chatblasen steht der Absender darüber, sonst in der Karte
    static void Message(Sheet s, string from, string right, Action body)
    {
        var it = s.Item;
        if (!it.Bubbles) { s.Line(from, s.Small, it.SmallFont, true, right); body(); return; }
        s.Line(from + (right.Length > 0 ? " · " + right : ""), s.Small * 0.9f, it.SmallFont, true);
        s.Gap(0.2f);
        s.Open(0.75f);
        body();
        s.Close(Bubble, true);
        s.Face(from);
    }

    static Sheet Start(SceneItem it, Size stage, float wide)
    {
        var s = new Sheet(it, stage, wide);
        if (it.Bubbles) s.Indent(2.2f + Tail(it, s.Em) / s.Em); else s.Open(1);
        return s;
    }

    static ItemPainter.Block Finish(Sheet s, Size stage)
    {
        if (s.Block.Parts.Count > 0 && !s.Item.Bubbles) s.Close(Card, false);
        return s.Finish(stage);
    }

    // ---------- Benachrichtigungen
    static ItemPainter.Block BuildNotices(SceneItem it, Size stage, FeedView view)
    {
        var s = Start(it, stage, it.Bubbles ? 20 : 19);
        var list = view.Example ? Notices.Example() : Notices.Get();
        if (list.Count == 0)
        {
            // sonst sucht man den Fehler vergeblich
            if (!view.Example && (Notices.State == Notices.Access.Denied || Notices.State == Notices.Access.Missing)) s.Line(Lang.T("Kein Zugriff auf Benachrichtigungen"), s.Small, it.SmallFont, true);
            return Finish(s, stage);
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
            for (int i = 0; i < apps.Count && i < it.Precision; i++)
            {
                string name = apps[i].Key.Length == 0 ? "Windows" : apps[i].Key, count = apps[i].Value.ToString();
                if (!it.Bubbles) { s.Line(name, s.Em, it.Font, false, count); continue; }
                s.Gap(0.4f);
                s.Open(0.6f);
                s.Line(name + "  " + count, s.Em, it.Font, false);
                s.Close(Bubble, true);
                s.Face(name);
            }
            return Finish(s, stage);
        }
        for (int i = 0; i < list.Count && i < it.Precision; i++)
        {
            var n = list[i];
            s.Gap(0.7f);
            Message(s, n.App.Length == 0 ? "Windows" : n.App, Clock(n.Time), () =>
            {
                if (n.Title.Length > 0) s.Line(n.Title, s.Em, it.Font, false);
                if (n.Text.Length == 0) return;
                var lines = Wrap(n.Text, it.SmallFont, s.W / s.Small);
                for (int k = 0; k < lines.Count && k < 2; k++) s.Line(lines[k].TrimEnd() + (k == 1 && lines.Count > 2 ? " …" : ""), s.Small, it.SmallFont, false);
            });
        }
        return Finish(s, stage);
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
        var s = Start(it, stage, it.Bubbles ? 23 : 22);
        bool hidden = !view.Example && !it.Wind && view.Private();
        // Im Chat steht die fertige Antwort schon
        var cards = view.Example ? it.Chat > 0 ? new List<AgentCard>() : Agents.Example() : Agents.All(it.Words && it.Chat == 0);
        if (it.Chat > 0 && !hidden)
        {
            ChatBox(s, view);
            if (cards.Count > 0) { s.EndRow(); s.Gap(0.7f); }
        }
        if (it.Chat > 0 && hidden && cards.Count == 0)
        {
            s.Line("Claude Code", s.Em, it.Font, false);
            s.Gap(0.4f);
            s.Button("ki-zeigen", Soft("ANZEIGEN"), true, () => { }, Strong);
            s.EndRow();
        }
        if (cards.Count > 0)
        {
            if (hidden)
            {
                int asks = cards.FindAll(c => c.Asks).Count;
                Message(s, "Claude Code", Clock(cards[0].Time), () => s.Line(asks > 0 ? Lang.T("Wartet auf deine Antwort") + (asks > 1 ? " (" + asks + ")" : "") : Lang.T("Ist fertig"), s.Em, it.Font, false));
                s.Gap(0.5f);
                s.Button("ki-zeigen", Soft("ANZEIGEN"), true, () => { }, Strong);
                s.EndRow();
            }
            else Show(s, view.Example ? cards[0] : Pick(cards), cards, view);
        }
        // Knöpfe zum Öffnen nur auf Wunsch
        var apps = !it.Range || view.Menu ? new List<KeyValuePair<string, IntPtr>>()
            : view.Example ? new List<KeyValuePair<string, IntPtr>> { new KeyValuePair<string, IntPtr>("ChatGPT", IntPtr.Zero), new KeyValuePair<string, IntPtr>("Claude", IntPtr.Zero) } : AgentWindows.Apps();
        foreach (var a in apps) { var window = a.Value; s.Button("ki-app-" + a.Key, Lang.T("{0} öffnen", a.Key), true, () => view.Open(window)); }
        return Finish(s, stage);
    }

    // ---------- Chat mit Claude Code
    static readonly float[] ChatHigh = { 0, 9, 15, 24 };       // klein, mittel, groß
    class Laid { public string Key; public List<ItemPainter.Part> Parts; public float High; }
    static readonly List<Laid> laid = new List<Laid>();         // fertig umgebrochene Verläufe, sonst rechnet jedes Bild alles neu

    static Laid Lay(Sheet s, Chat chat, Size stage)
    {
        var it = s.Item;
        string key = string.Join("|", new object[] { chat.Id, chat.Stamp, s.W, s.Em, it.Font, it.SmallFont, it.Bubbles, it.Form, it.Grain });
        var found = laid.Find(l => l.Key == key);
        if (found != null) return found;
        var all = new Sheet(it, stage, s.W / s.Em);
        float tail = Tail(it, s.Em) / s.Em, spare = all.W * 0.14f / s.Em;
        all.Indent(tail);
        foreach (var line in chat.Lines)
        {
            all.Gap(0.45f);
            if (line.Mine) all.Indent(spare); else all.Narrow(spare);
            all.Open(0.55f);
            foreach (var l in Wrap(line.Text, it.SmallFont, all.W / all.Small)) all.Line(l, all.Small, it.SmallFont, false);
            all.Close(line.Mine ? Own : Bubble, true);
            if (line.Mine) all.Indent(-spare); else all.Narrow(-spare);
        }
        found = new Laid { Key = key, Parts = all.Block.Parts, High = all.High };
        if (laid.Count > 5) laid.RemoveAt(0);
        laid.Add(found);
        return found;
    }

    static void ChatBox(Sheet s, FeedView view)
    {
        var it = s.Item;
        if (view.Menu) { ChatMenu(s, view); return; }
        string source = view.Example ? "" : Chats.Source;
        if (source.Length > 0) { Elsewhere(s, view, source); MenuButton(s, view); return; }
        var chats = view.Example ? Chats.Example() : Chats.List();
        if (!view.Example && Chats.Project.Length > 0) chats = chats.FindAll(c => c.Place == Chats.Project);
        if (chats.Count == 0)
        {
            s.Line(Lang.T("Noch kein Chat mit Claude Code auf diesem PC"), s.Small, it.SmallFont, true);
            s.Gap(0.4f);
            MenuButton(s, view);
            return;
        }
        view.ChatId = Chats.Follow(view.ChatId);
        int at = Math.Max(0, chats.FindIndex(c => c.Id == view.ChatId));
        var chat = chats[at];
        s.Line("Claude Code" + (chat.Project.Length > 0 ? " · " + chat.Project : ""), s.Small, it.SmallFont, true, When(chat.Changed));
        if (!view.Example) Chats.Show(chat);
        s.Gap(0.3f);
        var all = Lay(s, chat, s.Stage);
        s.Window(all.Key, all.Parts, all.High, ChatHigh[it.Chat] * s.Em, view);
        s.Gap(0.5f);

        bool working = !view.Example && Chats.Working(chat);
        string problem = view.Example ? "" : Chats.Problem(chat);
        if (problem.Length > 0) { foreach (var l in Wrap(problem, it.SmallFont, s.W / s.Small)) s.Line(l, s.Small, it.SmallFont, true); s.Gap(0.3f); }
        if (working) s.Field(Lang.T("Claude arbeitet …"), null);
        else if (view.Writing == chat.Id)
        {
            s.Field("", null);
            s.Gap(0.3f);
            s.Line(Lang.T("Enter sendet, Esc bricht ab."), s.Small, it.SmallFont, true);
            s.Gap(0.3f);
        }
        else if (!chat.Open) s.Field(Lang.T("Nachricht an Claude …"), () => view.Write(chat, false));
        else
        {
            s.Line(Lang.T("Dieser Chat ist auf dem PC noch offen."), s.Small, it.SmallFont, true);
            s.Gap(0.3f);
            IntPtr window = AgentWindows.For(chat.Parents, chat.Project);
            if (window != IntPtr.Zero) s.Button("ki-chat-fenster", Lang.T("Im Fenster antworten"), true, () => view.Open(window), Strong);
            s.Button("ki-chat-kopie", Lang.T("Als Kopie antworten"), true, () => view.Write(chat, true));
        }
        if (view.Writing != chat.Id) MenuButton(s, view);
    }

    static void MenuButton(Sheet s, FeedView view) { s.Button("ki-chats", Lang.T("Unterhaltungen"), true, () => { view.Menu = true; view.From = 0; }); }

    // Andere Programme zeigen ihre Chats nur selbst. Hier gibt es das Fenster dazu.
    static void Elsewhere(Sheet s, FeedView view, string name)
    {
        var it = s.Item;
        s.Line(name, s.Em, it.Font, false);
        s.Gap(0.2f);
        foreach (var l in Wrap(Lang.T("{0} zeigt seine Chats nur im eigenen Fenster. Dort kannst du lesen und schreiben.", name), it.SmallFont, s.W / s.Small)) s.Line(l, s.Small, it.SmallFont, true);
        s.Gap(0.4f);
        var window = AgentWindows.Apps().Find(a => a.Key == name).Value;
        bool popup = Popup.Browser() != null && AgentWindows.CanStart(name);
        if (view.Starting == name) s.Button("ki-chat-popup", Lang.T("Wird gestartet …"), true, null, Strong);
        else if (popup) s.Button("ki-chat-popup", Lang.T("Als Pop-up zeigen"), true, () => view.Launch(name, ""), Strong);
        if (window != IntPtr.Zero) s.Button("ki-chat-fenster", Lang.T("{0} öffnen", name), true, () => view.Open(window), popup ? Quiet : Strong);
        else if (!popup && view.Starting != name && AgentWindows.CanStart(name)) s.Button("ki-chat-fenster", Lang.T("{0} starten", name), true, () => view.Launch(name, ""), Strong);
    }

    // Welche KI, bei Claude welche Seite davon, welches Projekt, welcher Chat
    static void ChatMenu(Sheet s, FeedView view)
    {
        var it = s.Item;
        string source = Chats.Source;
        bool claude = source.Length == 0 || source == "Claude";
        Action<string> part = text => { s.EndRow(); s.Gap(0.25f); s.Line(text, s.Small, it.SmallFont, true); s.Gap(0.25f); };
        Action<string, string, bool, Action> pick = (id, text, on, click) => s.Button(id, text, false, click, on ? Strong : Quiet);
        Action<string, string> choose = (from, project) => { Chats.Choose(from, project); view.ChatId = null; view.Scroll = view.High = view.From = 0; };
        s.Left = true;
        s.Open(it.Bubbles ? 0.9f : 0);
        s.Line(Lang.T("Unterhaltungen"), s.Em, it.Font, false);
        s.Gap(0.4f);
        foreach (var n in AgentWindows.Names())
        {
            string name = n;
            pick("ki-quelle-" + name, name, name == "Claude" ? claude : name == source, () => { if (name != "Claude" || !claude) choose(name == "Claude" ? "" : name, Chats.Project); });
        }
        if (claude)
        {
            s.EndRow();
            pick("ki-teil-code", "Claude Code", source.Length == 0, () => choose("", Chats.Project));
            pick("ki-teil-app", Lang.T("Claude-App"), source.Length > 0, () => choose("Claude", Chats.Project));
        }
        if (claude)
        {
            // Diese Projekte liegen bei Claude. Hier gibt es nur den Weg in ihr Fenster.
            part(Lang.T("Claude-Projekte (als Pop-up)"));
            foreach (var l in Chats.Links) { var link = l; s.Button("ki-link-" + l.Path, view.Starting == l.Path ? Lang.T("Wird gestartet …") : Cut(l.Name, 24), true, view.Starting.Length > 0 ? (Action)null : () => view.Launch("Claude", link.Path)); }
            if (Chats.Links.Count == 0) foreach (var l in Wrap(Lang.T("Trägst du beim Gestalten unter CLAUDE-PROJEKTE ein."), it.SmallFont, s.W / s.Small)) s.Line(l, s.Small, it.SmallFont, true);
        }
        if (source.Length == 0)
        {
            var chats = Chats.List();
            part(Lang.T("Ordner auf diesem PC"));
            pick("ki-projekt-", Lang.T("Alle"), Chats.Project.Length == 0, () => choose("", ""));
            var projects = Chats.Newest(chats);
            foreach (var c in projects)
            {
                var project = c;
                // gleicher Name in zwei Ordnern: den darüber dazu
                string name = c.Project;
                if (projects.FindAll(o => o.Project == name).Count > 1) name = Agents.Folder(c.Folder.Substring(0, Math.Max(0, c.Folder.TrimEnd('\\', '/').LastIndexOfAny(new[] { '\\', '/' })))) + "/" + name;
                pick("ki-projekt-" + c.Place, Cut(name, 24), c.Place == Chats.Project, () => choose("", project.Place));
            }
            var mine = chats.FindAll(c => Chats.Project.Length == 0 || c.Place == Chats.Project);
            view.From = Math.Max(0, Math.Min(view.From, mine.Count - ListLines));
            int until = Math.Min(mine.Count, view.From + ListLines);
            s.EndRow();
            s.Gap(0.25f);
            s.Line(Lang.T("Chat"), s.Small, it.SmallFont, true, mine.Count > ListLines ? Lang.T("{0} bis {1} von {2}", view.From + 1, until, mine.Count) : "");
            s.Gap(0.25f);
            string now = Chats.Follow(view.ChatId) ?? (mine.Count > 0 ? mine[0].Id : "");
            for (int i = view.From; i < until; i++)
            {
                var c = mine[i];
                s.Choice("ki-chat-" + c.Id, Fit(c.Title, it.SmallFont, s.W / s.Small - 4), When(c.Changed) + (Chats.Project.Length == 0 && c.Project.Length > 0 ? " · " + c.Project : ""), () => { view.ChatId = c.Id; view.Scroll = view.High = 0; view.Menu = false; }, c.Id == now ? Ticked : Unticked);
            }
            if (mine.Count > ListLines)
            {
                s.Button("ki-neuere", Lang.T("Neuere"), false, view.From > 0 ? () => view.From -= ListLines : (Action)null);
                s.Button("ki-aeltere", Lang.T("Ältere"), false, until < mine.Count ? () => view.From += ListLines : (Action)null);
                s.EndRow();
            }
            // sonst sucht man sie hier vergeblich
            foreach (var l in Wrap(Lang.T("Chats aus der Cloud und normale Chats mit Claude gibt es nur unter Claude-App."), it.SmallFont, s.W / s.Small)) s.Line(l, s.Small, it.SmallFont, true);
            if (mine.Count == 0) s.Line(Lang.T("Noch kein Chat mit Claude Code auf diesem PC"), s.Small, it.SmallFont, true);
        }
        s.EndRow();
        s.Gap(0.3f);
        s.Button("ki-chats-fertig", Lang.T("Fertig"), false, () => view.Menu = false);
        s.Close(Solid, false);
        s.Left = false;
        s.Inside = s.Block.Top = true;
    }

    const int ListLines = 5;
    static string Cut(string text, int most) { return text.Length > most ? text.Substring(0, most) + " …" : text; }
    static string Fit(string text, int font, float wide) { var l = Wrap(text, font, wide); return l.Count > 1 ? l[0].TrimEnd() + " …" : text; }

    static void Show(Sheet s, AgentCard card, List<AgentCard> cards, FeedView view)
    {
        var it = s.Item;
        int at = cards.IndexOf(card), pages = 1;
        string id = "ki-" + card.Id + "-";
        var question = card.Question;
        Message(s, "Claude Code" + (card.Project.Length > 0 ? " · " + card.Project : ""), Clock(card.Time) + (cards.Count > 1 ? "   " + (at + 1) + "/" + cards.Count : ""), () =>
        {
            string head = question != null ? question.Text : card.Asks ? Lang.T("Darf Claude {0} benutzen?", card.Tool) : Lang.T("Ist fertig");
            foreach (var l in Wrap(head, it.Font, s.W / s.Em)) s.Line(l, s.Em, it.Font, false);
            if (card.Title.Length > 0) foreach (var l in Wrap(card.Title, it.SmallFont, s.W / s.Small)) s.Line(l, s.Small, it.SmallFont, true);
            if (question != null || card.Text.Length == 0) { card.Page = 0; return; }
            // Befehle stehen abgesetzt in der Terminal-Schrift
            int font = card.Asks ? 0 : it.SmallFont;
            s.Gap(0.35f);
            if (card.Asks) s.Open(0.5f);
            var lines = Wrap(card.Text, font, s.W / s.Small);
            pages = Math.Max(1, (lines.Count + PageLines - 1) / PageLines);
            card.Page = Math.Min(card.Page, pages - 1);
            for (int i = card.Page * PageLines; i < lines.Count && i < (card.Page + 1) * PageLines; i++) s.Line(lines[i], s.Small, font, false);
            if (card.Asks) s.Close(Inset, it.Bubbles);
        });
        // Erst wenn der ganze Text zu sehen war, lässt er sich erlauben
        if (!view.Example) seen = Math.Max(seen, card.Page);
        s.Gap(0.55f);

        bool ready = view.Example || (DateTime.UtcNow - since).TotalSeconds >= Settle;
        if (question != null)
        {
            for (int i = 0; i < question.Options.Count; i++)
            {
                var o = question.Options[i];
                s.Choice(id + card.Answers.Count + "-" + i, o.Key, o.Value, ready ? () => { Agents.Choose(card, o.Key); if (!question.Many) since = DateTime.UtcNow; } : (Action)null,
                    !question.Many ? Option : card.Marked.Contains(o.Key) ? Ticked : Unticked);
            }
            if (question.Many) s.Button(id + card.Answers.Count + "-ok", "OK", true, ready && card.Marked.Count > 0 ? () => { Agents.ChooseMarked(card); since = DateTime.UtcNow; } : (Action)null, Strong);
        }
        else if (card.Asks)
        {
            s.Button(id + "ja", Soft("ERLAUBEN"), true, ready && (view.Example || seen >= pages - 1) ? () => Agents.Allow(card) : (Action)null, Strong);
            s.Button(id + "nein", Soft("ABLEHNEN"), true, ready ? () => Agents.Deny(card) : (Action)null);
        }
        if (pages > 1) s.Button(id + "seite", Soft("SEITE") + " " + (card.Page + 1) + "/" + pages, false, () => card.Page = (card.Page + 1) % pages);
        if (!view.Example)
        {
            IntPtr window = it.Range ? AgentWindows.For(card) : IntPtr.Zero;
            if (window != IntPtr.Zero) s.Button(id + "fenster", Soft("ÖFFNEN"), true, () => view.Open(window));
            if (!card.Asks) s.Button(id + "weg", Soft("GELESEN"), false, () => Agents.Remove(card));
        }
        if (cards.Count > 1) s.Button(id + "nächste", Soft("NÄCHSTE"), false, () => Show(cards[(at + 1) % cards.Count]));
        s.EndRow();
    }

    // ---------- Zeichnen
    // Größe eines Pixels im Pixel-Stil, sonst 0
    static float Pixel(SceneItem it, float em) { return it.Form == SceneItem.Pixels ? Math.Max(1, (float)Math.Round(em * 0.06f * it.Grain)) : 0; }
    static float Tail(SceneItem it, float em) { return 2 * Pixel(it, em); }        // so weit ragt der Zipfel einer Pixel-Blase heraus

    // Ecken: oben links, oben rechts, unten rechts, unten links
    static GraphicsPath Round(float x, float y, float w, float h, float r, float last)
    {
        var path = new GraphicsPath();
        r = Math.Min(r, Math.Min(w, h) / 2);
        if (r < 0.5f) { path.AddRectangle(new RectangleF(x, y, w, h)); return path; }
        last = Math.Max(0.5f, Math.Min(r, last));
        path.AddArc(x, y, 2 * r, 2 * r, 180, 90);
        path.AddArc(x + w - 2 * r, y, 2 * r, 2 * r, 270, 90);
        path.AddArc(x + w - 2 * r, y + h - 2 * r, 2 * r, 2 * r, 0, 90);
        path.AddArc(x, y + h - 2 * last, 2 * last, 2 * last, 90, 90);
        path.CloseFigure();
        return path;
    }

    // Ecken als Treppe mit so vielen Stufen, unten links auf Wunsch ein Zipfel statt der Ecke
    static PointF[] Stairs(float x, float y, float w, float h, float pixel, int steps, bool tail)
    {
        float r = x + w, b = y + h;
        var all = new List<PointF>();
        for (int i = steps; i > 0; i--) { all.Add(new PointF(x + (steps - i) * pixel, y + i * pixel)); all.Add(new PointF(x + (steps - i + 1) * pixel, y + i * pixel)); }
        all.Add(new PointF(x + steps * pixel, y));
        for (int i = 0; i < steps; i++) { all.Add(new PointF(r - (steps - i) * pixel, y + i * pixel)); all.Add(new PointF(r - (steps - i) * pixel, y + (i + 1) * pixel)); }
        all.Add(new PointF(r, y + steps * pixel));
        for (int i = steps; i > 0; i--) { all.Add(new PointF(r - (steps - i) * pixel, b - i * pixel)); all.Add(new PointF(r - (steps - i + 1) * pixel, b - i * pixel)); }
        all.Add(new PointF(r - steps * pixel, b));
        int way = tail ? -1 : 1;
        for (int i = 0; i < steps; i++) { all.Add(new PointF(x + way * (steps - i) * pixel, b - i * pixel)); all.Add(new PointF(x + way * (steps - i) * pixel, b - (i + 1) * pixel)); }
        all.Add(new PointF(x, b - steps * pixel));
        return all.ToArray();
    }

    // Fläche in der gewählten Form. round = Rundung bei mittlerer Einstellung, line = Rahmen, beides darf fehlen (Color.Empty)
    static void Shape(Graphics g, SceneItem it, float em, float x, float y, float w, float h, float round, bool bubble, Color fill, Color line, float thick)
    {
        if (it.Form == SceneItem.Pixels)
        {
            float px = Math.Max(1, Math.Min(Pixel(it, em), (float)Math.Floor(Math.Min(w, h) / 6)));
            x = (float)Math.Round(x); y = (float)Math.Round(y);
            w = (float)Math.Ceiling(w / px - 0.01f) * px; h = (float)Math.Ceiling(h / px - 0.01f) * px;
            var was = g.SmoothingMode;
            g.SmoothingMode = SmoothingMode.None;       // harte Kanten
            using (var path = new GraphicsPath(FillMode.Alternate))
            {
                if (line.A > 0)
                {
                    var inner = Stairs(x + px, y + px, w - 2 * px, h - 2 * px, px, 1, bubble);
                    if (fill.A > 0) using (var b = new SolidBrush(fill)) g.FillPolygon(b, inner);
                    path.AddPolygon(inner);
                }
                path.AddPolygon(Stairs(x, y, w, h, px, 2, bubble));
                var c = line.A > 0 ? line : fill;
                if (c.A > 0) using (var b = new SolidBrush(c)) g.FillPath(b, path);
            }
            g.SmoothingMode = was;
            return;
        }
        float r = it.Form == SceneItem.Box ? 0 : round * it.Grain / 5;
        using (var path = Round(x, y, w, h, r, bubble ? em * 0.2f : r))
        {
            if (fill.A > 0) using (var b = new SolidBrush(fill)) g.FillPath(b, path);
            if (line.A > 0) using (var pen = new Pen(line, thick)) g.DrawPath(pen, path);
        }
    }

    static Color Faint(int alpha, Color c) { return Color.FromArgb(alpha, c); }

    static void Panel(Graphics g, SceneItem it, ItemPainter.Part p)
    {
        int look = (int)p.Value;
        if (look == Inset) { Shape(g, it, p.Em * 0.6f, p.X, p.Y, p.W, p.H, p.Em * 0.45f, false, Faint(26, it.Fore), Color.Empty, 0); return; }
        // Die Auswahl ist größer als das Element und liegt über allem, was darunter ist
        if (look == Solid)
        {
            float room = it.Bubbles ? 0 : p.Em * 0.9f;
            Shape(g, it, p.Em, p.X - room, p.Y - room, p.W + 2 * room, p.H + 2 * room, p.Em * 0.95f, false, Color.FromArgb(255, it.Back.A > 0 ? it.Back : Color.Black), it.Frame == SceneItem.NoFrame ? Color.Empty : Faint(40, it.Fore), Math.Max(1, p.Em * 0.04f));
            return;
        }
        if (look == Own) { Shape(g, it, p.Em, p.X, p.Y, p.W, p.H, p.Em * 0.95f, false, Faint(58, it.Fore), Color.Empty, 0); return; }
        bool filled = it.Back.A > 0, strong = it.Frame == SceneItem.Strong;
        var line = it.Frame == SceneItem.NoFrame || (!filled && !strong && look == Card) ? Color.Empty : Faint(strong ? 255 : filled ? 40 : 110, it.Fore);
        Shape(g, it, p.Em, p.X, p.Y, p.W, p.H, p.Em * 0.95f, look == Bubble, filled ? Faint(255 * (100 - it.Clear) / 100, it.Back) : Color.Empty, line, Math.Max(1, p.Em * (strong ? 0.12f : 0.04f)));
    }

    static void DrawWindow(Graphics g, SceneItem it, ItemPainter.Part p, Brush brush)
    {
        float from = (float)p.Value;
        var was = g.Save();
        g.SetClip(new RectangleF(p.X - 1, p.Y, p.W + 2, p.H), CombineMode.Intersect);
        g.TranslateTransform((float)Math.Round(p.X), (float)Math.Round(p.Y - from));
        foreach (var q in p.Inside)
        {
            float high = q.Kind == 'P' ? q.H : q.Em * 2;
            if (q.Y + high >= from && q.Y <= from + p.H) Draw(g, it, q, brush, null);
        }
        g.Restore(was);
        if (p.Content <= p.H) return;
        // schmaler Balken: wo man gerade ist
        float w = Math.Max(2, p.Em * 0.14f), h = Math.Max(p.Em, p.H * p.H / p.Content), y = p.Y + (p.H - h) * from / (p.Content - p.H);
        using (var b = new SolidBrush(Faint(110, it.Fore))) g.FillRectangle(b, p.X + p.W + p.Em * 0.25f, y, w, h);
    }

    // Beim Tippen ist das Feld undurchsichtig wie das Textfeld darüber, denn Durchsichtigkeit kann ein Textfeld nicht
    public static Color EntryColor(SceneItem it)
    {
        var under = it.Back.A > 0 ? it.Back : Color.Black;
        Func<int, int, int> mix = (a, over) => a + (over - a) * 36 / 255;
        return Color.FromArgb(mix(under.R, it.Fore.R), mix(under.G, it.Fore.G), mix(under.B, it.Fore.B));
    }

    public static void Draw(Graphics g, SceneItem it, ItemPainter.Part p, Brush brush, string hot)
    {
        if (p.Kind == 'P') { Panel(g, it, p); return; }
        if (p.Kind == 'V') { DrawWindow(g, it, p, brush); return; }
        var font = ItemPainter.Get(p.Font, p.Em);
        float line = font.GetHeight(g) * 1.1f, lift = ItemPainter.Lift(p.Font) * p.Em;
        using (var f = new StringFormat(ItemPainter.Tight) { Trimming = StringTrimming.EllipsisCharacter })
        using (var pale = new SolidBrush(Faint(150, it.Fore)))
        {
            if (p.Kind == 'O')
            {
                Shape(g, it, p.Em * 0.8f, p.X, p.Y, p.W, p.H, p.W, false, Color.FromArgb((int)p.Value), Color.Empty, 0);
                f.Alignment = f.LineAlignment = StringAlignment.Center;
                g.DrawString(p.Text, font, Brushes.White, new RectangleF(p.X, p.Y, p.W, p.H), f);
                return;
            }
            if (p.Kind != 'A')
            {
                g.DrawString(p.Text, font, p.Kind == 'm' ? pale : brush, new RectangleF(p.X, p.Y + lift, p.W + p.Em * 0.3f, line), f);
                return;
            }
            int look = (int)p.Value;
            bool on = p.Click != null, light = on && p.Id == hot, strong = look == Strong, choice = look >= Option && look != Entry;
            Shape(g, it, p.Em, p.X, p.Y, p.W, p.H, choice ? p.Em * 0.8f : p.H / 2, false, look == Entry && p.Text.Length == 0 ? EntryColor(it) : Faint(strong ? !on ? 70 : light ? 255 : 230 : !on ? 16 : light ? 75 : look == Ticked ? 60 : 36, it.Fore), Color.Empty, 0);
            var ink = strong && on ? it.Fore.GetBrightness() > 0.5f ? Color.FromArgb(18, 18, 22) : Color.White : Faint(on ? 255 : 110, it.Fore);
            using (var b = new SolidBrush(ink))
            {
                if (look == Entry)
                {
                    f.LineAlignment = StringAlignment.Center;
                    g.DrawString(p.Text, font, pale, new RectangleF(p.X + p.Em, p.Y, p.W - 2 * p.Em, p.H), f);
                    return;
                }
                if (!choice)
                {
                    f.Alignment = f.LineAlignment = StringAlignment.Center;
                    g.DrawString(p.Text, font, b, new RectangleF(p.X, p.Y, p.W, p.H), f);
                    return;
                }
                float x = p.X + p.Em, y = p.Y + p.Em * 0.55f, step = p.Em * ItemPainter.LineHeight(p.Font);
                if (look != Option)
                {
                    // Kästchen mit Haken
                    float d = p.Em * 1.05f, top = y + (step - d) / 2;
                    using (var box = Round(x, top, d, d, it.Form == SceneItem.Rounded ? d * 0.28f : 0, d * 0.28f))
                    using (var pen = new Pen(ink, Math.Max(1, p.Em * 0.08f)))
                    {
                        if (look == Unticked) g.DrawPath(pen, box);
                        else
                        {
                            g.FillPath(b, box);
                            using (var tick = new Pen(it.Fore.GetBrightness() > 0.5f ? Color.FromArgb(18, 18, 22) : Color.White, Math.Max(1.2f, p.Em * 0.13f)))
                                g.DrawLines(tick, new[] { new PointF(x + d * 0.24f, top + d * 0.52f), new PointF(x + d * 0.43f, top + d * 0.71f), new PointF(x + d * 0.77f, top + d * 0.31f) });
                        }
                    }
                    x += p.Em * 1.8f;
                }
                foreach (var l in p.Text.Split('\n')) { g.DrawString(l, font, b, new RectangleF(x, y + lift, p.X + p.W - x, line), f); y += step; }
                if (p.Note.Length > 0) foreach (var l in p.Note.Split('\n')) { g.DrawString(l, font, pale, new RectangleF(x, y + lift, p.X + p.W - x, line), f); y += step; }
            }
        }
    }
}

}
