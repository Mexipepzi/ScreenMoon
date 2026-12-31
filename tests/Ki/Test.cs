// Prüft die Felder "KI" und "Benachrichtigungen" unter Windows, auch im echten Vollbild mit simulierter Maus.
// Nur für ein Wegwerf-Windows (GitHub Actions). Aufruf: KiTest.exe Pfad\zur\ScreenMoon.exe Ordner\für\Bilder
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows.Forms;

namespace ScreenMoon
{

static class KiTest
{
    [DllImport("user32.dll")] static extern bool SetCursorPos(int x, int y);
    [DllImport("user32.dll")] static extern void mouse_event(uint flags, int dx, int dy, uint data, UIntPtr extra);
    [DllImport("user32.dll")] static extern bool IsZoomed(IntPtr h);
    [DllImport("user32.dll")] static extern int GetWindowLong(IntPtr h, int index);
    [DllImport("user32.dll")] static extern IntPtr WindowFromPoint(Point p);
    [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr h, out uint id);

    static string exe, pictures;
    static int bad;

    static void Check(bool ok, string what) { if (!ok) bad++; Console.WriteLine((ok ? "ok   " : "FAIL ") + what); }

    static bool Until(Func<bool> what, double seconds = 10)
    {
        var q = Stopwatch.StartNew();
        while (q.Elapsed.TotalSeconds < seconds)
        {
            if (what()) return true;
            Application.DoEvents();
            System.Threading.Thread.Sleep(20);
        }
        return false;
    }
    static void Wait(double seconds) { Until(() => false, seconds); }

    static void Shot(string name)
    {
        var r = Screen.PrimaryScreen.Bounds;
        using (var b = new Bitmap(r.Width, r.Height))
        {
            using (var g = Graphics.FromImage(b)) g.CopyFromScreen(r.Location, Point.Empty, r.Size);
            b.Save(Path.Combine(pictures, name + ".png"));
        }
    }

    static T Field<T>(object o, string name)
    {
        for (var t = o.GetType(); t != null; t = t.BaseType)
        {
            var f = t.GetField(name, BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public | BindingFlags.DeclaredOnly);
            if (f != null) return (T)f.GetValue(o);
        }
        throw new MissingFieldException(name);
    }

    [STAThread]
    static int Main(string[] args)
    {
        // Kopie dieses Programms unter dem Namen claude.exe: steht für das Fenster einer KI
        if (args.Length == 1 && args[0] == "-window")
        {
            var w = new Form { Text = "Claude", WindowState = FormWindowState.Maximized, BackColor = Color.Beige };
            w.Controls.Add(new TextBox { Dock = DockStyle.Bottom });
            Application.Run(w);
            return 0;
        }
        Console.OutputEncoding = Encoding.UTF8;
        if (args.Length > 0 && args[0] == "-p") return FakeClaude(args);
        exe = Path.GetFullPath(args[0]);
        pictures = Directory.CreateDirectory(args[1]).FullName;
        Application.EnableVisualStyles();
        Program.BaseDir = Path.GetTempPath();
        Lang.Set("de");
        string only = args.Length > 2 ? args[2] : "";
        try
        {
            if (only == "serve") { Serve(); return 0; }
            if (only == "chat") { RealChat(); return bad; }
            if (only == "songtext") { SongLogic(); SongPictures(); Console.WriteLine(bad == 0 ? "ALLES OK" : bad + " FEHLER"); return bad; }
            if (only == "desktop") { DeskTexts(); DeskLogic(); DeskReal(); Console.WriteLine(bad == 0 ? "ALLES OK" : bad + " FEHLER"); return bad; }
            if (only == "desktop-fenster") { DeskTexts(); DeskLogic(); Console.WriteLine(bad == 0 ? "ALLES OK" : bad + " FEHLER"); return bad; }
            if (only == "tasten") { Keyboard(); Console.WriteLine(bad == 0 ? "ALLES OK" : bad + " FEHLER"); return bad; }
            if (only == "ziehen") { Drag(); Console.WriteLine(bad == 0 ? "ALLES OK" : bad + " FEHLER"); return bad; }
            Texts(); Reading(); SongLogic(); SongPictures(); SongWindows(); Files(); Hooks(); Messages(); Windows_(); FullScreen(); Chatting(); Editor(); Drag(); Keyboard(); DeskTexts(); DeskLogic(); DeskReal();
        }
        catch (Exception e) { bad++; Console.WriteLine("FAIL " + e); }
        foreach (var p in Process.GetProcessesByName("claude")) try { p.Kill(); } catch (Exception) { }
        Console.WriteLine(bad == 0 ? "ALLES OK" : bad + " FEHLER");
        return bad == 0 ? 0 : 1;
    }

    // für den Versuch mit dem echten Claude Code: alles erlauben, Auswahl mit der zweiten Antwort
    static void Serve()
    {
        ClaudeCode.Command = exe;
        ClaudeCode.Connect(true);
        Agents.Run(true);
        Console.WriteLine("bereit");
        var seen = new List<int>();
        Until(() =>
        {
            foreach (var c in Agents.All(true))
            {
                if (seen.Contains(c.Id)) continue;
                seen.Add(c.Id);
                Console.WriteLine("Karte: " + c.Tool + " | " + c.Project + " | " + c.Text + " | " + string.Join(",", Array.ConvertAll(c.Parents, i => i.ToString())));
                if (c.Question != null) Agents.Choose(c, c.Question.Options[1].Key); else if (c.Asks) Agents.Allow(c);
            }
            return false;
        }, 60);
    }

    // mit dem echten Claude Code: dem neuesten Chat antworten, einmal direkt und einmal als Kopie
    static void RealChat()
    {
        Console.WriteLine("Programm: " + Chats.Program());
        foreach (bool copy in new[] { false, true })
        {
            var c = Chats.Look()[0];
            int before = c.Lines.Count;
            Chats.Send(c, "Größer, \"bitte\" & %PATH% <b>\nzweite Zeile 😀", copy);
            Until(() => !Chats.Working(c), 60);
            var now = Chats.Look();
            foreach (var l in now[0].Lines) Console.WriteLine((l.Mine ? "ich: " : "KI:  ") + l.Text.Replace("\n", " / "));
            Check(Chats.Problem(c) == "" && now[0].Lines.Count == before + 2 && now[0].Lines[before].Mine && now[0].Lines[before].Text == "Größer, \"bitte\" & %PATH% <b>\nzweite Zeile 😀" && (now[0].Id != c.Id) == copy, (copy ? "Kopie" : "direkt") + ", offen: " + c.Open + ", " + Chats.Problem(c));
        }
    }

    static void Texts()
    {
        var missing = new List<string>();
        Lang.Missing = s => { if (!missing.Contains(s)) missing.Add(s); };
        Lang.Set("en");
        foreach (bool real in new[] { false, true })
            using (var f = new SceneForm(new Scene(), null, false))
            {
                f.Show();
                var st = Field<EditStage>(f, "stage");
                foreach (var k in new[] { ItemKind.Agents, ItemKind.Notices, ItemKind.Lyrics })
                {
                    st.Scene.Items.Add(new SceneItem { Kind = k, Size = 0.03, Back = Color.Black, Wind = real, Chat = k == ItemKind.Agents && !real ? 1 : 0 });
                    st.Changed();
                    st.Pick(st.Scene.Items.Count - 1);
                    Wait(0.2);
                }
            }
        foreach (var source in new[] { "", "ChatGPT" })
            foreach (bool menu in new[] { false, true })
            {
                Chats.Source = source;
                Feed.Build(new SceneItem { Kind = ItemKind.Agents, Size = 0.03, Chat = 1, Wind = true }, new Size(1600, 900), new FeedView { Menu = menu });
            }
        Chats.Source = "";
        using (var f = new LinksForm()) { f.Show(); Wait(0.2); }
        using (var f = new LyricsForm()) { f.Show(); Wait(0.2); }
        LyricsData.Choose(Song("Lied", "Band", 70, 0), "datei:x.lrc", 5);
        using (var f = new LyricsPickForm(Song("Lied", "Band", 70, 0))) { f.Show(); Wait(0.2); }
        LyricsData.Choose(Song("Lied", "Band", 70, 0), LyricsData.Auto, 0);
        foreach (var t in new[] { "SUCHT …", "OFFLINE", "OHNE ZEITEN", "SPIEL ZUERST DAS LIED AB, DAS DU ÄNDERN WILLST." }) Lang.T(t);
        LyricsPainter.Build(new SceneItem { Kind = ItemKind.Lyrics }, new Size(1600, 900), null, true, false);
        Lang.Missing = null;
        Lang.Set("de");
        missing.RemoveAll(s => s == "CLAUDE CODE" || s == "OK" || s == "10" || s.Length == 1);
        Check(missing.Count == 0, "Übersetzungen vollständig " + string.Join(" / ", missing.ToArray()));
    }

    static void Reading()
    {
        foreach (var i in new[] { new SceneItem { Kind = ItemKind.Agents, Words = false, Range = true, Wind = true, Back = Color.Black }, new SceneItem { Kind = ItemKind.Notices, Precision = 5, Words = true, Range = false } })
            Check(SceneItem.Parse(i.Line).Line == i.Line && SceneItem.Parse(i.Line).Kind == i.Kind, "gespeichert und gelesen: " + i.Line);
        var plain = SceneItem.Parse(new SceneItem { Kind = ItemKind.Agents, Bubbles = true, Clear = 35 }.Line);
        Check(plain.Bubbles && plain.Clear == 35 && !SceneItem.Parse(new SceneItem { Kind = ItemKind.Notices, Clear = 100 }.Line).Bubbles, "Stil und Durchsichtigkeit gespeichert");
        var shaped = new SceneItem { Kind = ItemKind.Notices, Bubbles = true, Clear = 100, Form = SceneItem.Pixels, Grain = 10, Frame = SceneItem.NoFrame };
        var back = SceneItem.Parse(shaped.Line);
        Check(back.Line == shaped.Line && back.Form == shaped.Form && back.Grain == 10 && back.Frame == shaped.Frame && back.Bubbles && back.Clear == 100, "Form, Pixelgröße und Rahmen gespeichert");
        var talk = SceneItem.Parse(new SceneItem { Kind = ItemKind.Agents, Chat = 3, Frame = SceneItem.NoFrame, Grain = 10, Form = SceneItem.Pixels, Bubbles = true, Clear = 100 }.Line);
        Check(talk.Chat == 3 && talk.Frame == SceneItem.NoFrame && talk.Grain == 10, "Chatverlauf gespeichert");
        var older = SceneItem.Parse("ki|5000|5000|260|1|FFFFFF|303442|0|1030|1|1|0|0");
        Check(older.Chat == 0 && older.Bubbles && older.Clear == 30 && older.Form == SceneItem.Rounded && older.Grain == 5 && older.Frame == SceneItem.Thin, "Element der vorigen Testfassung gelesen");
        foreach (bool bubbles in new[] { false, true })
            foreach (bool button in new[] { false, true })
                Check(Feed.Build(new SceneItem { Kind = ItemKind.Agents, Size = 0.03, Bubbles = bubbles, Range = button }, new Size(1600, 900), new FeedView { Example = true }).Parts.Exists(q => q.Id != null && q.Id.StartsWith("ki-app-")) == button, "Knopf zum Öffnen " + (button ? "an" : "aus") + (bubbles ? ", Chatblasen" : ", Karte"));
        string text = "Ein Satz mit C:\\sehr\\langer\\Pfad\\ohne\\Leerzeichen\\darin.txt und mehr\n\n  eingerückt";
        var lines = Feed.Wrap(text, 1, 9);
        Check(string.Join("", lines.ToArray()) == text.Replace("\n", "") && lines.Count > 4, "Umbruch lässt nichts weg (" + lines.Count + " Zeilen)");
        Check(Agents.Clean("a\u202Eb\u0007c\r\nd") == "a\uFFFDb\uFFFDc\nd", "versteckte Zeichen werden sichtbar");
        foreach (var c in new[] { "chrome|ChatGPT - Google Chrome|ChatGPT", "msedge|Neue Seite und 1 weitere Seite - Persönlich – Microsoft Edge|", "chrome|Urlaub planen - Claude - Google Chrome|Claude", "chrome|Google Gemini - Google Chrome|Gemini", "chrome|Claude Monet – Wikipedia - Google Chrome|", "claude|Claude|Claude", "notepad|ChatGPT.txt|" })
        {
            var p = c.Split('|');
            string got = AgentWindows.Label(new AgentWindows.Found { Name = p[0], Title = p[1] }) ?? "";
            Check(got == p[2], "Fenster \"" + p[1] + "\" -> \"" + got + "\"");
        }
    }

    // ---------- Songtexte. Die Zeilen sind erfunden, das Internet ist nachgestellt.
    const string Lrc = "[ar:Testband]\n[offset:+500]\n[00:01.50]Erste Zeile\n[00:10.5][00:20.500]Kommt zweimal\n[00:15.50]<00:15.50>Mit <00:16.00>Wortzeiten\n[00:18.50]\n[01:00.50]Schluss\n";

