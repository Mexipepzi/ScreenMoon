// Songtext im Bildschirmschoner: sucht den Text zum laufenden Lied und zeigt ihn Zeile für Zeile mit.
// Copyright (C) 2026 Mexipepzi and contributors
// SPDX-License-Identifier: GPL-3.0-only
//
// Zwei Quellen, beide aus, bis man sie selbst einschaltet: ein eigener Ordner mit .lrc-Dateien und die freie Sammlung LRCLIB.
// An LRCLIB gehen nur Titel und Interpret. Texte bleiben im Arbeitsspeicher, gespeichert wird keiner.
// In der Fassung für den Microsoft Store fehlt LRCLIB: Dort dürfen nur Inhalte mit Erlaubnis der Rechteinhaber gezeigt werden (Regel 11.2).

using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Windows.Forms;

namespace ScreenMoon
{

// Ein Songtext. Ohne Zeiten (Timed = false) läuft er gleichmäßig mit.
class Song
{
    public struct Row { public double At; public string Text; }
    public readonly List<Row> Rows = new List<Row>();
    public bool Timed;

    const int MaxRows = 2000, MaxText = 300;

    // LRC: [mm:ss.xx]Text, auch mehrere Zeiten vor einer Zeile. null = kein Text darin
    public static Song Parse(string text)
    {
        var song = new Song();
        var plain = new List<string>();
        double shift = 0;
        foreach (var raw in text.Replace('\r', '\n').Split('\n'))
        {
            string line = raw.Trim().TrimStart('\uFEFF');
            var times = new List<double>();
            for (; ; )
            {
                var m = Regex.Match(line, @"\A\[([0-9]{1,3}):([0-9]{1,2})(?:[.:]([0-9]{1,3}))?\]\s*");
                if (!m.Success) break;
                string part = m.Groups[3].Value;
                times.Add(int.Parse(m.Groups[1].Value) * 60 + int.Parse(m.Groups[2].Value) + (part.Length == 0 ? 0 : int.Parse(part) / Math.Pow(10, part.Length)));
                line = line.Substring(m.Length);
            }
            if (times.Count == 0)
            {
                var tag = Regex.Match(line, @"\A\[([a-zA-Z#]+):(.*)\]\z");
                int ms;
                if (tag.Success) { if (tag.Groups[1].Value.ToLowerInvariant() == "offset" && int.TryParse(tag.Groups[2].Value.Trim(), out ms)) shift = ms / 1000.0; continue; }
            }
            line = Clean(Regex.Replace(line, @"<[0-9]{1,3}:[0-9]{1,2}(?:[.:][0-9]{1,3})?>\s*", ""));      // Zeiten einzelner Wörter
            foreach (double t in times) if (song.Rows.Count < MaxRows) song.Rows.Add(new Row { At = t, Text = line });
            if (times.Count == 0 && plain.Count < MaxRows) plain.Add(line);
        }
        song.Timed = song.Rows.Count > 0;
        if (song.Timed)
        {
            // gleiche Zeiten bleiben in der Reihenfolge der Datei
            var order = new List<KeyValuePair<int, Row>>();
            foreach (var r in song.Rows) order.Add(new KeyValuePair<int, Row>(order.Count, new Row { At = Math.Max(0, r.At - shift), Text = r.Text }));
            order.Sort((a, b) => a.Value.At != b.Value.At ? a.Value.At.CompareTo(b.Value.At) : a.Key.CompareTo(b.Key));
            song.Rows.Clear();
            foreach (var o in order) song.Rows.Add(o.Value);
        }
        else
        {
            while (plain.Count > 0 && plain[0].Length == 0) plain.RemoveAt(0);
            while (plain.Count > 0 && plain[plain.Count - 1].Length == 0) plain.RemoveAt(plain.Count - 1);
            foreach (var l in plain) song.Rows.Add(new Row { Text = l });
        }
        return song.Rows.Exists(r => r.Text.Length > 0) ? song : null;
    }

    static string Clean(string s)
    {
        var sb = new StringBuilder();
        foreach (char c in s) if (!char.IsControl(c)) sb.Append(c);
        s = sb.ToString().Trim();
        if (s.Length <= MaxText) return s;
        return s.Substring(0, char.IsHighSurrogate(s[MaxText - 1]) ? MaxText - 1 : MaxText);
    }

