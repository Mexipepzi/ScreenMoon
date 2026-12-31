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
    // Words = wann welches Wort beginnt (Zeichen in Text, Sekunde), null = unbekannt
    public struct Row { public double At; public string Text; public List<KeyValuePair<int, double>> Words; }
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
            var words = times.Count == 1 ? WordTimes(line) : null;
            line = Clean(Regex.Replace(line, WordTime, ""));
            if (words != null && words[words.Count - 1].Key > line.Length) words = null;        // gekürzt
            foreach (double t in times) if (song.Rows.Count < MaxRows) song.Rows.Add(new Row { At = t, Text = line, Words = words });
            if (times.Count == 0 && plain.Count < MaxRows) plain.Add(line);
        }
        song.Timed = song.Rows.Count > 0;
        if (song.Timed)
        {
            // gleiche Zeiten bleiben in der Reihenfolge der Datei
            var order = new List<KeyValuePair<int, Row>>();
            foreach (var r in song.Rows) order.Add(new KeyValuePair<int, Row>(order.Count, new Row { At = Math.Max(0, r.At - shift), Text = r.Text, Words = r.Words == null ? null : r.Words.ConvertAll(w => new KeyValuePair<int, double>(w.Key, w.Value - shift)) }));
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

    const string WordTime = @"<([0-9]{1,3}):([0-9]{1,2}(?:[.:][0-9]{1,3})?)>\s*";

    // <mm:ss.xx>Wort <mm:ss.xx>Wort. null = keine
    static List<KeyValuePair<int, double>> WordTimes(string line)
    {
        List<KeyValuePair<int, double>> list = null;
        int cut = 0;
        foreach (Match m in Regex.Matches(line, WordTime))
        {
            double at = int.Parse(m.Groups[1].Value) * 60 + double.Parse(m.Groups[2].Value.Replace(':', '.'), System.Globalization.CultureInfo.InvariantCulture);
            if (list == null) list = new List<KeyValuePair<int, double>>();
            if (list.Count == 0 || at >= list[list.Count - 1].Value) list.Add(new KeyValuePair<int, double>(m.Index - cut, at));
            cut += m.Length;
        }
        return list;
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

    // Beginnt der Gesang erst später, zählt die Zeit davor als Pause
    Song led;
    public Song WithLead()
    {
        if (led != null) return led;
        if (!Timed || Rows[0].At < 4 || Rows[0].Text.Length == 0) return led = this;
        led = new Song { Timed = true };
        led.Rows.Add(new Row { At = 0, Text = "" });
        led.Rows.AddRange(Rows);
        return led;
    }

    // so lange darf der Wechsel zu dieser Zeile dauern: nie länger als die Zeilen davor und danach
    double Span(int i, double way)
    {
        if (i > 0) way = Math.Min(way, Rows[i].At - Rows[i - 1].At);
        if (i + 1 < Rows.Count) way = Math.Min(way, Rows[i + 1].At - Rows[i].At);
        return Math.Max(0.02, way);
    }

    // Welche Zeile dran ist, dazwischen gleitend. way = Dauer des Wechsels, die Hälfte davon liegt vor der Zeit, 0 = springt. -1 = noch vor der ersten
    public double Place(double time, double length, double way)
    {
        if (!Timed) return length <= 0 ? 0 : SceneItem.Within(time / length, 0, 1) * (Rows.Count - 1);
        double t = time + way / 2;
        int lo = 0, hi = Rows.Count;                               // erste Zeile, die später kommt
        while (lo < hi) { int mid = (lo + hi) / 2; if (Rows[mid].At <= t) lo = mid + 1; else hi = mid; }
        int now = lo - 1;
        if (way <= 0) return now;
        while (now >= 0 && Rows[now].At - Span(now, way) / 2 > time) now--;
        if (now < 0) return -1;
        double span = Span(now, way), u = SceneItem.Within((time - Rows[now].At) / span + 0.5, 0, 1);
        return now - 1 + u * u * (3 - 2 * u);
    }

    // Wie viel der Zeile schon gesungen ist, 0 bis 1. Ohne Zeiten der Wörter geschätzt: nach der Länge des Textes, höchstens bis kurz vor der nächsten Zeile
    public double Sung(int i, double time, double length)
    {
        var r = Rows[i];
        if (r.Text.Length == 0 || time <= r.At) return 0;
        double end = i + 1 < Rows.Count ? Rows[i + 1].At : length > r.At ? length : r.At + 5;
        double guess = Math.Min((end - r.At) * 0.92, 0.8 + r.Text.Length * 0.13);
        if (r.Words == null) return SceneItem.Within((time - r.At) / Math.Max(0.1, guess), 0, 1);
        int w = r.Words.FindLastIndex(k => k.Value <= time);
        if (w < 0) return 0;
        bool last = w + 1 == r.Words.Count;
        int from = Math.Min(r.Words[w].Key, r.Text.Length), to = last ? r.Text.Length : Math.Min(r.Words[w + 1].Key, r.Text.Length);
        double until = last ? Math.Min(end, r.Words[w].Value + 0.3 + (to - from) * 0.1) : r.Words[w + 1].Value;
        return (from + (to - from) * SceneItem.Within((time - r.Words[w].Value) / Math.Max(0.05, until - r.Words[w].Value), 0, 1)) / r.Text.Length;
    }

    // Wie weit die Pause ist, 0 bis 1
    public double Rest(int i, double time, double length)
    {
        double end = i + 1 < Rows.Count ? Rows[i + 1].At : length > Rows[i].At ? length : Rows[i].At + 5;
        return SceneItem.Within((time - Rows[i].At) / Math.Max(0.1, end - Rows[i].At), 0, 1);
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

    // ---------- von Hand gewählter Text und Versatz, je Lied. Steht in der ScreenMoon.ini, der Text selbst nicht
    public const string Auto = "", Nothing = "nichts", Id = "id:", FileOf = "datei:";
    public class Pick { public string Song, From = Auto; public int Shift; public string Line { get { return Song + "|" + Shift + "|" + From; } } }
    const int MostPicks = 300;
    static readonly List<Pick> picks = new List<Pick>();

    static string SongKey(string title, string artist) { return Plain(artist) + "/" + Plain(title); }
    public static Pick Picked(NowPlaying m) { lock (slots) return picks.Find(p => p.Song == SongKey(m.Title, m.Artist)); }
    public static List<string> PickLines { get { lock (slots) return picks.ConvertAll(p => p.Line); } }

    // Zehntelsekunden, positiv = später
    public static void Choose(NowPlaying m, string from, int shift)
    {
        lock (slots)
        {
            string song = SongKey(m.Title, m.Artist);
            picks.RemoveAll(p => p.Song == song);
            if (from != Auto || shift != 0) picks.Add(new Pick { Song = song, From = from, Shift = shift });
            if (picks.Count > MostPicks) picks.RemoveAt(0);
            slots.Remove(m.Artist + "\n" + m.Title);
        }
    }

    // eine Zeile aus der ScreenMoon.ini
    public static void AddPick(string line)
    {
        var f = line.Split(new[] { '|' }, 3);
        int shift;
        if (f.Length != 3 || f[0].Length < 2 || !int.TryParse(f[1], out shift)) return;
        if (f[2] != Auto && f[2] != Nothing && !f[2].StartsWith(FileOf) && !Regex.IsMatch(f[2], @"\Aid:[0-9]{1,12}\z")) return;
        lock (slots) if (picks.Count < MostPicks && !picks.Exists(p => p.Song == f[0])) picks.Add(new Pick { Song = f[0], Shift = (int)SceneItem.Within(shift, -300, 300), From = f[2] });
    }

    static Song FromPick(string from, bool ask)
    {
        if (from.StartsWith(FileOf)) return Read(from.Substring(FileOf.Length));
        if (!ask || !from.StartsWith(Id)) return null;
        var r = new System.Web.Script.Serialization.JavaScriptSerializer { MaxJsonLength = 20000000 }.DeserializeObject(Fetch("https://lrclib.net/api/get/" + from.Substring(Id.Length))) as Dictionary<string, object>;
        return r == null ? null : Song.Parse(Str(r, "syncedLyrics")) ?? Song.Parse(Str(r, "plainLyrics"));
    }

    static string Str(Dictionary<string, object> r, string key) { object v; return r.TryGetValue(key, out v) ? v as string ?? "" : ""; }

    // Auswahl für ein Lied: Treffer bei LRCLIB und passende Dateien aus dem Ordner. Wirft bei Netzwerkfehlern.
    public class Hit { public string From, Name; public double Length; public bool Timed; }
    public static List<Hit> Hits(string words)
    {
        var list = new List<Hit>();
        string where = folder;
        if (where.Length > 0)
            try
            {
                var parts = new List<string>(Regex.Split(words, @"\s+")).ConvertAll(Plain);
                parts.RemoveAll(p => p.Length == 0);
                lock (reading)
                    foreach (var f in Index(where))
                        if (parts.Count > 0 && list.Count < 50 && parts.TrueForAll(p => f.Key.Contains(p)) && !list.Exists(h => h.From == FileOf + f.Value)) list.Add(new Hit { From = FileOf + f.Value, Name = Path.GetFileName(f.Value), Timed = true });
            }
            catch (Exception) { }        // Ordner weg oder gesperrt
        if (!Online) return list;
        var all = new System.Web.Script.Serialization.JavaScriptSerializer { MaxJsonLength = 20000000 }.DeserializeObject(Fetch("https://lrclib.net/api/search?q=" + Uri.EscapeDataString(words))) as object[];
        foreach (var o in all ?? new object[0])
        {
            var r = o as Dictionary<string, object>;
            object id, d;
            if (r == null || !r.TryGetValue("id", out id) || !(id is int || id is long) || (Str(r, "syncedLyrics") + Str(r, "plainLyrics")).Length == 0) continue;
            string name = Str(r, "artistName") + " – " + Str(r, "trackName");
            list.Add(new Hit { From = Id + id, Name = Preset.Printable(name) ? name : "?", Timed = Str(r, "syncedLyrics").Length > 0, Length = r.TryGetValue("duration", out d) && d != null ? Convert.ToDouble(d, System.Globalization.CultureInfo.InvariantCulture) : 0 });
        }
        return list;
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
            var pick = picks.Find(p => p.Song == SongKey(title, artist));
            string from = pick == null ? Auto : pick.From;
            ThreadPool.QueueUserWorkItem(delegate
            {
                Song found = null;
                bool failed = false;
                if (from == Nothing) where = "";
                try { if (from != Auto && from != Nothing) found = FromPick(from, ask); } catch (Exception) { }          // gibt es nicht mehr: wieder von selbst suchen
                if (from == Nothing) ask = false;
                try { if (found == null && where.Length > 0) found = FromFolder(where, title, artist); } catch (Exception) { }     // Ordner weg oder gesperrt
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
            var index = Index(where);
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

    static Dictionary<string, string> Index(string where)
    {
        var index = files;
        if (index != null && filesOf == where && unchecked(Environment.TickCount - filesAt) <= 300000) return index;
        index = new Dictionary<string, string>();
        Collect(new DirectoryInfo(where), index, 0);
        files = index;
        filesOf = where;
        filesAt = Environment.TickCount;
        return index;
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

// Falscher Text? Einen anderen Treffer wählen und den Versatz für dieses eine Lied einstellen
class LyricsPickForm : TermForm
{
    readonly TermList list;
    readonly TermField search;
    readonly TermButton go;
    readonly List<LyricsData.Hit> hits = new List<LyricsData.Hit>();
    int asked;

    public LyricsPickForm(NowPlaying song) : base("Text für dieses Lied", 640, 470)
    {
        ShowInTaskbar = false;
        StartPosition = FormStartPosition.CenterParent;
        string name = song.Artist.Length > 0 ? song.Artist + " – " + song.Title : song.Title;
        var head = Theme.MakeLabel("", Theme.Green, 24, 46);
        head.Text = name.Length > 74 ? name.Substring(0, 73) + "…" : name;
        Controls.Add(head);
        string who = LyricsData.Who(song.Artist), bare = LyricsData.Bare(song.Title);
        search = new TermField((bare.IndexOf(" - ") > 0 ? "" : who + " ") + bare, 24, 74, 460, 28);
        search.Box.AccessibleName = Lang.T("SUCHE");
        search.Box.MaxLength = 120;
        Controls.Add(search);
        go = new TermButton("SUCHEN", 496, 74, 120, 28);
        go.Click += (s, e) => Look();
        Controls.Add(go);
        list = new TermList(24, 112, 592, 218) { Checks = false };
        list.AccessibleName = Lang.T("Text für dieses Lied");
        Controls.Add(list);
        var pick = LyricsData.Picked(song);
        hits.Add(new LyricsData.Hit { From = LyricsData.Auto, Name = Lang.T("VON SELBST WÄHLEN") });
        hits.Add(new LyricsData.Hit { From = LyricsData.Nothing, Name = Lang.T("KEINEN TEXT ZEIGEN") });
        if (pick != null && pick.From != LyricsData.Auto && pick.From != LyricsData.Nothing) hits.Add(new LyricsData.Hit { From = pick.From, Name = Lang.T("BISHERIGE WAHL") });
        Fill(pick == null ? LyricsData.Auto : pick.From);
        var shift = new TermValue("VERSATZ FÜR DIESES LIED", null, 0, 24, 342, 592, 46);
        shift.SetRange(-150, 150, pick == null ? 0 : pick.Shift);
        shift.Format = v => (v > 0 ? "+" : "") + (v / 10.0).ToString("0.0", Lang.Culture) + " s";
        Controls.Add(shift);
        var cancel = new TermButton("ABBRECHEN", 368, 420, 120, 28);
        cancel.DialogResult = DialogResult.Cancel;
        var ok = new TermButton("OK", 496, 420, 120, 28);
        ok.Primary = true;
        ok.Click += (s, e) =>
        {
            LyricsData.Choose(song, hits[Math.Max(0, list.Selected)].From, shift.Value);
            Chats.Chosen();
            DialogResult = DialogResult.OK;
        };
        list.EditRequested += (s, e) => ok.PerformClick();
        Controls.Add(cancel);
        Controls.Add(ok);
        CancelButton = cancel;
        ActiveControl = list;
        Finish();
        Shown += (s, e) => Look();
    }

    // Eingabe im Suchfeld sucht, sonst übernimmt sie
    protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
    {
        if (keyData == Keys.Enter && search.Box.Focused) { Look(); return true; }
        return base.ProcessCmdKey(ref msg, keyData);
    }

    void Fill(string chosen)
    {
        list.Items.Clear();
        foreach (var h in hits)
        {
            var t = TimeSpan.FromSeconds((int)h.Length);
            string end = (h.Length > 0 ? "  " + (int)t.TotalMinutes + ":" + t.Seconds.ToString("00") : "") + (h.From.StartsWith(LyricsData.Id) && !h.Timed ? "  " + Lang.T("OHNE ZEITEN") : "");
            int room = 76 - end.Length;
            list.Items.Add(new Entry(true, (h.Name.Length > room ? h.Name.Substring(0, room - 1) + "…" : h.Name) + end));
        }
        list.Selected = Math.Max(0, hits.FindIndex(h => h.From == chosen));
        list.Invalidate();
    }

    void Look()
    {
        string words = search.Box.Text.Trim();
        if (words.Length == 0 || !LyricsData.Ready) return;
        int mine = ++asked;
        go.Text = Lang.T("SUCHT …");
        ThreadPool.QueueUserWorkItem(delegate
        {
            List<LyricsData.Hit> found = null;
            try { found = LyricsData.Hits(words); } catch (Exception) { }
            try { BeginInvoke((MethodInvoker)delegate { if (!IsDisposed && mine == asked) Show(found); }); }
            catch (InvalidOperationException) { }       // Fenster schon zu
        });
    }

    void Show(List<LyricsData.Hit> found)
    {
        go.Text = Lang.T(found == null ? "OFFLINE" : "SUCHEN");
        if (found == null) return;
        string chosen = hits[Math.Max(0, list.Selected)].From;
        hits.RemoveAll(h => h.From.Length > 0 && h.From != LyricsData.Nothing && h.From != chosen);
        foreach (var h in found) { hits.RemoveAll(o => o.From == h.From); hits.Add(h); }
        Fill(chosen);
    }
}

}