    static NowPlaying Song(string title, string artist, double length, double at) { return new NowPlaying { Title = title, Artist = artist, Length = length, Start = at, Playing = true }; }

    static LyricsData.Slot Search(NowPlaying m)
    {
        Until(() => LyricsData.Get(m).State != LyricsData.State.Searching, 5);
        return LyricsData.Get(m);
    }

    static void SongLogic()
    {
        var s = ScreenMoon.Song.Parse(Lrc);
        Check(s.Timed && string.Join("|", s.Rows.ConvertAll(r => r.At.ToString(System.Globalization.CultureInfo.InvariantCulture) + r.Text).ToArray()) == "1Erste Zeile|10Kommt zweimal|15Mit Wortzeiten|18|20Kommt zweimal|60Schluss", "LRC gelesen");
        Check(s.Place(0, 70, 0) == -1 && s.Place(1, 70, 0) == 0 && s.Place(16, 70, 0) == 2 && s.Place(69, 70, 0) == 5, "richtige Zeile zur Zeit");
        double before = -1; bool forward = true;
        for (double t = 0; t < 70; t += 0.01) { double p = s.Place(t, 70, 0.4); forward &= p >= before - 1e-9 && p - before < 0.2; before = p; }
        Check(forward && Math.Abs(s.Place(10, 70, 0.4) - 0.5) < 0.01 && before == 5, "gleitet ohne Sprung");
        Check(!ScreenMoon.Song.Parse("nur\n\nText").Timed && ScreenMoon.Song.Parse("[ti:x]\n \n") == null && ScreenMoon.Song.Parse("") == null, "ohne Zeiten, leer");
        foreach (var c in new[] { "Lied (Official Video)|Lied", "Lied [Remastered 2011]|Lied", "Lied - Remastered 2011|Lied", "Lied (feat. Wer)|Lied", "Lied feat. Wer|Lied", "Lied (Teil 2)|Lied (Teil 2)", "Lied (Within)|Lied (Within)", "(Official Video)|(Official Video)" })
            Check(LyricsData.Bare(c.Split('|')[0]) == c.Split('|')[1], "Titel: " + c + " -> " + LyricsData.Bare(c.Split('|')[0]));
        Check(string.Join("/", LyricsData.Guesses("Band - Lied (Official Video)", "BandVEVO").ConvertAll(g => g[1] + ":" + g[0]).ToArray()) == "Band:Band - Lied/Band:Lied", "Titel aus dem Browser zerlegt");

        var it = new SceneItem { Kind = ItemKind.Lyrics, Lines = 4, Align = 2, Form = 1, Shift = -23, Range = false, Font = 1 };
        var back = SceneItem.Parse(it.Line);
        Check(back.Line == it.Line && back.Lyrics && back.Lines == 4 && back.Align == 2 && back.Form == 1 && back.Shift == -23 && !back.Range, "Element gespeichert: " + it.Line);
        Check(SceneItem.Parse("songtext|5000|5000|500|1|FFFFFF|-|0|99999|77|-3|1|0") != null, "kaputte Werte werden begrenzt");

        // Aussehen: gespeichert, begrenzt, für ältere Versionen lesbar
        var names = typeof(LyricsLook).GetFields();
        var random = new Random(1);
        bool same = true;
        for (int n0 = 0; n0 < 300; n0++)
        {
            var l = new LyricsLook { Fill = random.Next(3), Edge = random.Next(4), Strength = random.Next(1, 11), Cover = random.Next(2) == 1, Bold = random.Next(2) == 1, Italic = random.Next(2) == 1, Caps = random.Next(2) == 1, Karaoke = random.Next(2) == 1, Title = random.Next(2) == 1, Letters = random.Next(51), Move = random.Next(5), Tempo = random.Next(1, 11), Wide = random.Next(8, 51), Gap = random.Next(201), Focus = random.Next(3), Pale = random.Next(101), Pause = random.Next(3), Clear = random.Next(101), Round = random.Next(11), Now = random.Next(2) == 1 ? Color.Empty : Color.FromArgb(255, 1, 2, random.Next(256)), Second = Color.FromArgb(255, random.Next(256), 0, 9) };
            var again = LyricsLook.Parse(l.Line);
            foreach (var f in names) if (!f.IsStatic && !(f.FieldType == typeof(Color) ? ((Color)f.GetValue(l)).ToArgb() == ((Color)f.GetValue(again)).ToArgb() : f.GetValue(l).Equals(f.GetValue(again)))) { same = false; Console.WriteLine(f.Name + ": " + l.Line); }
            same &= l.Line.StartsWith("0") && l.Line.IndexOf('|') < 0;
        }
        Check(same && new LyricsLook().Line == "0" && LyricsLook.Parse("1").Line == "0" && LyricsLook.Parse("0,s99,w-3,m9,Nxx,q1,,z").Line == "0,s10,m4", "Aussehen gespeichert: " + LyricsLook.Parse("0,s99,w-3,m9,Nxx,q1,,z").Line);
        // Karaoke: mit Zeiten der Wörter genau, sonst geschätzt
        var kara = ScreenMoon.Song.Parse("[00:10.00]<00:10.00>eins <00:12.00>zwei <00:13.00>drei\n[00:20.00]Ohne Wortzeiten\n[00:24.00]");
        Check(kara.Rows[0].Text == "eins zwei drei" && kara.Sung(0, 9, 30) == 0 && Math.Abs(kara.Sung(0, 12, 30) - 5 / 14.0) < 0.001 && Math.Abs(kara.Sung(0, 12.5, 30) - 7.5 / 14) < 0.001 && kara.Sung(0, 19, 30) == 1, "Karaoke nach Wörtern");
        Check(kara.Sung(1, 20, 30) == 0 && kara.Sung(1, 21, 30) > 0.2 && kara.Sung(1, 23.9, 30) == 1 && Math.Abs(kara.Rest(2, 27, 30) - 0.5) < 0.001, "Karaoke geschätzt, Pause gemessen");
        Check(kara.WithLead().Rows.Count == 4 && kara.WithLead().Place(5, 30, 0) == 0 && s.WithLead() == s, "Vorspiel zählt als Pause");

        // Internet nachgestellt
        var asked = new List<string>();
        var real = LyricsData.Fetch;
        bool down = false;
        Func<double, string, string, string> hit = (d, synced, plain) => AgentJson.Write(new object[] { Map("trackName", "Lied", "artistName", "Band", "duration", d, "instrumental", false, "syncedLyrics", synced, "plainLyrics", plain) });
        string answer = "[]";
        LyricsData.Fetch = url => { lock (asked) asked.Add(url); if (down) throw new IOException("kein Internet"); return answer; };
        LyricsData.Patience = 0;
        LyricsData.Use(false, "");
        Check(LyricsData.Get(Song("Lied", "Band", 70, 0)).State == LyricsData.State.Off, "ohne Quelle aus");
        Wait(0.2);
        Check(asked.Count == 0, "ohne Zustimmung geht nichts ins Internet");
        LyricsData.Use(true, ""); answer = hit(71, Lrc, "Erste Zeile");
        Check(Search(Song("Lied & Mehr?", "Band", 70, 0)).State == LyricsData.State.None, "anderer Titel wird nicht genommen");
        Check(asked[0] == "https://lrclib.net/api/search?track_name=Lied%20%26%20Mehr%3F&artist_name=Band", "Anfrage: " + asked[0]);
        var got = Search(Song("Lied", "Band", 70, 0));
        Check(got.State == LyricsData.State.Found && got.Song.Timed, "gefunden, mit Zeiten");
        int n = asked.Count; Search(Song("Lied", "Band", 70, 5)); Check(asked.Count == n, "jedes Lied nur einmal gefragt");
        LyricsData.Use(true, ""); answer = hit(95, Lrc, "Erste Zeile");
        Check(!Search(Song("Lied", "Band", 70, 0)).Song.Timed, "andere Länge: Text ohne Zeiten");
        LyricsData.Use(true, ""); down = true;
        Check(Search(Song("Lied", "Band", 70, 0)).State == LyricsData.State.Failed, "kein Internet"); down = false;
        LyricsData.Patience = 60000; LyricsData.Use(true, ""); n = asked.Count; LyricsData.Get(Song("Lied", "Band", 70, 0)); Wait(0.2);
        Check(asked.Count == n, "kurz angespielte Lieder lösen keine Anfrage aus"); LyricsData.Patience = 0;

        // anderer Text und Versatz, für dieses Lied gemerkt
        var lied = Song("Lied", "Band", 70, 0); var anderes = Song("Anderes", "Band", 70, 0);
        LyricsData.Use(true, ""); answer = AgentJson.Write(new object[] { Map("id", 77, "trackName", "Lied", "artistName", "Band", "duration", 95.0, "syncedLyrics", Lrc, "plainLyrics", ""), Map("id", 78, "trackName", "Leer", "artistName", "Band", "syncedLyrics", null, "plainLyrics", null) });
        var hits = LyricsData.Hits("Lied Band");
        Check(hits.Count == 1 && hits[0].From == "id:77" && hits[0].Timed && hits[0].Length == 95 && asked[asked.Count - 1] == "https://lrclib.net/api/search?q=Lied%20Band", "Treffer zur Auswahl: " + asked[asked.Count - 1]);
        answer = AgentJson.Write(Map("id", 77, "syncedLyrics", "[00:02.00]Der andere Text", "plainLyrics", ""));
        LyricsData.Choose(lied, "id:77", 15);
        got = Search(lied);
        Check(got.State == LyricsData.State.Found && got.Song.Timed && got.Song.Rows[0].Text == "Der andere Text" && asked[asked.Count - 1] == "https://lrclib.net/api/get/77" && LyricsData.Picked(Song("Lied", "Band", 3, 0)).Shift == 15 && LyricsData.Picked(anderes) == null, "gewählter Treffer gilt nur für dieses Lied");
        var kept = new Settings { Scene = new Scene() };
        string withPick = Package.Write("x", kept, Part.All);
        Check(kept.Text().Contains("Songtext=" + LyricsData.PickLines[0] + "\r\n"), "Wahl gespeichert: " + LyricsData.PickLines[0]);
        n = asked.Count; LyricsData.Choose(lied, LyricsData.Nothing, 0);
        Check(Search(lied).State == LyricsData.State.None && asked.Count == n, "kein Text gewünscht: nichts gesucht");
        string saved = LyricsData.PickLines[0];
        LyricsData.Choose(lied, LyricsData.Auto, 0);
        Check(LyricsData.PickLines.Count == 0, "von selbst: nichts mehr gemerkt");
        Check(Package.Write("x", kept, Part.All) == withPick, "Wahl steht nicht im geteilten Paket");
        foreach (var l in new[] { saved, saved, "x", "a/b|x|", "ab|5|id:1/../x", "cd|9999|" }) LyricsData.AddPick(l);
        Check(LyricsData.PickLines.Count == 2 && LyricsData.PickLines[1] == "cd|300|", "gemerkte Wahl gelesen, Unsinn weggelassen: " + string.Join(" ", LyricsData.PickLines.ToArray()));
        LyricsData.Choose(lied, LyricsData.Auto, 0);

        // eigener Ordner
        string dir = Directory.CreateDirectory(Path.Combine(Path.GetTempPath(), "songtexte", "Band")).Parent.FullName;
        File.WriteAllText(Path.Combine(dir, "Band", "03 - Bänd - Lied.lrc"), "[00:01.00]Aus dem Ordner");
        LyricsData.Use(false, dir); n = asked.Count;
        got = Search(Song("Lied (Official Audio)", "Band", 70, 0));
        Check(got.State == LyricsData.State.Found && got.Song.Rows[0].Text == "Aus dem Ordner" && asked.Count == n, "aus dem Ordner, ohne Internet");

        hits = LyricsData.Hits("lied BAND");
        Check(hits.Count == 1 && hits[0].Name == "03 - Bänd - Lied.lrc" && LyricsData.Hits("Mond").Count == 0, "Dateien zur Auswahl");
        LyricsData.Choose(anderes, hits[0].From, 0);
        Check(Search(anderes).Song.Rows[0].Text == "Aus dem Ordner", "gewählte Datei");
        LyricsData.Choose(anderes, LyricsData.Auto, 0);

        // Einstellungen: gespeichert, aber nicht im geteilten Paket
        LyricsData.Use(true, dir);
        var set = new Settings(); set.Scene = new Scene(); set.Scene.Items.Clear(); set.Scene.Items.Add(it);
        string problem, code = Package.Write("x", set, Part.All);
        Check(set.Text().Contains("Songtexte=1|" + dir) && Package.Read(code, out problem).Values.Scene.Items[0].Line == it.Line && LyricsData.Online, "Quelle gespeichert, Element im Paket");
        LyricsData.Use(false, "");
        Package.Read(code, out problem);
        Check(!LyricsData.Online && LyricsData.Folder == "", "ein Paket schaltet die Quelle nicht ein");
        LyricsData.Fetch = real;
    }