    // Die Zeiten einer anderen Aufnahme passen nicht, der Text schon
    public Song WithoutTimes() { var s = new Song(); s.Rows.AddRange(Rows); return s; }

    // Welche Zeile dran ist, dazwischen gleitend. -1 = noch vor der ersten
    public double Place(double time, double length, bool glide)
    {
        if (!Timed) return length <= 0 ? 0 : SceneItem.Within(time / length, 0, 1) * (Rows.Count - 1);
        const double Way = 0.4;                                    // so lange dauert der Wechsel, die Hälfte davon vor der Zeit
        double t = glide ? time + Way / 2 : time;
        int lo = 0, hi = Rows.Count;                               // erste Zeile, die später kommt
        while (lo < hi) { int mid = (lo + hi) / 2; if (Rows[mid].At <= t) lo = mid + 1; else hi = mid; }
        int now = lo - 1;
        if (!glide || now < 0) return now;
        double u = Math.Min(1, (t - Rows[now].At) / Way);
        return now - 1 + u * u * (3 - 2 * u);
    }
}

// Findet den Text zum laufenden Lied, im Hintergrund und nur solange jemand danach fragt
static class LyricsData
{
    public enum State { Off, Searching, None, Failed, Found }
    public class Slot { public State State = State.Searching; public Song Song; internal int Seen, Retry; internal bool Loading; }

#if STORE
    public static readonly bool CanAsk = false;
#else
    public static readonly bool CanAsk = true;
#endif
    // beides aus der ScreenMoon.ini, gehört nicht zur Gestaltung und wird nicht mit ihr geteilt
    static bool online;
    static string folder = "";
    public static bool Online { get { return CanAsk && online; } }
    public static string Folder { get { return folder; } }
    public static bool Ready { get { return Online || folder.Length > 0; } }

    internal static Func<string, string> Fetch = url => WeatherData.FetchReal(url);       // austauschbar für Tests
    internal static int Patience = 1500;                    // so lange muss ein Lied laufen, bevor gesucht wird: wer weiterdrückt, löst keine Anfragen aus
    static readonly Dictionary<string, Slot> slots = new Dictionary<string, Slot>();
    static readonly Slot off = new Slot { State = State.Off };

    public static void Use(bool ask, string path)
    {
        lock (slots) { online = ask; folder = path ?? ""; slots.Clear(); files = null; }
    }

    public static Slot Get(NowPlaying m)
    {
        lock (slots)
        {
            if (!Ready) return off;
            string key = m.Artist + "\n" + m.Title;
            int now = Environment.TickCount;
            Slot s;
            if (!slots.TryGetValue(key, out s))
            {
                if (slots.Count > 30) slots.Clear();
                slots[key] = s = new Slot { Seen = now, Retry = unchecked(now + Patience) };
            }
            if (s.Loading || (s.State != State.Searching && s.State != State.Failed) || unchecked(now - s.Retry) < 0) return s;
            s.Loading = true;
            bool ask = Online;
            string where = folder, title = m.Title, artist = m.Artist;
            double length = m.Length;
            ThreadPool.QueueUserWorkItem(delegate
            {
                Song found = null;
                bool failed = false;
                try { if (where.Length > 0) found = FromFolder(where, title, artist); } catch (Exception) { }     // Ordner weg oder gesperrt
                try { if (found == null && ask) found = FromWeb(title, artist, length); } catch (Exception) { failed = true; }
                lock (slots)
                {
                    s.Song = found;
                    s.State = found != null ? State.Found : failed ? State.Failed : State.None;
                    s.Retry = unchecked(Environment.TickCount + 60000);
                    s.Loading = false;
                }
            });
            return s;
        }
    }

    // ---------- Titel vergleichbar machen
    // „Titel (Official Video)“, „Titel - Remastered 2011“, „Titel [feat. X]“ -> „Titel“
    internal static string Bare(string title)
    {
        const string Extra = @"official|offiziell\w*|video|audio|lyrics?|songtext|visuali[sz]er|remaster\w*|feat\.?|ft\.|featuring|with|hd|hq|4k|m/?v|explicit|bonus track";
        string s = Regex.Replace(title, @"\s*[\(\[][^\)\]]*\b(?:" + Extra + @")(?!\w)[^\)\]]*[\)\]]", "", RegexOptions.IgnoreCase);
        s = Regex.Replace(s, @"\s+[-–—]\s+[^-–—]*\b(?:official|remaster\w*|bonus track)\b.*\z", "", RegexOptions.IgnoreCase);
        s = Regex.Replace(s, @"\s+(?:feat\.|ft\.|featuring)\s.*\z", "", RegexOptions.IgnoreCase).Trim();
        return s.Length == 0 ? title.Trim() : s;
    }