    static void SongPictures()
    {
        string text = "[00:00.00]Der Mond geht über den Dächern auf\n[00:04.00]und jedes Fenster wird langsam leise\n[00:08.00]Ich drehe das Licht ein kleines Stück herunter und höre dem Regen noch eine ganze Weile zu\n[00:12.00]\n[00:16.00]Morgen ist auch noch ein Tag\n[00:20.00]Gute Nacht, Bildschirm\n[00:24.00]Gute Nacht, Welt";
        string dir = Directory.CreateDirectory(Path.Combine(Path.GetTempPath(), "songtexte2")).FullName;
        File.WriteAllText(Path.Combine(dir, "Test - Mond.lrc"), text);
        File.WriteAllText(Path.Combine(dir, "Test - Ohne.lrc"), System.Text.RegularExpressions.Regex.Replace(text, @"\[.*?\]", ""));
        LyricsData.Patience = 0; LyricsData.Use(false, dir);
        var size = new Size(1600, 900);
        int k = 0;
        foreach (var it in new[]
        {
            new SceneItem { Kind = ItemKind.Lyrics, Size = 0.05, Font = 1 },
            new SceneItem { Kind = ItemKind.Lyrics, Size = 0.06, Font = 5, Font2 = 1, Lines = 3, Align = 0, Form = 1, Fore = Color.Gold, Back = Color.FromArgb(40, 20, 60) },
            new SceneItem { Kind = ItemKind.Lyrics, Size = 0.08, Font = 1, Lines = 0 },
            new SceneItem { Kind = ItemKind.Lyrics, Size = 0.04, Font = 0, Lines = 4, Align = 2, Form = 2 }
        })
        {
            foreach (var what in new[] { "8", "10", "14", "22", "ohne" })
            {
                var m = what == "ohne" ? Song("Ohne", "Test", 30, 15) : Song("Mond", "Test", 30, double.Parse(what)); m.Playing = false;
                Search(m);
                var b = LyricsPainter.Build(it, size, m, false, false);
                bool inside = b.Parts.Count > 0 || (k == 2 && what == "8");      // einzelne Zeile, mitten im Wechsel
                foreach (var p in b.Parts) inside &= p.X >= b.Box.Left - 1 && p.X + p.W <= b.Box.Right + 1 && p.Y >= b.Box.Top - p.Em * 0.35 && p.Y + p.Em <= b.Box.Bottom + p.Em * 0.35;
                Check(inside && b.Box.Size == LyricsPainter.Build(it, size, null, true, true).Box.Size, "Songtext " + k + " bei " + what + ": " + b.Parts.Count + " Zeilen, alles im Feld");
                using (var pic = new Bitmap(size.Width, size.Height))
                {
                    using (var g = Graphics.FromImage(pic)) { g.Clear(Color.Black); ItemPainter.Draw(g, it, b, null); }
                    pic.Save(Path.Combine(pictures, "songtext-" + k + "-" + what + ".png"));
                }
            }
            k++;
        }
        SongLooks(dir);
        Check(LyricsPainter.Build(new SceneItem { Kind = ItemKind.Lyrics }, size, Song("Unbekannt", "Test", 30, 1), false, false).Parts.Count == 0, "kein Text gefunden: nichts zu sehen");
        Check(LyricsPainter.Build(new SceneItem { Kind = ItemKind.Lyrics }, size, null, false, false).Parts.Count == 0, "keine Musik: nichts zu sehen");
    }

    static int Hash(Bitmap b)
    {
        var d = b.LockBits(new Rectangle(0, 0, b.Width, b.Height), System.Drawing.Imaging.ImageLockMode.ReadOnly, System.Drawing.Imaging.PixelFormat.Format32bppArgb);
        var all = new int[b.Width * b.Height];
        System.Runtime.InteropServices.Marshal.Copy(d.Scan0, all, 0, all.Length);
        b.UnlockBits(d);
        int h = 17;
        foreach (int i in all) h = unchecked(h * 31 + i);
        return h;
    }

    // jeder Stil, jeder Übergang und jeder Effekt über das ganze Lied: im Feld bleiben, und jede sichtbare Änderung muss im Schlüssel stehen
    static void SongLooks(string dir)
    {
        File.WriteAllText(Path.Combine(dir, "Test - Look.lrc"), "[00:06.00]Der Mond geht über den Dächern auf\n[00:09.00]<00:09.00>und <00:09.40>jedes <00:10.00>Fenster <00:11.00>wird langsam leise\n[00:12.00]\n[00:15.00]Ich drehe das Licht ein kleines Stück herunter und höre noch eine ganze Weile zu\n[00:18.00]Gute Nacht");
        LyricsData.Use(false, dir);
        var tries = new List<KeyValuePair<string, SceneItem>>();
        Action<string, Action<SceneItem>> add = (name, set) => { var it = new SceneItem { Kind = ItemKind.Lyrics, Size = 0.07, Font = 1, Range = true }; set(it); tries.Add(new KeyValuePair<string, SceneItem>(name, SceneItem.Parse(it.Line))); };
        for (int i = 0; i < LyricsLook.StyleNames.Length; i++) { int n = i; add("stil-" + LyricsLook.StyleNames[i].ToLowerInvariant().Replace(' ', '-'), it => LyricsLook.Style(it, n)); }
        foreach (var n in new[] { "gleiten", "blenden", "zoom", "tippen", "seite" }) { int move = Array.IndexOf(new[] { "gleiten", "blenden", "zoom", "tippen", "seite" }, n); add("wechsel-" + n, it => { it.Look.Move = move; it.Look.Tempo = 2; it.Look.Pause = LyricsLook.Dots; }); }
        add("karaoke-ohne-farbe", it => it.Look.Karaoke = true);
        add("springend", it => it.Range = false);
        add("verlauf", it => { it.Look.Fill = LyricsLook.Gradient; it.Look.Edge = LyricsLook.Outline; it.Look.Strength = 10; it.Look.Italic = true; });
        add("eine-zeile", it => { it.Lines = 0; it.Look.Karaoke = true; it.Look.Letters = 30; it.Look.Wide = 14; it.Back = Color.DarkRed; it.Look.Round = 10; it.Look.Clear = 50; });
        add("oben", it => { it.Look.Focus = LyricsLook.Top; it.Lines = 2; it.Look.Gap = 0; });
        add("unten", it => { it.Look.Focus = LyricsLook.Bottom; it.Lines = 2; it.Look.Gap = 120; it.Look.Pale = 0; });
        var size = new Size(640, 360);
        Cover cover;
        using (var c = new Bitmap(64, 64)) using (var g = Graphics.FromImage(c)) { g.Clear(Color.Gray); g.FillRectangle(Brushes.Crimson, 0, 0, 64, 20); cover = new Cover(c); }
        Check(cover.Accent.R > 180 && cover.Accent.G < 80, "Farbe aus dem Cover: " + cover.Accent);
        foreach (var t in tries)
        {
            var it = t.Value;
            string wrong = "";
            var known = new Dictionary<string, int>();
            int frames = 0;
            using (var sheet = new Bitmap(size.Width * 4, size.Height * 2))
            using (var all = Graphics.FromImage(sheet))
            using (var pic = new Bitmap(size.Width, size.Height))
            using (var g = Graphics.FromImage(pic))
            {
                var show = new List<double> { 1, 4.5, 8, 8.96, 10.4, 13.5, 15.1, 16.5 };
                for (int step = 0; step <= 420; step++)
                {
                    double at = step * 0.05;
                    bool shown = show.Exists(z => Math.Abs(z - at) < 0.03);
                    if (step % 4 != 0 && !shown && (at < 8.5 || at > 9.6)) continue;
                    var m = Song("Look", "Test", 24, at); m.Playing = false; m.Cover = cover;
                    if (step == 0) Search(m);
                    var b = LyricsPainter.Build(it, size, m, false, false);
                    frames++;
                    foreach (var p in b.Parts) if (p.Value > 0.02 && !(((it.Look.Move == LyricsLook.Side && it.Range) || (p.X >= b.Box.Left - 1 && p.X + p.W <= b.Box.Right + 1)) && p.Y >= b.Box.Top - p.Em * 0.35 && p.Y + p.Em <= b.Box.Bottom + p.Em * 0.35)) wrong = at + " s: außerhalb, " + p.Text;
                    g.ResetClip(); g.Clear(Color.FromArgb(30, 60, 90));
                    ItemPainter.Draw(g, it, b, null);
                    var box = Rectangle.Ceiling(b.Box); box.Inflate(1, 1);
                    var edge = Color.FromArgb(30, 60, 90).ToArgb();
                    for (int x = 0; x < size.Width; x += 3) foreach (int y in new[] { box.Top - 1, box.Bottom + 1 }) if (y >= 0 && y < size.Height && pic.GetPixel(x, y).ToArgb() != edge) wrong = at + " s: neben dem Feld gezeichnet";
                    int h = Hash(pic), old;
                    if (known.TryGetValue(b.Key, out old) && old != h) wrong = at + " s: Bild anders, Schlüssel gleich";
                    known[b.Key] = h;
                    int cell = show.FindIndex(z => Math.Abs(z - at) < 0.03);
                    if (cell >= 0) all.DrawImage(pic, cell % 4 * size.Width, cell / 4 * size.Height, size.Width - 4, size.Height - 4);
                }
                sheet.Save(Path.Combine(pictures, "songlook-" + t.Key + ".png"));
            }
            Check(wrong == "" && known.Count > 3, "Aussehen " + t.Key + ": " + frames + " Bilder, " + known.Count + " verschieden" + (wrong == "" ? "" : ", FALSCH bei " + wrong));
        }
    }

    static T Find<T>(Control c) where T : Control
    {
        foreach (Control k in c.Controls) { var t = k as T ?? Find<T>(k); if (t != null) return t; }
        return null;
    }

    static void SongWindows()
    {
        var real = Media.Read;
        foreach (var l in new[] { "de", "en", "fr", "es", "tr", "pl" })
        {
            Lang.Set(l);
            var s = new Scene(); s.Items.Clear(); s.Items.Add(new SceneItem { Kind = ItemKind.Lyrics, Size = 0.05, Font = 1 });
            using (var f = new SceneForm(s, null, false))
            {
                f.TopMost = true; f.Show(); Field<EditStage>(f, "stage").Pick(0); Wait(0.6); Shot("gestalten-songtext-" + l);
                var tabs = Find<TermTabs>(Field<Panel>(f, "lyrics"));
                for (int n = 1; n < 4; n++) { tabs.Selected = n; Wait(0.2); Shot("gestalten-songtext-" + l + "-" + n); }
                // ein Regler auf jeder Seite wirkt auf das Element
                var picked = Field<EditStage>(f, "stage").Scene.Items[0];
                string old = picked.Line;
                foreach (Control page in tabs.Parent.Controls) if (page is Panel) foreach (Control c in page.Controls) if (c is TermValue) { ((TermValue)c).Value += 1; break; }
                Check(picked.Line != old && picked.Look.Letters + picked.Look.Pale + picked.Look.Wide != 0, "Einstellungen wirken: " + picked.Line);
            }
            using (var f = new LyricsForm()) { f.TopMost = true; f.Show(); Wait(0.3); Shot("songtext-quelle-" + l); }
            using (var f = new LyricsPickForm(Song("Mond", "Test", 30, 0))) { f.TopMost = true; f.Show(); Wait(0.5); Shot("songtext-wahl-" + l); }
        }
        Lang.Set("de");
        // im Vollbild läuft der Text mit
        var began = Stopwatch.StartNew();
        Media.Read = () => { var m = Song("Mond", "Test", 30, 2 + began.Elapsed.TotalSeconds); m.Rate = 1; return m; };
        var full = new Scene(); full.Items.Clear(); full.Items.Add(new SceneItem { Kind = ItemKind.Lyrics, Size = 0.06, Font = 1 });
        foreach (bool heavy in new[] { false, true })
        {
        if (heavy) { LyricsLook.Style(full.Items[0], 3); full.Items[0].Lines = 4; full.Items[0].Look.Karaoke = true; full.Items[0].Look.Caps = false; full.Items[0].Look.Fill = LyricsLook.Moving; began = Stopwatch.StartNew(); Until(() => { var m = Media.Get(); return m != null && m.Position < 5; }); }
        using (var f = new Form { FormBorderStyle = FormBorderStyle.None, WindowState = FormWindowState.Maximized, TopMost = true })
        {
            var st = new Stage(full, false) { Dock = DockStyle.Fill };
            f.Controls.Add(st); f.Show();
            var seen = new List<string>();
            var me = Process.GetCurrentProcess(); double cpu = me.TotalProcessorTime.TotalMilliseconds; var q = Stopwatch.StartNew();
            Until(() =>
            {
                var b = Field<ItemPainter.Block[]>(st, "blocks");
                if (b == null) return false;
                var p = b[0].Parts.Find(z => z.Value > 0.98);
                if (p != null && !seen.Contains(p.Text)) seen.Add(p.Text);
                return false;
            }, 8);
            me.Refresh();
            Console.WriteLine("Verbrauch" + (heavy ? " mit allen Effekten: " : ": ") + Math.Round((me.TotalProcessorTime.TotalMilliseconds - cpu) / q.ElapsedMilliseconds * 100) + " % eines Kerns");
            // woran es liegt: ein Bild ohne Fenster
            var block = LyricsPainter.Build(full.Items[0], st.Size, Song("Mond", "Test", 30, 9), false, false);
            using (var pic = new Bitmap(st.Width, st.Height, System.Drawing.Imaging.PixelFormat.Format32bppPArgb)) using (var g = Graphics.FromImage(pic))
            {
                ItemPainter.Draw(g, full.Items[0], block, null); var one = Stopwatch.StartNew();
                for (int n = 0; n < 20; n++) ItemPainter.Draw(g, full.Items[0], block, null);
                Console.WriteLine("Zeichnen: " + one.ElapsedMilliseconds / 20.0 + " ms bei " + st.Size);
            }
            Shot("songtext-vollbild" + (heavy ? "-effekte" : ""));
            Check(seen.Count >= 3 && seen[0].StartsWith("Der Mond") && seen[1].StartsWith("und jedes"), "läuft mit: " + string.Join(" / ", seen.ToArray()));
        }
        }
        Media.Read = real;
    }

    static void Files()
    {
        ClaudeCode.Folder = Directory.CreateDirectory(Path.Combine(Path.GetTempPath(), "ki-claude")).FullName;
        ClaudeCode.Command = exe;
        string file = Path.Combine(ClaudeCode.Folder, "settings.json");
        const string old = "{\"model\":\"opus\",\"zahl\":1.5,\"text\":\"Ä <b> \\\\ \\\" 😀\",\"hooks\":{\"Stop\":[{\"hooks\":[{\"type\":\"command\",\"command\":\"eigenes.exe\"}]}]},\"leer\":{},\"liste\":[],\"nichts\":null,\"ja\":true}";
        File.WriteAllText(file, old);
        ClaudeCode.Connect(true);
        string on = File.ReadAllText(file);
        Console.WriteLine(on);
        Check(ClaudeCode.Connected && on.Contains("eigenes.exe") && on.Contains("Ä <b>"), "verbunden, eigener Hook bleibt");
        ClaudeCode.Connect(true);
        Check(File.ReadAllText(file) == on, "zweimal verbinden ändert nichts");
        ClaudeCode.Connect(false);
        Check(AgentJson.Write(AgentJson.Read(File.ReadAllText(file))) == AgentJson.Write(AgentJson.Read(old)), "getrennt, Inhalt wie vorher");
        File.WriteAllText(file, "{ kaputt");
        bool threw = false;
        try { ClaudeCode.Connect(true); } catch (Exception) { threw = true; }
        Check(threw && File.ReadAllText(file) == "{ kaputt", "unlesbare Datei bleibt, wie sie ist");
        File.Delete(file);
        ClaudeCode.Connect(true);
        ClaudeCode.Command = @"C:\neu\ScreenMoon.exe";
        ClaudeCode.Repair();
        Check(File.ReadAllText(file).Contains("KiTest") == false && !File.ReadAllText(file).Contains("neu"), "alter Pfad bleibt, solange es ihn gibt");
        ClaudeCode.Command = @"C:\weg\ScreenMoon.exe"; ClaudeCode.Connect(true); ClaudeCode.Command = exe; ClaudeCode.Repair();
        Check(File.ReadAllText(file).Contains("weg") == false, "verschobenes Programm wird nachgetragen");
    }

    // so, wie Claude Code den kleinen Prozess startet
    static Process Hook(object data)
    {
        var p = Process.Start(new ProcessStartInfo(exe, AgentHook.Switch) { UseShellExecute = false, RedirectStandardInput = true, RedirectStandardOutput = true, StandardOutputEncoding = Encoding.UTF8 });
        var b = Encoding.UTF8.GetBytes(AgentJson.Write(data));
        p.StandardInput.BaseStream.Write(b, 0, b.Length);
        p.StandardInput.Close();
        return p;
    }
    static Dictionary<string, object> Map(params object[] pairs)
    {
        var d = new Dictionary<string, object>();
        for (int i = 0; i < pairs.Length; i += 2) d[(string)pairs[i]] = pairs[i + 1];
        return d;
    }
    static object Permission(string command, string what = "Projekt bauen") { return Map("session_id", "s1", "cwd", @"C:\Projekte\ScreenMoon", "hook_event_name", "PermissionRequest", "tool_name", "Bash", "tool_input", Map("command", command, "description", what)); }
    static object Done(string session, string text) { return Map("session_id", session, "cwd", @"C:\Projekte\Webseite", "hook_event_name", "Stop", "last_assistant_message", text); }
    static object Question()
    {
        Func<string, string, object> o = (l, d) => Map("label", l, "description", d);
        return Map("session_id", "s1", "cwd", @"C:\Projekte\ScreenMoon", "hook_event_name", "PermissionRequest", "tool_name", "AskUserQuestion", "tool_input", Map("questions", new[]
        {
            Map("question", "Welche Farbe soll der Knopf haben?", "header", "Farbe", "multiSelect", false, "options", new[] { o("Grün", "Passt zur Digitaluhr."), o("Weiß", "Passt zu den anderen Texten.") }),
            Map("question", "Was noch?", "header", "Mehr", "multiSelect", true, "options", new[] { o("A", ""), o("B", "") })
        }));
    }
    static string Decision(Process p, out Dictionary<string, object> decision)
    {
        decision = null;
        if (!Until(() => p.HasExited))
        {
            // sonst hängt der ganze Lauf
            Console.WriteLine("Keine Entscheidung, Karten: " + Count + ", Zeiger: " + Cursor.Position + ", Fenster: " + Application.OpenForms.Count);
            Shot("haengt-" + p.Id);
            p.Kill();
            return "";
        }
        string all = p.StandardOutput.ReadToEnd();
        decision = all.Length == 0 ? null : AgentJson.Map(AgentJson.Map(AgentJson.Read(all), "hookSpecificOutput"), "decision");
        return AgentJson.Str(decision, "behavior");
    }
    static int Count { get { return Agents.All(true).Count; } }

    static void Hooks()
    {
        Dictionary<string, object> d;
        var q = Stopwatch.StartNew();
        var p = Hook(Permission("dir"));
        Check(p.WaitForExit(15000) && p.StandardOutput.ReadToEnd() == "" && p.ExitCode == 0, "ohne ScreenMoon still zu Ende nach " + q.ElapsedMilliseconds + " ms");
        Agents.Run(true);
        Wait(0.5);
        p = Hook(Permission("dotnet build \"Ä ö\""));
        Check(Until(() => Count == 1), "Rückfrage kommt an");
        var c = Agents.All(true)[0];
        Check(c.Project == "ScreenMoon" && c.Text == "dotnet build \"Ä ö\"" && Array.IndexOf(c.Parents, Process.GetCurrentProcess().Id) == 0, "Inhalt und Herkunft stimmen");
        Check(!p.HasExited, "wartet auf die Entscheidung");
        Agents.Allow(c);
        Check(Decision(p, out d) == "allow" && Count == 0, "erlaubt");
        p = Hook(Permission("format c:")); Until(() => Count == 1); Agents.Deny(Agents.All(true)[0]);
        Check(Decision(p, out d) == "deny", "abgelehnt");
        p = Hook(Permission("x")); Until(() => Count == 1); p.Kill();
        Check(Until(() => Count == 0), "am PC beantwortet: Rückfrage verschwindet");
        p = Hook(Question()); Until(() => Count == 1); c = Agents.All(true)[0];
        Agents.Choose(c, "Weiß"); Agents.Choose(c, "B"); Agents.Choose(c, "A"); Agents.ChooseMarked(c);
        string way = Decision(p, out d);
        var answers = AgentJson.Map(AgentJson.Map(d, "updatedInput"), "answers");
        Check(way == "allow" && AgentJson.Str(answers, "Welche Farbe soll der Knopf haben?") == "Weiß" && AgentJson.Str(answers, "Was noch?") == "A, B" && AgentJson.List(AgentJson.Map(d, "updatedInput"), "questions").Length == 2, "Auswahl beantwortet");
        p = Hook(Permission("offen")); Until(() => Count == 1); Agents.Run(false);
        Check(Decision(p, out d) == "" && d == null, "ScreenMoon endet: keine Entscheidung, Claude Code fragt normal weiter");
        Agents.Run(true);
        Wait(0.5);
        p = Hook(Done("s2", "Fertig."));
        Check(Until(() => p.HasExited) && Until(() => Count == 1), "fertige Antwort kommt an und hält Claude nicht auf");
        Agents.Clear();
    }

    static void Messages()
    {
        string first = "?";
        try { first = WindowsNotices.Check().ToString(); } catch (Exception e) { first = e.GetType().Name + " " + e.Message; }
        Console.WriteLine("Zugriff vorher: " + first);
        Notices.Access? got = null;
        Notices.Ask(a => got = a);
        Until(() => got.HasValue, 15);
        Console.WriteLine("Zugriff nach der Frage: " + (got.HasValue ? got.ToString() : "keine Antwort"));
        try
        {
            var xml = new Windows.Data.Xml.Dom.XmlDocument();
            xml.LoadXml("<toast><visual><binding template='ToastGeneric'><text>Lena</text><text>Bis gleich! Ich bringe noch Kuchen mit.</text></binding></visual></toast>");
            Windows.UI.Notifications.ToastNotificationManager.CreateToastNotifier(@"{1AC14E77-02E7-4E5D-B744-2EB1AE5198B7}\WindowsPowerShell\v1.0\powershell.exe").Show(new Windows.UI.Notifications.ToastNotification(xml));
            Wait(2);
            var list = WindowsNotices.Read();
            foreach (var n in list) Console.WriteLine("Meldung: " + n.App + " | " + n.Title + " | " + n.Text + " | " + n.Time);
            Check(list.Exists(n => n.Title == "Lena" && n.Text.StartsWith("Bis gleich!") && n.App.Length > 0), "echte Windows-Benachrichtigung gelesen");
        }
        catch (Exception e) { Check(false, "Benachrichtigungen: " + e); }
    }

    static Process ai;
    static void Windows_()
    {
        string copy = Path.Combine(Directory.CreateDirectory(Path.Combine(Path.GetTempPath(), "ki-fenster")).FullName, "claude.exe");
        File.Copy(Application.ExecutablePath, copy, true);
        ai = Process.Start(new ProcessStartInfo(copy, "-window") { UseShellExecute = false });
        Check(Until(() => AgentWindows.Apps().Exists(a => a.Key == "Claude"), 20), "Fenster von Claude gefunden");
    }

    // ---------- Chat
    const string ChatOne = "11111111-2222-3333-4444-555555555555", ChatTwo = "66666666-2222-3333-4444-555555555555", ChatCopy = "99999999-2222-3333-4444-555555555555", ChatThree = "77777777-2222-3333-4444-555555555555";
    static string ChatFolder { get { return Directory.CreateDirectory(Path.Combine(ClaudeCode.Folder, "projects", "C--Projekte-Seite")).FullName; } }
    static string ChatFile(string id) { return Path.Combine(ChatFolder, id + ".jsonl"); }
    static int entries;
    static string Entry(string parent, string type, object content, params object[] more)
    {
        var d = Map("type", type, "uuid", "u" + ++entries, "parentUuid", parent, "cwd", Path.GetTempPath(), "message", Map("role", type, "content", content));
        for (int i = 0; i < more.Length; i += 2) d[(string)more[i]] = more[i + 1];
        return AgentJson.Write(d) + "\n";
    }
    static object[] Says(string text) { return new object[] { Map("type", "text", "text", text) }; }

    // steht für das echte Claude Code: nimmt die Nachricht über die Eingabe und schreibt sie in den Chat
    static int FakeClaude(string[] args)
    {
        string text = new StreamReader(Console.OpenStandardInput(), new UTF8Encoding(false)).ReadToEnd();
        string all = string.Join(" ", args), id = all.Contains("--fork-session") ? ChatCopy : args[2];
        ClaudeCode.Folder = Environment.GetEnvironmentVariable("KI_TEST_ORDNER");
        if (id == ChatCopy) File.Copy(ChatFile(args[2]), ChatFile(id), true);
        if (text == "kaputt") { Console.WriteLine("[" + AgentJson.Write(Map("type", "result", "is_error", true, "result", "Not logged in", "session_id", id)) + "]"); return 1; }
        entries = Process.GetCurrentProcess().Id * 100;
        string last = null;
        foreach (var l in File.ReadAllLines(ChatFile(id))) last = AgentJson.Str(AgentJson.Read(l), "uuid");
        File.AppendAllText(ChatFile(id), Entry(last, "user", text));
        System.Threading.Thread.Sleep(2500);
        File.AppendAllText(ChatFile(id), Entry("u" + entries, "assistant", Says("Angekommen: " + all)));
        Console.WriteLine(AgentJson.Write(Map("type", "result", "is_error", false, "result", "ok", "session_id", id)));
        return 0;
    }