    // Kanalnamen von YouTube: „Band - Topic“, „BandVEVO“
    internal static string Who(string artist)
    {
        string s = Regex.Replace(artist.Trim(), @"\s+-\s+Topic\z|\s*VEVO\z", "").Trim();
        return s.Length == 0 ? artist.Trim() : s;
    }

    // Womit gesucht wird, das Wahrscheinlichste zuerst: Titel, Interpret
    internal static List<string[]> Guesses(string title, string artist)
    {
        var list = new List<string[]>();
        Action<string, string> add = (t, a) => { t = t.Trim(); a = a.Trim(); if (Plain(t).Length > 0 && !list.Exists(o => Plain(o[0]) == Plain(t) && Plain(o[1]) == Plain(a))) list.Add(new[] { t, a }); };
        string bare = Bare(title), who = Who(artist);
        // im Browser steht der Interpret oft vor dem Titel, und als Interpret der Name des Kanals
        var both = Regex.Match(bare, @"\A(.+?)\s+[-–—]\s+(.+)\z");
        if (who.Length > 0) add(bare, who);
        if (both.Success) add(both.Groups[2].Value, both.Groups[1].Value);
        var first = Regex.Match(who, @"\A(.+?)(?:\s*[,;]\s|\s+(?:feat\.|ft\.|featuring|&|x)\s)", RegexOptions.IgnoreCase);
        if (first.Success) add(bare, first.Groups[1].Value);
        return list;
    }

    // nur Buchstaben und Ziffern, ohne Akzente
    internal static string Plain(string s)
    {
        var sb = new StringBuilder();
        foreach (char c in s.Normalize(NormalizationForm.FormD).ToLowerInvariant()) if (char.IsLetterOrDigit(c)) sb.Append(c);
        return sb.ToString();
    }

    // ---------- eigener Ordner: „Interpret - Titel.lrc“ oder „Titel.lrc“, auch in Unterordnern
    const int MaxFiles = 20000, MaxBytes = 1000000;
    static Dictionary<string, string> files;
    static string filesOf;
    static int filesAt;
    static readonly object reading = new object();

    internal static Song FromFolder(string where, string title, string artist)
    {
        lock (reading)
        {
            var index = files;
            if (index == null || filesOf != where || unchecked(Environment.TickCount - filesAt) > 300000)
            {
                index = new Dictionary<string, string>();
                Collect(new DirectoryInfo(where), index, 0);
                files = index;
                filesOf = where;
                filesAt = Environment.TickCount;
            }
            foreach (var g in Guesses(title, artist))
                foreach (var name in new[] { g[1] + g[0], g[0] + g[1] })
                {
                    string file;
                    if (g[1].Length > 0 && index.TryGetValue(Plain(name), out file)) return Read(file);
                }
            foreach (var t in new[] { title, Bare(title) })
            {
                string file;
                if (index.TryGetValue(Plain(t), out file)) return Read(file);
            }
            return null;
        }
    }

    static void Collect(DirectoryInfo d, Dictionary<string, string> index, int depth)
    {
        try
        {
            foreach (var f in d.GetFiles("*.lrc"))
            {
                if (index.Count >= MaxFiles) return;
                string name = Path.GetFileNameWithoutExtension(f.Name);
                foreach (var n in new[] { name, Regex.Replace(name, @"\A[0-9]{1,3}(?:\s*[-.)]\s*|\s+)", "") })      // Titelnummer davor
                    if (Plain(n).Length > 0 && !index.ContainsKey(Plain(n))) index[Plain(n)] = f.FullName;
            }
            if (depth < 6) foreach (var sub in d.GetDirectories()) if ((sub.Attributes & FileAttributes.ReparsePoint) == 0) Collect(sub, index, depth + 1);
        }
        catch (UnauthorizedAccessException) { }
        catch (IOException) { if (depth == 0) throw; }
    }