    static void Chatting()
    {
        string root0 = Path.Combine(ClaudeCode.Folder, "projects");
        if (Directory.Exists(root0)) Directory.Delete(root0, true);
        string sessions = Directory.CreateDirectory(Path.Combine(ClaudeCode.Folder, "sessions")).FullName;
        Environment.SetEnvironmentVariable("KI_TEST_ORDNER", ClaudeCode.Folder);
        Chats.Program = () => Application.ExecutablePath;
        Notices.Read = () => new List<Notice>();

        // lesen
        var t = new StringBuilder();
        t.Append(Entry(null, "user", "alter Zweig"));
        t.Append(Entry(null, "user", "Bau mir eine Startseite. Umlaute: äöüß 😀"));
        string root = "u" + entries;
        t.Append(Entry("u" + entries, "assistant", new object[] { Map("type", "tool_use", "id", "t1", "name", "Bash", "input", Map("command", "geheim")) }));
        t.Append(Entry("u" + entries, "user", new object[] { Map("type", "tool_result", "tool_use_id", "t1", "content", "Werkzeug") }));
        t.Append(Entry("u" + entries, "user", "Hinweis des Programms", "isMeta", true));
        t.Append(Entry("u" + entries, "assistant", Says("## Fertig\nDie **Startseite** steht.")));
        string parent = "u" + entries;
        t.Append(Entry(parent, "assistant", Says("Unteragent"), "isSidechain", true));
        t.Append(Entry(parent, "user", "<command-name>/clear</command-name>"));
        for (int i = 1; i <= 12; i++) { t.Append(Entry("u" + entries, "user", "Frage " + i)); t.Append(Entry("u" + entries, "assistant", Says("Antwort " + i + ". Das ist ein etwas längerer Satz, damit er im Chat umgebrochen wird."))); }
        t.Append("{\"type\":\"user\",\"uuid\":\"halb");
        File.WriteAllText(ChatFile(ChatOne), t.ToString().Replace("{\"type\":\"user\",\"uuid\":\"halb", ""));
        File.WriteAllText(ChatFile(ChatTwo), t.ToString());
        var c = Chats.Read(ChatFile(ChatTwo));
        Check(c.Lines.Count == 26 && c.Lines[0].Mine && c.Lines[0].Text == "Bau mir eine Startseite. Umlaute: äöüß 😀" && !c.Lines[1].Mine && c.Lines[1].Text == "Fertig\nDie Startseite steht." && c.Lines[25].Text.StartsWith("Antwort 12."), "Chat gelesen: nur echte Nachrichten, gültiger Zweig (" + c.Lines.Count + ")");
        File.WriteAllText(ChatFile(ChatTwo), Entry(null, "user", "Zweiter Chat") + Entry("u" + entries, "assistant", Says("Hier bin ich.")));
        File.SetLastWriteTime(ChatFile(ChatTwo), DateTime.Now.AddMinutes(-5));
        File.WriteAllText(Path.Combine(ChatFolder, "agent-abc.jsonl"), t.ToString());
        var found = Chats.Look();
        Check(found.Count == 2 && found[0].Id == ChatOne && !found[0].Open && !found[1].Open, "Liste der Chats, der neueste zuerst");
        File.WriteAllText(Path.Combine(sessions, "1.json"), AgentJson.Write(Map("pid", ai.Id, "sessionId", ChatTwo)));
        File.WriteAllText(Path.Combine(sessions, "2.json"), AgentJson.Write(Map("pid", 999999, "sessionId", ChatOne)));
        found = Chats.Look();
        Check(!found[0].Open && found[1].Open, "offener Chat erkannt, Rest eines beendeten nicht");

        // Namen: Claude-App vor eigenem Titel, Hülle aus einem Projekt der App, langer Chat
        string app = Path.Combine(Path.GetTempPath(), "ki-claude-app"), index = Path.Combine(app, @"claude-code-sessions\konto\org");
        if (Directory.Exists(app)) Directory.Delete(app, true);
        Directory.CreateDirectory(index);
        Chats.AppFolders = () => new List<string> { app };
        string box0 = Directory.CreateDirectory(Path.Combine(ClaudeCode.Folder, "projects", "C--Viele")).FullName;
        Func<int, string> many = i => i.ToString("00000000") + "-aaaa-3333-4444-555555555555";
        for (int i = 1; i <= 12; i++)
        {
            string text = i == 2 ? "<wake reason=\"mention\"><project><message from=\"human\" id=\"x\">alt</message><message trigger=\"true\" from=\"human\">Mach es &lt;blau&gt;</message></project></wake>" : "Nummer " + i;
            var t2 = new StringBuilder(Entry(null, "user", text, "cwd", @"C:\Viele"));
            if (i == 3) for (int k = 0; k < 400; k++) t2.Append(Entry("u" + entries, "assistant", Says(new string('x', 1000)), "cwd", @"C:\Viele\unten"));
            t2.Append(Entry("u" + entries, "assistant", Says("Gut."), "cwd", @"C:\Viele"));
            File.WriteAllText(Path.Combine(box0, many(i) + ".jsonl"), t2.ToString());
            File.SetLastWriteTime(Path.Combine(box0, many(i) + ".jsonl"), DateTime.Now.AddDays(-i));
        }
        File.WriteAllText(Path.Combine(index, "local_a.json"), AgentJson.Write(Map("sessionId", "local_a", "cliSessionId", many(1), "title", "Name aus der App", "isArchived", false)));
        File.WriteAllText(Path.Combine(index, "local_b.json"), AgentJson.Write(Map("sessionId", "local_b", "cliSessionId", many(4), "title", "Weg", "isArchived", true)));
        found = Chats.Look();
        Func<int, Chat> nr = i => found.Find(x => x.Id == many(i));
        Check(found.Count == 13 && nr(4) == null, "alle Chats in der Liste, archivierte nicht (" + found.Count + ")");
        Check(nr(1).Title == "Name aus der App" && nr(2).Title == "Mach es <blau>" && nr(2).Lines[0].Text == "Mach es <blau>" && nr(3).Title == "Nummer 3" && nr(3).Project == "Viele" && !nr(3).Whole, "Namen aus App, Hülle und langem Chat: " + nr(1).Title + " / " + nr(2).Title + " / " + nr(3).Title);
        Chats.Show(nr(3)); found = Chats.Look();
        Check(nr(3).Whole && nr(3).Lines.Count == 60, "gezeigter Chat ganz gelesen");
        var view = new FeedView { Menu = true };
        var it0 = new SceneItem { Kind = ItemKind.Agents, Size = 0.026, Chat = 2, Y = 0.9 };
        Until(() => Chats.List().Count == 13, 5);
        Func<string, bool> has = id => Feed.Build(it0, new Size(1024, 768), view).Parts.Exists(q => q.Id == id && q.Click != null);
        Check(has("ki-aeltere") && !has("ki-neuere") && !has("ki-chat-" + many(12)), "Liste lässt sich blättern");
        view.From = 99;
        Check(has("ki-neuere") && !has("ki-aeltere") && has("ki-chat-" + many(12)) && view.From == 8, "bis zum ältesten");
        var whole0 = Feed.Build(it0, new Size(1024, 768), view).Box;
        Check(whole0.Bottom <= 768 && whole0.Top >= 0, "Auswahl bleibt auf dem Bildschirm");
        for (int i = 1; i <= 12; i++) File.SetLastWriteTime(Path.Combine(box0, many(i) + ".jsonl"), DateTime.Now.AddDays(-i));

        // im Vollbild
        look = SceneItem.Rounded;
        bool over = false;
        Func<string, BlackScreen> start = pass => { var s = Fields(false); s.Items[1].Chat = 2; s.Items[1].Y = 0.62; s.Items.RemoveAt(2); over = false; return new BlackScreen(new Hotkey(), false, false, s, null, true, pass, () => over = true); };
        var b = start("");
        Func<TextBox> box = () => Field<TextBox>(Black(b), "entry");
        Func<ItemPainter.Part> field = () => { foreach (var k in Field<ItemPainter.Block[]>(Field<Stage>(Black(b), "stage"), "blocks")) { var q = k.Parts.Find(x => x.Kind == 'V'); if (q != null) return q; } return null; };
        Func<string, bool> last = s => { var l = Chats.List(); return l.Count > 0 && l[0].Lines[l[0].Lines.Count - 1].Text.Contains(s); };
        Until(() => Button(b, Feed.EntryId) != null); Wait(0.5); Shot("chat-1");
        var v = field();
        double bottom = v.Value;
        Check(v.Content > v.H * 1.5 && Math.Abs(bottom - (v.Content - v.H)) < 1, "Verlauf steht unten bei der letzten Nachricht");
        Move((int)(v.X + v.W / 2), (int)(v.Y + v.H / 2));
        for (int i = 0; i < 4; i++) { mouse_event(0x800, 0, 0, 120, UIntPtr.Zero); Wait(0.1); }
        Check(field().Value < bottom - 20 && !over, "Mausrad scrollt nach oben"); Shot("chat-2-gescrollt");
        for (int i = 0; i < 60; i++) { mouse_event(0x800, 0, 0, 120, UIntPtr.Zero); Wait(0.02); }
        Check(Until(() => field().Value == 0, 2), "bis zum Anfang, nicht weiter");
        for (int i = 0; i < 70; i++) { mouse_event(0x800, 0, 0, unchecked((uint)-120), UIntPtr.Zero); Wait(0.02); }
        Check(Until(() => Math.Abs(field().Value - bottom) < 1, 2), "und wieder ganz nach unten");

        Press(b, Feed.EntryId);
        Check(Black(b).Typing && box().Focused, "Klick auf das Feld: tippen");
        SendKeys.SendWait("abc"); Wait(0.2);
        SendKeys.SendWait("{ESC}"); Wait(0.3);
        Check(!Black(b).Typing && !over, "Esc schließt nur das Feld");
        Press(b, Feed.EntryId); Click(20, 20); Wait(0.3);
        Check(!Black(b).Typing && !over, "Klick daneben auch");
        Press(b, Feed.EntryId);
        Check(box().Text == "abc", "Entwurf bleibt");
        box().Text = "";
        SendKeys.SendWait("Größer, \"bitte\" & jetzt %{%}PATH{%}".Replace("%{%}", "{%}")); Wait(0.3); Shot("chat-3-tippen");
        string typed = box().Text;
        SendKeys.SendWait("{ENTER}"); Wait(0.5);
        Check(typed.StartsWith("Größer, \"bitte\" & jetzt") && !Black(b).Typing && Until(() => last(typed), 6), "gesendet und im Verlauf: " + typed); Wait(0.3); Shot("chat-4-arbeitet");
        Check(Button(b, Feed.EntryId).Click == null, "solange Claude arbeitet, keine zweite Nachricht");
        Check(Until(() => last("Angekommen: -p --resume " + ChatOne + " --output-format json") && Button(b, Feed.EntryId).Click != null, 10) && !over, "Antwort steht im Verlauf"); Wait(0.3); Shot("chat-5-antwort");
        Press(b, Feed.EntryId); SendKeys.SendWait("kaputt{ENTER}");
        Check(Until(() => Chats.Problem(Chats.List()[0]).Contains("Not logged in"), 10), "Fehler wird gezeigt"); Wait(0.5); Shot("chat-6-fehler");
        Press(b, Feed.EntryId); Check(box().Text == "kaputt", "und der Text ist noch da"); SendKeys.SendWait("{ESC}"); Wait(0.3);

        // offener Chat: Fenster oder Kopie
        Press(b, "ki-chats");
        Check(Until(() => Button(b, "ki-teil-code") != null, 3) && Button(b, "ki-quelle-ChatGPT") != null && Button(b, "ki-chat-" + ChatTwo) != null, "UNTERHALTUNGEN: KI, Teil und Chats zur Auswahl"); Wait(0.3); Shot("chat-6b-unterhaltungen");
        var one = Button(b, "ki-chat-" + ChatOne);
        Move((int)(one.X + one.W / 2), (int)(one.Y + one.H / 2));
        for (int i = 0; i < 3; i++) { mouse_event(0x800, 0, 0, unchecked((uint)-120), UIntPtr.Zero); Wait(0.1); }
        Check(Until(() => Button(b, "ki-chat-" + ChatOne) == null && Button(b, "ki-chat-" + many(3)) != null, 3) && !over, "Mausrad blättert in der Liste"); Wait(0.3); Shot("chat-6b2-geblaettert");
        for (int i = 0; i < 4; i++) { mouse_event(0x800, 0, 0, 120, UIntPtr.Zero); Wait(0.1); }
        // zweites Projekt
        string other = Directory.CreateDirectory(Path.Combine(ClaudeCode.Folder, "projects", "C--Projekte-Spiel")).FullName;
        File.WriteAllText(Path.Combine(other, ChatThree + ".jsonl"), "{\"type\":\"ai-title\",\"aiTitle\":\"Sprung  verbessern\"}\n" + Entry(null, "user", "Bitte den Sprung verbessern", "cwd", @"C:\Projekte\Spiel") + Entry("u" + entries, "assistant", Says("Der Sprung ist jetzt weicher."), "cwd", @"C:\Projekte\Spiel\src"));
        int saved = 0;
        Chats.Chosen = () => saved++;
        Check(Until(() => Button(b, "ki-projekt-C--Projekte-Spiel") != null, 6) && Button(b, "ki-projekt-C--Projekte-Spiel").Text == "Spiel" && Button(b, "ki-chat-" + ChatThree).Text == "Sprung verbessern", "Projekt nach seinem Ordner benannt, Titel des Chats");
        Press(b, "ki-projekt-C--Projekte-Spiel");
        Check(Until(() => Button(b, "ki-chat-" + ChatTwo) == null, 3) && Button(b, "ki-chat-" + ChatThree) != null && saved == 1, "nur noch Chats dieses Projekts, Auswahl gemerkt"); Wait(0.3); Shot("chat-6c-projekt");
        Press(b, "ki-chats-fertig");
        Check(Until(() => field() != null && field().Inside.Exists(q => q.Text == "Der Sprung ist jetzt weicher."), 3) && !over, "Chat des Projekts wird gezeigt"); Wait(0.3); Shot("chat-6d-projektchat");
        string ini = new Settings().Text();
        Chats.Project = "";
        Settings.Parse(ini.Replace("\r", "").Split('\n'));
        Check(Chats.Project == "C--Projekte-Spiel", "Projekt steht in den Einstellungen");
        // Claude-Projekte: nur echte Adressen, und nichts davon in einem geteilten Code
        Check(Chats.Link.Parse("A", "https://claude.ai/code/project/chan_01ABC?thread=x").Path == "code/project/chan_01ABC" && Chats.Link.Parse("A", "claude.ai/chat/0f0f0f0f-1111").Path == "chat/0f0f0f0f-1111"
            && Chats.Link.Parse("A", "https://claude.ai.boese.de/code/project/chan_01ABC") == null && Chats.Link.Parse("A", "https://claude.ai/code/project/chan_01ABC&calc") == null && Chats.Link.Parse("", "https://claude.ai/project/abcdefg") == null, "Adressen geprüft");
        Chats.Links.Add(Chats.Link.Parse("Mein Projekt", "https://claude.ai/code/project/chan_01ABC"));
        string withLink = new Settings().Text();
        Chats.Links = new List<Chats.Link>();
        Settings.Parse(withLink.Replace("\r", "").Split('\n'));
        Check(Chats.Links.Count == 1 && Chats.Links[0].Name == "Mein Projekt", "Claude-Projekt gespeichert und gelesen");
        Check(Package.PartOf("KiLink=x|y") == null && Package.PartOf("KiProjekt=x") == null, "nicht im geteilten Code");
        string went = "";
        var realBrowser = Popup.Browser;
        Popup.Browser = () => null;         // ohne Edge und Chrome bleibt der Weg über App und Standardbrowser
        AgentWindows.App = () => true;
        AgentWindows.Start = u => went = u;
        Press(b, "ki-chats"); Wait(0.3); Shot("chat-6d2-claude-projekte");
        Check(Press(b, "ki-link-code/project/chan_01ABC") && went == "claude://claude.ai/code/project/chan_01ABC" && Until(() => OnTop(ai), 8) && !over, "Claude-Projekt öffnet in der App über dem Bildschirmschoner"); Wait(0.5);
        Click(20, 20); Check(Until(() => !OnTop(ai), 3) && !over, "und zurück");
        Press(b, "ki-chats-fertig");
        // ChatGPT: starten, das Fenster liegt dann über dem Bildschirmschoner
        string gpt = Path.Combine(Path.GetTempPath(), "chatgpt.exe"), started = "";
        File.Copy(Application.ExecutablePath, gpt, true);
        Process chatgpt = null;
        AgentWindows.Start = u => { started = u; chatgpt = Process.Start(new ProcessStartInfo(gpt, "-window") { UseShellExecute = false }); };
        Press(b, "ki-chats"); Press(b, "ki-quelle-ChatGPT"); Press(b, "ki-chats-fertig");
        Check(Until(() => Button(b, "ki-chat-fenster") != null, 3) && field() == null, "ChatGPT gewählt: Hinweis und Knopf statt Verlauf"); Wait(0.3); Shot("chat-6e-chatgpt");
        Press(b, "ki-chat-fenster");
        Check(Until(() => chatgpt != null && OnTop(chatgpt), 15) && started == "https://chatgpt.com/" && !over, "gestartet und über dem Bildschirmschoner"); Wait(0.5); Shot("chat-6f-chatgpt-offen");
        Click(20, 20); Check(Until(() => !OnTop(chatgpt), 3) && !over, "Klick daneben: zurück");
        try { chatgpt.Kill(); } catch (Exception) { }
        Press(b, "ki-chats"); Press(b, "ki-quelle-Claude"); Press(b, "ki-teil-app");
        Check(Until(() => Button(b, "ki-projekt-") == null, 3) && Chats.Source == "Claude", "Claude-App statt Claude Code"); Wait(0.3); Shot("chat-6g-claude-app");
        Press(b, "ki-teil-code"); Press(b, "ki-projekt-"); Press(b, "ki-chat-" + ChatTwo);
        Check(Until(() => Button(b, "ki-chat-kopie") != null, 3) && Button(b, Feed.EntryId) == null, "offener Chat: kein direktes Schreiben"); Wait(0.3); Shot("chat-7-offen");
        string before = File.ReadAllText(ChatFile(ChatTwo));
        Press(b, "ki-chat-kopie");
        Check(Black(b).Typing, "Kopie: tippen"); SendKeys.SendWait("in der Kopie{ENTER}");
        Check(Until(() => last("--fork-session") && Button(b, Feed.EntryId) != null && Button(b, Feed.EntryId).Click != null, 12) && File.ReadAllText(ChatFile(ChatTwo)) == before, "Kopie beantwortet, Original unberührt"); Wait(0.3); Shot("chat-8-kopie");
        Check(Field<Stage>(Black(b), "stage").Feed.ChatId == ChatCopy, "weiter in der Kopie");
        Click(20, 20); Check(Until(() => over, 3), "Klick beendet wie immer");

        // Pop-up mit dem echten Edge und der echten Seite, dort steht ohne Anmeldung nur die Anmeldeseite
        Popup.Browser = realBrowser;
        Console.WriteLine("Browser: " + Popup.Browser());
        Popup.Forget();
        b = start(Password.Make("abcd"));
        Until(() => Button(b, "ki-zeigen") != null); Press(b, "ki-zeigen"); SendKeys.SendWait("abcd{ENTER}");
        Until(() => Button(b, "ki-chats") != null, 4); Press(b, "ki-chats");
        Press(b, "ki-link-code/project/chan_01ABC");
        Func<string> top = () => { var a = Black(b).PopupArea(); uint id; GetWindowThreadProcessId(WindowFromPoint(new Point(a.X + a.Width / 2, a.Y + a.Height / 2)), out id); try { return Process.GetProcessById((int)id).ProcessName; } catch (ArgumentException) { return ""; } };
        Check(Until(() => top() == "msedge", 25) && !over, "Pop-up mit dem Projekt über dem Bildschirmschoner"); Wait(1); Shot("popup-1"); Wait(8); Shot("popup-2");
        Check(top() == "msedge", "und bleibt dort");
        Click(20, 20); Check(Until(() => top() != "msedge", 3) && !over, "Klick daneben: weg");
        Check(b.Locked, "danach wieder gesperrt");
        Press(b, "ki-zeigen"); SendKeys.SendWait("abcd{ENTER}"); Wait(0.5);
        if (Button(b, "ki-chats-fertig") == null) Press(b, "ki-chats");
        Press(b, "ki-link-code/project/chan_01ABC");
        Check(Until(() => top() == "msedge", 2), "beim zweiten Mal sofort wieder da"); Wait(0.5); Shot("popup-3");
        typeof(BlackScreen).GetMethod("CloseGuest", BindingFlags.Instance | BindingFlags.NonPublic).Invoke(b, null);
        Check(Until(() => top() != "msedge", 3), "nach Ablauf verborgen");
        b.Close();
        Check(Popup.HasProfile && Popup.Forget() && !Popup.HasProfile, "mit dem Bildschirmschoner beendet, Abmelden löscht das Profil");

        // mit Passwort
        b = start(Password.Make("abcd"));
        Until(() => Button(b, "ki-zeigen") != null);
        Check(field() == null && Button(b, Feed.EntryId) == null, "mit Passwort: Chat verborgen"); Shot("chat-9-passwort");
        Press(b, "ki-zeigen"); SendKeys.SendWait("abcd{ENTER}");
        Check(Until(() => field() != null, 4) && !over, "Passwort zeigt den Chat");
        Press(b, Feed.EntryId); Check(Black(b).Typing, "und lässt antworten");
        SendKeys.SendWait("geheim");
        typeof(BlackScreen).GetField("openUntil", BindingFlags.Instance | BindingFlags.NonPublic).SetValue(b, DateTime.MinValue);
        Check(Until(() => !Black(b).Typing && !box().Visible && field() == null, 3), "nach Ablauf wieder verborgen, auch das Getippte"); Shot("chat-10-verborgen");
        b.Close();
    }