    static Song Read(string file)
    {
        if (new FileInfo(file).Length > MaxBytes) return null;
        string text = File.ReadAllText(file, Encoding.UTF8);
        if (text.IndexOf('\uFFFD') >= 0) text = File.ReadAllText(file, Encoding.Default);      // ältere Dateien
        return Song.Parse(text);
    }

    // ---------- LRCLIB
    internal static Song FromWeb(string title, string artist, double length)
    {
        foreach (var g in Guesses(title, artist))
        {
            string json = Fetch("https://lrclib.net/api/search?track_name=" + Uri.EscapeDataString(g[0]) + "&artist_name=" + Uri.EscapeDataString(g[1]));
            bool silent;
            var song = Best(json, g[0], length, out silent);
            if (song != null || silent) return song;
        }
        return null;
    }

    // Zeiten nur, wenn die Aufnahme gleich lang ist. silent = das Lied hat keinen Text
    internal static Song Best(string json, string title, double length, out bool silent)
    {
        silent = false;
        var all = new System.Web.Script.Serialization.JavaScriptSerializer { MaxJsonLength = 20000000 }.DeserializeObject(json) as object[];
        if (all == null) return null;
        Song best = null;
        double score = double.MaxValue;
        string wanted = Plain(Bare(title));
        foreach (var o in all)
        {
            var r = o as Dictionary<string, object>;
            if (r == null) continue;
            Func<string, string> text = k => { object v; return r.TryGetValue(k, out v) ? v as string ?? "" : ""; };
            if (Plain(Bare(text("trackName"))) != wanted) continue;        // die Suche findet auch Ähnliches
            object d, i;
            double off = length <= 0 || !r.TryGetValue("duration", out d) || d == null ? 5 : Math.Abs(Convert.ToDouble(d, System.Globalization.CultureInfo.InvariantCulture) - length);
            if (off <= 3 && r.TryGetValue("instrumental", out i) && i is bool && (bool)i) silent = true;
            Song s = null;
            bool timed = text("syncedLyrics").Length > 0 && (length <= 0 || off <= 3);
            if (timed) s = Song.Parse(text("syncedLyrics"));
            if (s == null || !s.Timed)
            {
                timed = false;
                s = Song.Parse(text("plainLyrics"));
                if (s == null && text("syncedLyrics").Length > 0) { s = Song.Parse(text("syncedLyrics")); if (s != null) s = s.WithoutTimes(); }
            }
            if (s == null) continue;
            double now = off + (timed ? 0 : 1000);
            if (now < score) { score = now; best = s; }
        }
        if (best != null) silent = false;
        return best;
    }
}

// Zeichnet das Element: in der Mitte die aktuelle Zeile, darüber und darunter die anderen, zum Rand hin blasser
static class LyricsPainter
{
    public static readonly int[] Counts = { 1, 3, 5, 7, 9 };
    public const int Bigger = 0, Brighter = 1, Same = 2;       // SceneItem.Form
    const float Wide = 22, Gap = 0.35f, Small = 0.72f;         // Breite und Abstand in Teilen der Schriftgröße

    // eigene Beispielzeilen, für die Vorschau
    static readonly string[] Example = { "So sieht dein Songtext aus", "Jede Zeile kommt im richtigen Moment", "Schrift, Farbe und Größe wählst du", "Links, rechts oder in der Mitte", "Und nach dem letzten Ton ist Ruhe" };
    static readonly System.Diagnostics.Stopwatch clock = System.Diagnostics.Stopwatch.StartNew();