    static BlackForm Black(BlackScreen b) { return Field<List<BlackForm>>(b, "forms")[0]; }
    static ItemPainter.Part Button(BlackScreen b, string end)
    {
        foreach (var k in Field<ItemPainter.Block[]>(Field<Stage>(Black(b), "stage"), "blocks") ?? new ItemPainter.Block[0])
        {
            var p = k.Parts.Find(q => q.Id != null && q.Id.EndsWith(end));
            if (p != null) return p;
        }
        return null;
    }
    static void Move(int x, int y) { SetCursorPos(x, y); mouse_event(1, 1, 0, 0, UIntPtr.Zero); Wait(0.15); }
    static void Click(int x, int y) { Move(x - 40, y - 30); Move(x, y); mouse_event(2, 0, 0, 0, UIntPtr.Zero); Wait(0.05); mouse_event(4, 0, 0, 0, UIntPtr.Zero); Wait(0.4); }
    static bool Press(BlackScreen b, string end)
    {
        if (!Until(() => { var q = Button(b, end); return q != null && q.Click != null; }, 6)) { Console.WriteLine("Knopf fehlt: " + end); return false; }
        // Kommt darüber etwas dazu oder fällt etwas weg, verschiebt sich der Knopf. Ein Mensch zielt dann neu.
        for (int i = 0; i < 6; i++)
        {
            var p = Button(b, end);
            if (p == null) { Wait(0.3); continue; }
            int x = (int)(p.X + p.W / 2), y = (int)(p.Y + p.H / 2);
            Move(x - 40, y - 30); Move(x, y);
            var now = Button(b, end);
            if (now == null || Math.Abs(now.X - p.X) + Math.Abs(now.Y - p.Y) > 2 || !Field<bool>(Black(b), "pointer")) { Console.WriteLine("zielt neu: " + end + (now == null ? ", weg" : ", Zeiger " + Field<bool>(Black(b), "pointer"))); continue; }
            mouse_event(2, 0, 0, 0, UIntPtr.Zero); Wait(0.05); mouse_event(4, 0, 0, 0, UIntPtr.Zero); Wait(0.4);
            return true;
        }
        return false;
    }
    static bool OnTop(Process p) { var r = Screen.PrimaryScreen.Bounds; uint id; GetWindowThreadProcessId(WindowFromPoint(new Point(r.Width / 2, r.Height / 2)), out id); return id == p.Id; }

    static int look;
    static Scene Fields(bool openly)
    {
        var s = Scene.Preset(2);
        s.Items[0].Y = 0.2; s.Items[0].Size = 0.16;
        s.Items.Add(new SceneItem { Kind = ItemKind.Agents, X = 0.32, Y = 0.68, Size = 0.026, Font = 1, Back = Color.FromArgb(48, 52, 66), Clear = 30, Bubbles = true, Form = look, Frame = look == SceneItem.Pixels ? SceneItem.Strong : SceneItem.Thin, Wind = openly });
        s.Items.Add(new SceneItem { Kind = ItemKind.Notices, X = 0.76, Y = 0.68, Size = 0.026, Font = 1, Precision = 3, Back = Color.FromArgb(48, 52, 66), Clear = 30, Wind = openly });
        return s;
    }

    static void FullScreen()
    {
        Dictionary<string, object> d;
        bool over = false;
        Notices.Check = () => Notices.Access.Allowed;
        Notices.Read = () => { var l = Notices.Example(); l.Reverse(); return l; };
        Func<string, BlackScreen> start = pass => { over = false; return new BlackScreen(new Hotkey(), false, false, Fields(false), null, true, pass, () => over = true); };

        // ohne Passwort
        var b = start("");
        var p = Hook(Permission("dotnet build src -c Release -o build", "Projekt bauen"));
        Until(() => Button(b, "-ja") != null);
        Shot("1-rueckfrage");
        Check(Press(b, "-ja") && Decision(p, out d) == "allow", "Klick auf ERLAUBEN");
        Check(!over, "Bildschirmschoner läuft weiter");
        p = Hook(Question());
        Until(() => Button(b, "-0-1") != null); Wait(0.8); Shot("2-auswahl");
        Press(b, "-0-1"); Until(() => Button(b, "-1-ok") != null); Press(b, "-1-0"); Shot("3-mehrere");
        Check(Press(b, "-1-ok") && Decision(p, out d) == "allow" && AgentJson.Str(AgentJson.Map(AgentJson.Map(d, "updatedInput"), "answers"), "Welche Farbe soll der Knopf haben?") == "Weiß", "Auswahl angeklickt");

        // knapp daneben, aber noch auf dem Element
        p = Hook(Permission("dotnet test", ""));
        Until(() => Button(b, "-ja") != null); Wait(0.8);
        var near = Button(b, "-ja");
        Click((int)near.X - 4, (int)(near.Y + near.H / 2)); Wait(0.5);
        Check(!over && Button(b, "-ja") != null, "Klick knapp neben den Knopf beendet nichts");
        Press(b, "-nein"); Decision(p, out d);

        // langer Befehl: ERLAUBEN erst, wenn alles zu sehen war
        var many = new StringBuilder("echo Anfang");
        for (int i = 0; i < 30; i++) many.Append("\necho Zeile " + i);
        p = Hook(Permission(many + "\ndel /s wichtig", ""));
        Until(() => Button(b, "-seite") != null); Wait(1);
        Check(Button(b, "-ja").Click == null && Button(b, "-nein").Click != null, "langer Befehl: ERLAUBEN noch gesperrt"); Shot("4-lang");
        Press(b, "-seite"); Press(b, "-seite");
        Check(Button(b, "-ja").Click != null, "nach der letzten Seite frei");
        Press(b, "-nein"); Check(Decision(p, out d) == "deny", "Klick auf ABLEHNEN");

        // fertige Antwort lesen und Claude öffnen
        Hook(Done("s2", "Die Seite ist fertig.\n\nIch habe das Menü umgebaut und alle Bilder verkleinert. Die Tests laufen durch, 42 von 42 sind bestanden. Als Nächstes würde ich die Startseite angehen."));
        Until(() => Button(b, "-weg") != null); Shot("5-antwort");
        Check(Press(b, "app-Claude") && Until(() => OnTop(ai), 5), "Claude liegt über dem Bildschirmschoner"); Wait(1); Shot("6-claude-offen");
        Check(OnTop(ai) && !over, "und bleibt dort");
        SendKeys.SendWait("Hallo"); Wait(0.3); Shot("7-claude-getippt");
        ai.Refresh();
        Check(!IsZoomed(ai.MainWindowHandle), "verkleinert, daneben bleibt Platz");
        Click(20, 20);
        Check(Until(() => !OnTop(ai), 3) && !over && IsZoomed(ai.MainWindowHandle) && (GetWindowLong(ai.MainWindowHandle, -20) & 8) == 0, "Klick daneben: zurück, Fenster wieder wie vorher");
        Wait(0.5);
        Click(20, 20);
        Check(Until(() => over, 3), "nächster Klick beendet");

        // mit Passwort
        look = SceneItem.Pixels;
        b = start(Password.Make("abcd"));
        p = Hook(Permission("dotnet build", ""));
        Until(() => Button(b, "zeigen") != null); Shot("8-passwort-verborgen");
        Check(Button(b, "-ja") == null, "mit Passwort: Inhalt verborgen");
        Press(b, "zeigen");
        Check(Black(b).Asking && Button(b, "-ja") == null, "ANZEIGEN fragt nach dem Passwort"); Shot("9-passwort-frage");
        SendKeys.SendWait("falsch{ENTER}"); Wait(0.5); Check(Black(b).Asking && Button(b, "-ja") == null, "falsches Passwort zeigt nichts");
        SendKeys.SendWait("abcd{ENTER}"); Wait(0.5);
        Check(!over && Until(() => Button(b, "-ja") != null, 3), "richtiges Passwort zeigt die Rückfrage, der Bildschirmschoner bleibt");
        Wait(1); Shot("10-pixel");
        Check(Press(b, "-ja") && Decision(p, out d) == "allow", "erlaubt mit Passwort");
        typeof(BlackScreen).GetField("openUntil", BindingFlags.Instance | BindingFlags.NonPublic).SetValue(b, DateTime.MinValue);
        Wait(0.3);
        Check(b.Locked, "danach wieder gesperrt");
        Press(b, "app-Claude"); Check(Black(b).Asking && !OnTop(ai), "auch Claude öffnen fragt nach dem Passwort");
        b.Close();
    }

    // jede Elementart mit der Maus verschieben und an der Ecke größer ziehen, dabei liegt immer ein anderes Element zum Einrasten daneben
    static void Drag()
    {
        Exception crash = null;
        System.Threading.ThreadExceptionEventHandler caught = (o, e) => crash = e.Exception;
        Application.ThreadException += caught;
        WeatherData.Fetch = url => { throw new IOException("kein Internet im Test"); };
        foreach (ItemKind kind in Enum.GetValues(typeof(ItemKind)))
        {
            crash = null;
            var s = new Scene();
            s.Items.Clear();
            s.Items.Add(new SceneItem { Kind = ItemKind.Clock, X = 0.85, Y = 0.1, Size = 0.05 });
            bool feed = kind == ItemKind.Agents || kind == ItemKind.Notices;
            s.Items.Add(new SceneItem { Kind = kind, X = 0.4, Y = 0.4, Size = feed ? 0.015 : 0.06, Font = 1, Precision = 3,
                Place = kind == ItemKind.Weather ? new Place { Name = "Berlin", Zone = "Europe/Berlin", Lat = 52.52, Lon = 13.41 } : null });
            using (var f = new SceneForm(s, null, false))
            {
                f.TopMost = true;
                f.Show();
                var st = Field<EditStage>(f, "stage");
                st.Pick(1); Wait(0.5);
                Func<SceneItem> item = () => st.Scene.Items[1];
                Func<RectangleF> box = () => { Until(() => Field<ItemPainter.Block[]>(st, "blocks") != null, 3); return Field<ItemPainter.Block[]>(st, "blocks")[1].Box; };
                Action<PointF, int, int> pull = (from, dx, dy) =>
                {
                    var at = st.PointToScreen(Point.Round(from));
                    Move(at.X, at.Y); mouse_event(2, 0, 0, 0, UIntPtr.Zero); Wait(0.05);
                    for (int i = 1; i <= 8; i++) Move(at.X + dx * i / 8, at.Y + dy * i / 8);
                    mouse_event(4, 0, 0, 0, UIntPtr.Zero); Wait(0.1);
                };
                var b = box();
                double x = item().X, y = item().Y;
                pull(new PointF(b.X + b.Width / 2, b.Y + b.Height / 2), 60, 40);
                Check(crash == null && item().X > x && item().Y > y, kind + " verschieben" + (crash == null ? "" : ": " + crash));
                crash = null;
                b = box();
                double size = item().Size;
                pull(new PointF(b.Right - 1, b.Bottom - 1), 30, 30);
                Check(crash == null && item().Size > size, kind + " größer ziehen" + (crash == null ? "" : ": " + crash));
            }
        }
        Application.ThreadException -= caught;
    }

    // ---------- Einstellungen nur mit der Tastatur
    static void Keyboard()
    {
        Lang.Set("de");
        Theme.Motion = 0;
        var made = new List<Settings>();
        var f = new SettingsForm(new Settings { IdleMinutes = 0 }, null) { Quiet = true, TopMost = true };
        f.Store = s => { made.Add(s); return true; };
        f.Show(); f.Activate(); Wait(1.5);
        var nav = Field<TermNav>(f, "tabs");
        var pages = Field<List<Panel>>(f, "pages");
        var foot = Field<Label>(f, "footer");
        Action<string> type = all => { foreach (var k in all.Split(new[] { '}' }, StringSplitOptions.RemoveEmptyEntries)) { SendKeys.SendWait(k + "}"); Wait(0.12); } };
        Func<TermControl> at = () => f.ActiveControl as TermControl;
        Check(nav.Focused, "Tasten: beginnt links in der Leiste");
        Shot("tasten-1-leiste");
        type("{DOWN}"); Check(nav.Selected == 1, "Tasten: runter wechselt den Reiter");
        type("{UP}"); Check(nav.Selected == 0 && nav.Focused, "Tasten: hoch wechselt zurück");
        Wait(0.6);
        type("{RIGHT}"); Check(at() == Field<TermValue>(f, "method") && foot.Text.Contains("BEWEGEN"), "Tasten: rechts geht zum obersten Feld");
        Shot("tasten-2-feld");
        type("{DOWN}{DOWN}"); var level = Field<TermValue>(f, "normalLevel");
        Check(at() == level, "Tasten: runter geht Feld für Feld (" + (f.ActiveControl == null ? "" : f.ActiveControl.Text) + ")");
        int was = level.Value;
        type("{ENTER}"); Check(level.Opened, "Tasten: Enter öffnet"); Shot("tasten-3-offen");
        type("{LEFT}{LEFT}{DOWN}"); Check(level.Value == was - 3 && at() == level, "Tasten: offen ändern die Pfeile den Wert");
        type("{ESC}"); Check(!level.Opened && level.Value == was - 3 && at() == level, "Tasten: Esc schließt das Feld, der Wert bleibt");
        type("{ESC}"); Check(nav.Focused && f.Visible, "Tasten: Esc geht zurück in die Leiste");
        type("{ENTER}"); Check(!nav.Focused, "Tasten: Enter geht auch hinein");
        type("{LEFT}"); Check(nav.Focused, "Tasten: links geht zurück in die Leiste");

        // Speichern
        type("{RIGHT}{DOWN}{DOWN}{DOWN}{DOWN}{DOWN}{DOWN}{DOWN}");
        for (int i = 0; i < 3 && (at() == null || at().Text != "SPEICHERN"); i++) type("{RIGHT}");
        Check(at() != null && at().Text == "SPEICHERN", "Tasten: SPEICHERN ist erreichbar");
        type("{ENTER}");
        Check(made.Count == 1 && made[0].NormalLevel == was - 3, "Speichern übergibt die Werte");
        Check(f.Visible && f.DialogResult == DialogResult.None, "Speichern lässt das Fenster offen");
        Check(foot.Text == "GESPEICHERT.", "Speichern zeigt die Meldung"); Shot("tasten-4-gespeichert");
        Check(f.AskUnsaved() == DialogResult.No, "nach dem Speichern fragt es beim Schließen nicht");
        Until(() => foot.Text != "GESPEICHERT.", 6); Check(foot.Text.Contains("ENTER"), "die Meldung verschwindet wieder");
        type("{ESC}"); Check(nav.Focused, "Tasten: Esc von SPEICHERN in die Leiste");
        type("{ESC}"); Check(f.DialogResult == DialogResult.Cancel, "Tasten: Esc in der Leiste schließt");
        f.DialogResult = DialogResult.None;

        // jedes Feld jedes Reiters mit den Pfeiltasten erreichbar
        var flags = BindingFlags.Instance | BindingFlags.NonPublic;
        var go = typeof(TermForm).GetMethod("Go", flags); var targets = typeof(TermForm).GetMethod("Targets", flags); var enter = typeof(SettingsForm).GetMethod("EnterPage", flags);
        for (int n = 0; n < pages.Count; n++)
        {
            nav.Selected = n; Wait(0.6); enter.Invoke(f, null);
            var seen = new List<Control> { f.ActiveControl };
            for (int i = 0; i < seen.Count; i++)
                foreach (var k in new[] { Keys.Up, Keys.Down, Keys.Left, Keys.Right })
                {
                    f.ActiveControl = seen[i];
                    go.Invoke(f, new object[] { k });
                    if (!seen.Contains(f.ActiveControl)) seen.Add(f.ActiveControl);
                }
            var lost = ((List<Control>)targets.Invoke(f, new object[] { f })).FindAll(c => !seen.Contains(c)).ConvertAll(c => c.GetType().Name + " " + c.Text + " " + c.Bounds);
            Check(lost.Count == 0, "Reiter " + n + ": alle " + seen.Count + " Felder mit Pfeiltasten erreichbar " + string.Join(" / ", lost.ToArray()));
        }
        f.Close(); f.Dispose();
    }

    // ---------- Elemente auf dem Desktop
    static SettingsForm DeskTab(Settings s)
    {
        var f = new SettingsForm(s, null) { Quiet = true, TopMost = true };
        f.Show();
        Field<TermNav>(f, "tabs").Selected = 6;
        Wait(0.8);
        return f;
    }

    static string MainId { get { return Hardware.IdOf(Screen.PrimaryScreen.DeviceName) ?? Screen.PrimaryScreen.DeviceName; } }