    // example = Vorschau: Statt nichts steht dort ein Beispiel oder woran es liegt. still = ohne Bewegung
    public static ItemPainter.Block Build(SceneItem it, Size stage, NowPlaying m, bool example, bool still)
    {
        var block = new ItemPainter.Block();
        bool real = m != null && !m.Sample;
        Song song = null;
        double at = 0, length = 0;
        if (real)
        {
            var slot = LyricsData.Get(m);
            song = slot.Song;
            at = m.Position + it.Shift / 10.0;
            length = m.Length;
            if (song == null)
            {
                if (!example) return block;
                string why = slot.State == LyricsData.State.Off ? "Noch keine Quelle gewählt" : slot.State == LyricsData.State.Searching ? "Songtext wird gesucht …"
                    : slot.State == LyricsData.State.Failed ? "Keine Verbindung zu LRCLIB" : "Kein Songtext gefunden";
                song = new Song { Timed = true };
                song.Rows.Add(new Song.Row { Text = Lang.T(why) });
                at = 9;
            }
        }
        else
        {
            if (!example) return block;
            song = new Song { Timed = true };
            for (int i = 0; i < Example.Length; i++) song.Rows.Add(new Song.Row { At = i * 2.5, Text = Lang.T(Example[i]) });
            at = still ? 7 : 1 + clock.Elapsed.TotalSeconds % (Example.Length * 2.5);
        }

        if (length <= 0 && real && song.Timed && LyricsData.Get(m).Song == song) song = song.WithoutTimes();      // das Programm verrät die Stelle nicht
        int count = Counts[it.Lines];
        float em = (float)(it.Size * Math.Min(stage.Height, stage.Width / 1.6)), w = em * Wide;
        int other = it.SmallFont;
        float line = Math.Max(ItemPainter.LineHeight(it.Font), ItemPainter.LineHeight(other));
        float high = em * (count == 1 ? 2 * line : (line + Gap) * (1 + (count - 1) * (it.Form == Bigger ? Small + 0.05f : 1)));
        double place = song.Place(at, length, it.Range && !still);
        place = Math.Round(place * 30) / 30;                    // sonst wird ständig neu gezeichnet
        if (count == 1 && !song.Timed) place = Math.Round(place);

        // Höhe jeder Zeile in der Nähe: lange werden umgebrochen, die aktuelle ist größer
        int first = Math.Max(0, (int)Math.Floor(place) - count - 1), last = Math.Min(song.Rows.Count - 1, (int)Math.Ceiling(place) + count + 1);
        var rows = new List<string>[Math.Max(0, last - first + 1)];
        var size = new float[rows.Length];
        var font = new int[rows.Length];
        var middle = new float[rows.Length];
        float sum = 0;
        for (int i = 0; i < rows.Length; i++)
        {
            string text = song.Rows[first + i].Text;
            double near = song.Timed ? Math.Max(0, 1 - Math.Abs(first + i - place)) : 0;
            font[i] = near >= 0.5 ? it.Font : other;
            float fit = 1;
            rows[i] = Feed.Wrap(text.Length == 0 ? "♪" : text, font[i], Wide);
            while (count == 1 && rows[i].Count > 2 && fit < 4) { fit *= 1.2f; rows[i] = Feed.Wrap(text, font[i], Wide * fit); }        // passt sonst nicht ins Feld
            float part = it.Form == Bigger && count > 1 ? Small + (1 - Small) * (float)near : 1 / fit;
            size[i] = em * (float)Math.Round(part * 50) / 50;
            float h = rows[i].Count * size[i] * line + em * Gap;
            middle[i] = sum + h / 2;
            sum += h;
        }
        float focus = 0;
        if (rows.Length > 0)
        {
            double p = place - first;
            int a = (int)Math.Floor(p);
            float before = a < 0 ? middle[0] - em * (line + Gap) : middle[Math.Min(a, rows.Length - 1)], after = middle[Math.Min(Math.Max(0, a + 1), rows.Length - 1)];
            focus = before + (after - before) * (float)(p - a);
        }

        float cx = (float)(it.X * stage.Width), cy = (float)(it.Y * stage.Height), left = cx - w / 2, pad = em * (it.Back.A > 0 ? 0.4f : 0.1f);
        block.Box = new RectangleF(left - pad, cy - high / 2 - pad, w + 2 * pad, high + 2 * pad);
        for (int i = 0; i < rows.Length; i++)
        {
            double away = Math.Abs(first + i - place), near = song.Timed ? Math.Max(0, 1 - away) : 1;
            float y = cy + middle[i] - focus - rows[i].Count * size[i] * line / 2;
            // zum Rand hin ausblenden; bei einer einzigen Zeile gibt es nur die aktuelle
            float edge = high / 2 - Math.Abs(middle[i] - focus) + em * 0.3f;
            double shown = count == 1 ? Math.Max(0, 1 - 2 * away) : Math.Min(1, edge / (em * 1.4)) * (it.Form == Same || !song.Timed ? 1 : 0.45 + 0.55 * near);
            if (shown <= 0.02) continue;
            foreach (var raw in rows[i])
            {
                string text = raw.TrimEnd();
                float tw = size[i] * ItemPainter.TextWidth(font[i], text);
                if (y >= block.Box.Top - 1 && y + size[i] * line <= block.Box.Bottom + 1)
                    block.Parts.Add(new ItemPainter.Part { Kind = 'L', Text = text, Em = size[i], Font = font[i], Value = shown, X = it.Align == 0 ? left : it.Align == 1 ? cx - tw / 2 : left + w - tw, Y = y, W = tw });
                y += size[i] * line;
            }
        }
        block.Key = place + "|";
        foreach (var p in block.Parts) block.Key += p.Text + "\n";
        return block;
    }