    static Settings DeskSample()
    {
        var s = new Settings { DeskOn = true };
        var d = new Scene(); d.Items.Clear();
        d.Items.Add(new SceneItem { X = 0.15, Y = 0.12, Size = 0.07, Font = ItemPainter.Digital, Precision = 2, Fore = Color.White });
        d.Items.Add(new SceneItem { Kind = ItemKind.Music, X = 0.8, Y = 0.15, Size = 0.03, Wind = true });
        s.DeskScenes[MainId] = d;
        return s;
    }

    static void DeskTexts()
    {
        var missing = new List<string>();
        foreach (var l in new[] { "en", "fr", "es", "tr", "pl", "de" })
        {
            Lang.Set(l);
            Lang.Missing = t => { if (!missing.Contains(t)) missing.Add(t); };
            using (var f = DeskTab(DeskSample())) Shot("desktop-reiter-" + l);
            var s = DeskSample();
            using (var f = SceneForm.ForDesk(s.Desk(MainId), null, Screen.PrimaryScreen, Scene.Preset(1)))
            {
                f.TopMost = true; f.Show();
                var st = Field<EditStage>(f, "stage");
                st.Pick(1); Wait(1.2); Shot("desktop-gestalten-" + l);
                int before = st.Scene.Items.Count;
                foreach (Control c in f.Controls) if (c.Text == Lang.T("AUS BILDSCHIRMSCHONER")) ((TermButton)c).PerformClick();
                Check(st.Scene.Items.Count == before + Scene.Preset(1).Items.Count, "Elemente aus dem Bildschirmschoner geholt");
                Check(DeskLayer.Only(f.Result).File == "" && DeskLayer.Only(f.Result).Items.Count == st.Scene.Items.Count, "Bild vom Desktop wird nicht mitgespeichert");
                f.DialogResult = DialogResult.OK;
            }
            Lang.Missing = null;
        }
        Lang.Set("de");
        var real = missing.FindAll(t => System.Text.RegularExpressions.Regex.IsMatch(t, "ELEMENT|DESKTOP|FENSTER|MAUS|VOLLBILD|SCREENSHOT|BEDIENEN|KLICK|LAGE|STRG|ANORDNUNG", System.Text.RegularExpressions.RegexOptions.IgnoreCase));
        Check(real.Count == 0, "Desktop: Übersetzungen vollständig " + string.Join(" / ", real.ToArray()));
    }

    static void DeskLogic()
    {
        var s = DeskSample();
        s.DeskBehind = s.DeskSecret = true; s.DeskAvoid = s.DeskSkipFullscreen = false; s.DeskHold = 2;
        var r = Settings.Parse(s.Text().Split('\n'));
        Check(r.DeskOn && r.DeskBehind && r.DeskSecret && !r.DeskAvoid && !r.DeskSkipFullscreen && r.DeskHold == 2 && r.HasDesk && r.Desk(MainId).Text == s.Desk(MainId).Text, "Desktop: Einstellungen gespeichert und gelesen");
        var plain = Settings.Parse(new[] { "Sprache=de", "TasteFarben=3,123" });
        Check(!plain.DeskOn && !plain.HasDesk && plain.Keys[7].Key == 123 && plain.Keys[7].Mods == 7 && plain.Keys[4].Mods == 3, "alte Einstellungen: AltGr+F12 vergeben, also mit Umschalt");
        Check(Settings.Parse(new[] { "Sprache=de" }).Keys[7].Mods == 3, "alte Einstellungen: sonst AltGr+F12");
        Check(Settings.Parse(new[] { "TasteDesktop=0,0" }).Keys[7].Key == 0, "keine Taste gewählt: bleibt so");
        var c = s.Clone(); c.DeskScenes[MainId].Items.Clear();
        Check(s.HasDesk && !c.HasDesk, "Desktop: Kopie ist unabhängig");
    }

    [DllImport("user32.dll")] static extern IntPtr GetWindow(IntPtr h, uint what);
    [DllImport("user32.dll")] static extern bool GetWindowDisplayAffinity(IntPtr h, out uint how);

    // liegt a vor b?
    static bool Above(IntPtr a, IntPtr b)
    {
        for (var h = GetWindow(a, 2); h != IntPtr.Zero; h = GetWindow(h, 2)) if (h == b) return true;
        return false;
    }

    static int White(Rectangle r)
    {
        int n = 0;
        using (var b = new Bitmap(r.Width, r.Height))
        {
            using (var g = Graphics.FromImage(b)) g.CopyFromScreen(r.Location, Point.Empty, r.Size);
            for (int x = 0; x < r.Width; x += 2) for (int y = 0; y < r.Height; y += 2) if (b.GetPixel(x, y).GetBrightness() > 0.9f) n++;
        }
        return n;
    }

    static void DeskReal()
    {
        var realRead = Media.Read; var realSend = Media.Send;
        bool full = false, held = false;
        var sent = new List<string>();
        Media.Read = () => { var m = Song("Mond", "Test", 200, 30); m.CanToggle = m.CanNext = m.CanPrevious = true; return m; };
        Media.Send = w => { lock (sent) sent.Add(w); };
        DeskLayer.Pressed = k => held;
        var realFull = DimmerContext.IsFullscreen;
        DimmerContext.IsFullscreen = () => full;
        var s = DeskSample();
        var screen = Screen.PrimaryScreen.Bounds;
        int clicks = 0;
        using (var layer = new DeskLayer())
        using (var f = new Form { Text = "Dahinter", StartPosition = FormStartPosition.Manual, Bounds = screen, FormBorderStyle = FormBorderStyle.None, BackColor = Color.DarkBlue })
        {
            f.MouseDown += (o, e) => clicks++;
            f.Show(); f.Activate(); Wait(0.3);
            Move(screen.Width / 2, screen.Height / 2);
            layer.Show(s);
            Check(Until(() => layer.Boards.Count == 1 && layer.Boards[0].Windows[1].Shown, 5), "Uhr und Musik sind da");
            var clock = layer.Boards[0].Windows[0]; var music = layer.Boards[0].Windows[1];
            Wait(0.5); Shot("desktop-vorne");
            var middle = new Point(clock.Area.X + clock.Area.Width / 2, clock.Area.Y + clock.Area.Height / 2);
            Check(White(clock.Area) > 100, "Uhr ist über dem Fenster zu sehen: " + White(clock.Area));
            Check(Form.ActiveForm == f, "Fenster dahinter behält den Fokus");
            bool through = true;
            for (int x = clock.Area.X; x < clock.Area.Right; x += 6) for (int y = clock.Area.Y; y < clock.Area.Bottom; y += 6) through &= WindowFromPoint(new Point(x, y)) == f.Handle;
            Check(through, "jeder Punkt der Uhr führt zum Fenster dahinter");
            Click(middle.X, middle.Y);
            Check(clicks == 1, "Klick auf die Uhr landet dahinter: " + clicks);
            Check(Until(() => clock.Alpha < 60, 2), "Uhr weicht der Maus aus"); Shot("desktop-ausweichen");
            Move(screen.Width / 2, screen.Height / 2);
            Check(Until(() => clock.Alpha == 255, 2), "und kommt wieder");

            // Knöpfe nur mit gehaltenen Tasten
            var blocks = Field<ItemPainter.Block[]>(layer.Boards[0], "blocks");
            var key = blocks[1].Parts.Find(p => p.Id == ItemPainter.Toggle);
            Check(key != null, "Musik hat Knöpfe");
            int kx = (int)(key.X + key.W / 2) + screen.X, ky = (int)(key.Y + key.H / 2) + screen.Y;
            Click(kx, ky);
            Check(sent.Count == 0 && clicks == 2, "ohne Tasten geht auch der Knopf durch");
            held = true; Wait(0.4);
            Move(kx, ky); Wait(0.3); Shot("desktop-bedienen");
            Check(WindowFromPoint(middle) == f.Handle, "Uhr bleibt auch mit Tasten durchklickbar");
            Click(kx, ky);
            Check(Until(() => sent.Count == 1, 3) && clicks == 2, "mit Tasten wirkt der Knopf: " + sent.Count);
            Check(Form.ActiveForm == f, "auch danach behält das Fenster den Fokus");
            held = false; Wait(0.4);
            Click(kx, ky);
            Check(sent.Count == 1 && clicks == 3, "losgelassen: wieder durchklickbar");
            Move(screen.Width / 2, screen.Height / 2);

            full = true; Check(Until(() => !clock.Shown, 2), "bei Vollbild weg"); full = false;
            Check(Until(() => clock.Shown, 2), "danach wieder da");
            layer.Hidden = true; Check(!clock.Shown && !music.Shown, "im Bildschirmschoner weg"); layer.Hidden = false;
            Check(Until(() => clock.Shown, 2), "und wieder da");

            var me = Process.GetCurrentProcess(); double cpu = me.TotalProcessorTime.TotalMilliseconds; var q = Stopwatch.StartNew(); Wait(5); me.Refresh();
            Console.WriteLine("Rechenzeit Uhr mit Sekunden und Musik: " + ((me.TotalProcessorTime.TotalMilliseconds - cpu) / q.ElapsedMilliseconds * 100).ToString("0.0") + " % eines Kerns, GDI-Objekte " + GetGuiResources(me.Handle, 0));

            // Screenshots
            s.DeskSecret = true; layer.Show(s); clock = layer.Boards[0].Windows[0]; Wait(0.7);
            uint how; GetWindowDisplayAffinity(clock.Handle, out how);
            Check(clock.Shown && White(clock.Area) == 0, "fehlt im Screenshot (Schutz " + how.ToString("x") + "): " + White(clock.Area)); Shot("desktop-geheim");
            s.DeskSecret = false;

            // hinter den Fenstern
            s.DeskBehind = true; layer.Show(s); clock = layer.Boards[0].Windows[0]; Wait(0.7);
            var desk = DeskLayer.Desktop();
            Console.WriteLine("Desktop-Fenster: " + desk);
            Check(White(clock.Area) == 0 && Above(f.Handle, clock.Handle), "liegt hinter dem Fenster");
            if (desk != IntPtr.Zero)
            {
                Check(Above(clock.Handle, desk), "aber vor dem Desktop");
                f.WindowState = FormWindowState.Minimized; Wait(0.8); Shot("desktop-hinten");
                Check(White(clock.Area) > 100, "auf dem leeren Desktop zu sehen: " + White(clock.Area));
                f.WindowState = FormWindowState.Normal; Wait(0.5);
                dynamic shell = Activator.CreateInstance(Type.GetTypeFromProgID("Shell.Application"));
                shell.ToggleDesktop(); Wait(1.5); Shot("desktop-win-d");
                Check(White(clock.Area) > 100 && Above(clock.Handle, DeskLayer.Desktop()), "auch nach Win + D zu sehen: " + White(clock.Area));
                shell.ToggleDesktop(); Wait(1);
            }
        }
        Media.Read = realRead; Media.Send = realSend; DimmerContext.IsFullscreen = realFull;
    }
    [DllImport("user32.dll")] static extern int GetGuiResources(IntPtr process, int kind);

    static bool Shown(Control c, string text)
    {
        foreach (Control k in c.Controls) if (k.Visible && (k.Text == text || Shown(k, text))) return true;
        return false;
    }

    static void Editor()
    {
        look = SceneItem.Rounded;
        foreach (var l in new[] { "de", "en", "fr", "pl" })
        {
            Lang.Set(l);
            using (var f = new SceneForm(Fields(false), null, false))
            {
                f.TopMost = true;
                f.Show();
                var st = Field<EditStage>(f, "stage");
                st.Pick(1); Wait(0.5); Shot("gestalten-ki-" + l);
                st.Scene.Items[1].Chat = 1; st.Changed(); st.Pick(1); Wait(0.3); Shot("gestalten-chat-" + l); st.Scene.Items[1].Chat = 0;
                st.Pick(2); Wait(0.3); Shot("gestalten-meldungen-" + l);
                using (var links = new LinksForm()) { links.TopMost = true; links.Show(); Wait(0.3); Shot("claude-projekte-" + l); }
                if (l != "de") continue;
                foreach (var i in st.Scene.Items) { i.Bubbles = !i.Bubbles; i.Range = false; }
                st.Changed(); st.Pick(1); Wait(0.3); Shot("gestalten-stil");
                foreach (var i in st.Scene.Items) { i.Bubbles = true; i.Form = SceneItem.Pixels; i.Frame = SceneItem.Strong; }
                st.Changed(); st.Pick(1); Wait(0.3); Shot("gestalten-pixel");
                Check(Shown(f, "PIXELGRÖSSE") && !Shown(f, "RUNDUNG"), "KI: Pixelgröße statt Rundung");
                st.Pick(2); Wait(0.3); Shot("gestalten-pixel-meldungen");
                Check(Shown(f, "PIXELGRÖSSE") && !Shown(f, "RUNDUNG"), "Benachrichtigungen: Pixelgröße statt Rundung");
                foreach (Control c in f.Controls) if (c is TermButton && c.Text.StartsWith("+")) { ((TermButton)c).PerformClick(); Wait(0.4); Shot("gestalten-menue"); break; }
            }
        }
    }
}

}