    public static void Draw(Graphics g, SceneItem it, ItemPainter.Part p)
    {
        using (var b = new SolidBrush(Color.FromArgb((int)(255 * SceneItem.Within(p.Value, 0, 1)), it.Fore)))
            g.DrawString(p.Text, ItemPainter.Get(p.Font, p.Em), b, p.X, p.Y + ItemPainter.Lift(p.Font) * p.Em, ItemPainter.Tight);
    }
}

// Woher die Songtexte kommen
class LyricsForm : TermForm
{
    public LyricsForm() : base("Quelle für Songtexte", 640, LyricsData.CanAsk ? 292 : 192)
    {
        ShowInTaskbar = false;
        StartPosition = FormStartPosition.CenterParent;
        TermValue web = null;
        int y = 50;
        if (LyricsData.CanAsk)
        {
            web = new TermValue("AUS DEM INTERNET (LRCLIB.NET)", new[] { "AUS", "AN" }, LyricsData.Online ? 1 : 0, 24, y, 592, 26);
            Controls.Add(web);
            Controls.Add(Theme.MakeLabel("TITEL UND INTERPRET DES LAUFENDEN LIEDES GEHEN DANN AN LRCLIB.NET.", Theme.Muted, 24, y + 32));
            Controls.Add(Theme.MakeLabel("DIE TEXTE TRAGEN NUTZER EIN. DIE RECHTE DARAN LIEGEN BEI DEN URHEBERN.", Theme.Muted, 24, y + 52));
            y += 100;
        }
        string folder = LyricsData.Folder;
        Controls.Add(new TermLeader("EIGENER ORDNER", 24, y, 180, 28));
        var pick = new TermButton("", 212, y, 282, 28);
        var clear = new TermButton("ENTFERNEN", 502, y, 114, 28);
        Action show = () =>
        {
            pick.Text = folder.Length == 0 ? Lang.T("WÄHLEN …") : folder.Length > 34 ? "…" + folder.Substring(folder.Length - 33) : folder;
            clear.Enabled = folder.Length > 0;
        };
        pick.Click += (s, e) =>
        {
            using (var d = new FolderBrowserDialog())
            {
                d.Description = Lang.T("Ordner mit Songtexten (.lrc) wählen");
                d.ShowNewFolderButton = false;
                if (folder.Length > 0) d.SelectedPath = folder;
                if (d.ShowDialog(this) == DialogResult.OK) { folder = d.SelectedPath; show(); }
            }
        };
        clear.Click += (s, e) => { folder = ""; show(); pick.Focus(); };
        Controls.Add(pick);
        Controls.Add(clear);
        show();
        Controls.Add(Theme.MakeLabel("DATEIEN HEISSEN WIE DAS LIED: INTERPRET - TITEL.LRC", Theme.Muted, 24, y + 36));
        var cancel = new TermButton("ABBRECHEN", 368, y + 92, 120, 28);
        cancel.DialogResult = DialogResult.Cancel;
        var ok = new TermButton("OK", 496, y + 92, 120, 28);
        ok.Primary = true;
        ok.Click += (s, e) => { LyricsData.Use(web != null && web.Value == 1, folder); Chats.Chosen(); DialogResult = DialogResult.OK; };
        Controls.Add(cancel);
        Controls.Add(ok);
        AcceptButton = ok;
        CancelButton = cancel;
        ActiveControl = web != null ? (Control)web : pick;
        Finish();
    }
}

}
