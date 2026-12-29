// Chats von Claude Code auf diesem PC: lesen, was Claude Code selbst unter .claude/projects ablegt, und mit "claude -p --resume" antworten.
// Copyright (C) 2026 Mexipepzi and contributors
// SPDX-License-Identifier: GPL-3.0-only
//
// Eine Nachricht geht nur so hinaus, wie Claude Code es vorsieht: als echte Nachricht über das Programm selbst. Über einen Hook ginge es auch,
// dort steht für Claude aber ausdrücklich dabei, dass der Text nicht vom Benutzer kommt.
// Ist der Chat noch in einem Terminal offen, schreiben sonst zwei Programme in dieselbe Datei und Nachrichten gehen verloren. Dann gibt es nur
// das Fenster selbst oder eine Kopie des Chats.
// Der Aufbau der Dateien ist nicht zugesichert: Was sich nicht lesen lässt, fehlt einfach.

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;

namespace ScreenMoon
{

class ChatLine { public bool Mine; public string Text = ""; }

class Chat
{
    public string Id = "", Folder = "", Project = "", Title = "";
    public string Place = "";               // Ordner unter .claude/projects, eindeutig für ein Projekt
    public DateTime Changed;
    public List<ChatLine> Lines = new List<ChatLine>();
    public bool Whole;                      // so viel gelesen, wie der Verlauf zeigt, nicht nur das Ende für die Liste
    public string Stamp = "";               // ändert sich mit dem Inhalt
    public bool Open;                       // läuft noch in einem Terminal oder einer App, oder wir wissen es nicht
    public int[] Parents = new int[0];      // Programme, in denen er läuft
    public Chat Called(string title) { var c = (Chat)MemberwiseClone(); c.Title = title; return c; }
}

static class Chats
{
    const int All = 60, Most = 40, Projects = 20, Tail = 1024 * 1024, Short = 128 * 1024, MostLines = 60, Every = 1500;

    static readonly object gate = new object();
    static List<Chat> all = new List<Chat>();
    static readonly Dictionary<string, Chat> known = new Dictionary<string, Chat>();        // nach Datei, damit nur Neues gelesen wird
    static readonly HashSet<string> working = new HashSet<string>();
    static readonly Dictionary<string, string> problems = new Dictionary<string, string>(), copies = new Dictionary<string, string>(), drafts = new Dictionary<string, string>();
    static bool busy;
    static int next = Environment.TickCount;
    internal static Func<string> Program = Find;        // austauschbar für Tests

    // ---------- Was unter UNTERHALTUNGEN gewählt ist. Steht in der Dimmer.ini, nie in einem geteilten Code
    public static string Source = "";       // "" = Claude Code, sonst der Name der KI, siehe AgentWindows
    public static string Project = "";      // Place des Projekts, "" = alle
    public static Action Chosen = () => { };
    public static void Choose(string source, string project)
    {
        if (source == Source && project == Project) return;
        Source = source;
        Project = project;
        lock (gate) next = Environment.TickCount;
        Chosen();
    }

    // Projekte und Chats bei Claude selbst, von Hand eingetragen: ScreenMoon kann sie nicht lesen, aber öffnen
    public class Link
    {
        public string Name = "", Path = "";     // Path = alles hinter claude.ai/
        public string Line { get { return Path + "|" + Name; } }
        public static Link Parse(string name, string address)
        {
            var m = Regex.Match(address.Trim(), @"\A(?:(?:https?|claude)://)?(?:www\.)?claude\.ai/((?:code/project|project|chat|code)/[A-Za-z0-9_-]{6,100})/?(?:[?#].*)?\z", RegexOptions.IgnoreCase);
            name = Flat(name);
            return !m.Success || name.Length == 0 ? null : new Link { Name = name.Length > 40 ? name.Substring(0, 40) : name, Path = m.Groups[1].Value };
        }
    }
    public const int MostLinks = 6;
    public static List<Link> Links = new List<Link>();
    // eine Zeile aus der Dimmer.ini
    public static void AddLink(string line)
    {
        int at = line.IndexOf('|');
        var l = at < 0 ? null : Link.Parse(line.Substring(at + 1), "https://claude.ai/" + line.Substring(0, at));
        if (l != null && Links.Count < MostLinks && !Links.Exists(o => o.Path == l.Path)) Links.Add(l);
    }

    // je Projekt der neueste Chat
    public static List<Chat> Newest(List<Chat> chats)
    {
        var list = new List<Chat>();
        foreach (var c in chats) if (!list.Exists(o => o.Place == c.Place)) list.Add(c);
        return list;
    }

    // Dieser Chat wird gezeigt. Von den anderen reicht das Ende, sonst dauerte die Liste bei vielen langen Chats zu lange.
    static string shown = "";
    public static void Show(Chat c)
    {
        lock (gate)
        {
            shown = c.Id;
            if (!c.Whole) next = Environment.TickCount;
        }
    }

    // die neuesten Chats aller Projekte, der neueste zuerst; lädt still nach
    public static List<Chat> List()
    {
        lock (gate)
        {
            if (!busy && unchecked(Environment.TickCount - next) >= 0)
            {
                busy = true;
                ThreadPool.QueueUserWorkItem(delegate
                {
                    List<Chat> found = null;
                    try { found = Look(); } catch (Exception) { }
                    lock (gate) { if (found != null) all = found; busy = false; next = unchecked(Environment.TickCount + Every); }
                });
            }
            return all;
        }
    }

    public static bool Working(Chat c) { lock (gate) return working.Contains(c.Id); }
    public static string Problem(Chat c) { lock (gate) { string s; return problems.TryGetValue(c.Id, out s) ? s : ""; } }
    // Was nicht hinausging, steht beim nächsten Mal wieder im Feld
    public static string Draft(Chat c) { lock (gate) { string s; if (!drafts.TryGetValue(c.Id, out s)) return ""; drafts.Remove(c.Id); return s; } }
    // Nach "Als Kopie antworten" geht es in der Kopie weiter
    public static string Follow(string id) { lock (gate) { string s; return id != null && copies.TryGetValue(id, out s) ? s : id; } }

    // ---------- Lesen
    internal static List<Chat> Look()
    {
        var list = new List<Chat>();
        var root = new DirectoryInfo(Path.Combine(ClaudeCode.Folder, "projects"));
        if (!root.Exists) return list;
        var files = new List<FileInfo>();
        foreach (var d in root.GetDirectories())
            try { foreach (var f in d.GetFiles("*.jsonl")) { Guid g; if (Guid.TryParseExact(Path.GetFileNameWithoutExtension(f.Name), "D", out g)) files.Add(f); } }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        files.Sort((a, b) => b.LastWriteTimeUtc.CompareTo(a.LastWriteTimeUtc));
        var running = Running();
        var named = Named();
        var count = new Dictionary<string, int>();
        foreach (var f in files)
        {
            string place = f.Directory.Name, name = Path.GetFileNameWithoutExtension(f.Name);
            int n;
            count.TryGetValue(place, out n);
            // Das neueste aus jedem Projekt ist immer dabei und vom gewählten Projekt mehr, auch wenn es länger her ist
            if (list.Count >= All && !(n == 0 && count.Count < Projects) && !(place == Project && n < Most)) continue;
            Name app;
            if (named.TryGetValue(name, out app) && app.Archived) continue;
            string stamp = f.Length + "/" + f.LastWriteTimeUtc.Ticks;
            bool whole;
            lock (gate) whole = name == shown;
            Chat old, c;
            lock (gate) known.TryGetValue(f.FullName, out old);
            if (old != null && old.Stamp == stamp && (old.Whole || !whole)) c = old;
            else
            {
                try { c = Read(f.FullName, whole); }
                catch (Exception) { continue; }
                c.Id = name;
                c.Stamp = stamp;
            }
            // jedes Mal ein neues Objekt, das alte wird vielleicht gerade gezeichnet
            int id = 0;
            bool open = running == null || running.TryGetValue(c.Id, out id);
            c = new Chat { Id = c.Id, Folder = c.Folder, Project = c.Project, Title = c.Title, Place = place, Lines = c.Lines, Whole = c.Whole, Stamp = stamp, Changed = f.LastWriteTime, Open = open, Parents = id == 0 ? new int[0] : AgentHook.Parents(id).ToArray() };
            lock (gate) known[f.FullName] = c;
            // Die Namen der App ändern sich, ohne dass sich der Chat ändert
            if (app != null && app.Title.Length > 0) c = c.Called(app.Title);
            if (c.Lines.Count > 0) { list.Add(c); count[place] = n + 1; }
        }
        return list;
    }

    // Die Claude-App merkt sich zu jedem Chat von Claude Code den Namen in ihrer Seitenleiste und ob er archiviert ist.
    // Auch dieser Aufbau ist nicht zugesichert, ohne ihn gelten die Namen aus dem Chat selbst.
    class Name { public string Title = "", Stamp = "", Id = ""; public bool Archived; }
    static readonly Dictionary<string, Name> names = new Dictionary<string, Name>();
    internal static Func<List<string>> AppFolders = () =>
    {
        var list = new List<string> { Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Claude") };
        string packages = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Packages");
        if (Directory.Exists(packages)) foreach (var d in Directory.GetDirectories(packages, "Claude_*")) list.Add(Path.Combine(d, @"LocalCache\Roaming\Claude"));
        return list;
    };
    static Dictionary<string, Name> Named()
    {
        var found = new Dictionary<string, Name>();
        try
        {
            foreach (var app in AppFolders())
            {
                var folder = new DirectoryInfo(Path.Combine(app, "claude-code-sessions"));
                if (!folder.Exists) continue;
                foreach (var f in folder.GetFiles("local_*.json", SearchOption.AllDirectories))
                {
                    Name n;
                    string stamp = f.Length + "/" + f.LastWriteTimeUtc.Ticks;
                    if (!names.TryGetValue(f.FullName, out n) || n.Stamp != stamp)
                    {
                        try
                        {
                            var d = AgentJson.Read(Text(f.FullName, int.MaxValue));
                            n = new Name { Id = AgentJson.Str(d, "cliSessionId"), Title = Flat(AgentJson.Str(d, "title")), Archived = Yes(d, "isArchived"), Stamp = stamp };
                        }
                        catch (Exception) { if (n == null) continue; }      // wird gerade geschrieben: solange gilt der alte Name
                        names[f.FullName] = n;
                    }
                    if (n.Id.Length > 0) found[n.Id] = n;
                }
            }
        }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
        return found;
    }
    static string Flat(string text) { return Regex.Replace(Agents.Clean(text, false), @"\s+", " ").Trim(); }

    // Chats, die gerade in einem Programm offen sind, mit dessen Nummer. null = lässt sich nicht feststellen
    static Dictionary<string, int> Running()
    {
        string folder = Path.Combine(ClaudeCode.Folder, "sessions");
        if (!Directory.Exists(folder)) return null;
        var found = new Dictionary<string, int>();
        foreach (var f in Directory.GetFiles(folder, "*.json"))
        {
            Dictionary<string, object> d;
            int pid;
            try { d = AgentJson.Read(Text(f, int.MaxValue)); pid = Convert.ToInt32(d["pid"]); }
            catch (Exception) { return null; }          // wird gerade geschrieben oder sieht anders aus als erwartet
            // liegt noch da, wenn das Programm abgestürzt ist
            try { using (var p = Process.GetProcessById(pid)) if (!Regex.IsMatch(p.ProcessName, "claude|node|bun", RegexOptions.IgnoreCase)) continue; }
            catch (ArgumentException) { continue; }
            catch (InvalidOperationException) { continue; }
            found[AgentJson.Str(d, "sessionId")] = pid;
        }
        return found;
    }

    static string Text(string file, int most)
    {
        using (var s = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
        {
            bool cut = s.Length > most;
            if (cut) s.Seek(-most, SeekOrigin.End);
            using (var r = new StreamReader(s, Encoding.UTF8))
            {
                if (cut) r.ReadLine();          // angeschnittene Zeile
                return r.ReadToEnd();
            }
        }
    }

    // Anfang eines langen Chats: der Startordner und die erste Nachricht
    static string[] Head(string file)
    {
        var buffer = new char[256 * 1024];
        int n;
        using (var s = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
        using (var r = new StreamReader(s, Encoding.UTF8)) n = r.ReadBlock(buffer, 0, buffer.Length);
        return new string(buffer, 0, n).Split('\n');
    }

    internal static Chat Read(string file, bool whole = true)
    {
        long size = new FileInfo(file).Length;
        var chat = Read(file, whole ? Tail : Short);
        chat.Whole = whole || size <= Short;
        if (chat.Lines.Count == 0 && !chat.Whole) { chat = Read(file, Tail); chat.Whole = true; }     // am Ende nur Werkzeuge
        return chat;
    }

    static Chat Read(string file, int most)
    {
        var chat = new Chat();
        var entries = new Dictionary<string, Dictionary<string, object>>();
        string last = null, place = Path.GetFileName(Path.GetDirectoryName(file)), home = "", title = "", own = "", start = "";
        foreach (var raw in Text(file, most).Split('\n'))
        {
            if (raw.IndexOf("-title\"", StringComparison.Ordinal) >= 0)
                try
                {
                    var t = AgentJson.Read(raw);
                    if (AgentJson.Str(t, "type") == "ai-title") title = AgentJson.Str(t, "aiTitle");
                    if (AgentJson.Str(t, "type") == "custom-title") own = AgentJson.Str(t, "customTitle");
                }
                catch (Exception) { }
            if (raw.IndexOf("\"uuid\"", StringComparison.Ordinal) < 0) continue;
            Dictionary<string, object> d;
            try { d = AgentJson.Read(raw); } catch (Exception) { continue; }        // letzte Zeile, die gerade geschrieben wird
            string id = AgentJson.Str(d, "uuid"), kind = AgentJson.Str(d, "type");
            if (id.Length == 0 || Yes(d, "isSidechain")) continue;
            entries[id] = d;
            if (AgentJson.Str(d, "cwd").Length > 0) chat.Folder = AgentJson.Str(d, "cwd");
            // Claude Code benennt den Ordner nach dem Startordner des Chats, ein späteres cd ändert daran nichts
            if (home.Length == 0 && Regex.Replace(chat.Folder, "[^A-Za-z0-9]", "-") == place) home = chat.Folder;
            if (kind == "user" || kind == "assistant") last = id;
        }
        if (new FileInfo(file).Length > most)
            foreach (var raw in Head(file))
            {
                Dictionary<string, object> d;
                if (raw.IndexOf("\"cwd\"", StringComparison.Ordinal) < 0) continue;
                try { d = AgentJson.Read(raw); } catch (Exception) { continue; }
                string cwd = AgentJson.Str(d, "cwd");
                if (home.Length == 0 && Regex.Replace(cwd, "[^A-Za-z0-9]", "-") == place) home = cwd;
                var line = Yes(d, "isSidechain") ? null : Line(d);
                if (line != null && line.Mine) { start = line.Text; break; }
            }
        chat.Project = Agents.Folder(home.Length > 0 ? home : chat.Folder);
        // Nach einem Zurückspulen stehen alte Zweige noch in der Datei. Es gilt der Weg vom Ende nach oben.
        var seen = new HashSet<string>();
        while (last != null && last.Length > 0 && chat.Lines.Count < MostLines && seen.Add(last))
        {
            Dictionary<string, object> d;
            if (!entries.TryGetValue(last, out d)) break;
            var line = Line(d);
            if (line != null) chat.Lines.Add(line);
            last = AgentJson.Str(d, "parentUuid");
            if (last.Length == 0) last = AgentJson.Str(d, "logicalParentUuid");
        }
        chat.Lines.Reverse();
        // selbst vergeben, von Claude vergeben, sonst die erste Nachricht
        var first = chat.Lines.Find(l => l.Mine) ?? (chat.Lines.Count > 0 ? chat.Lines[0] : null);
        chat.Title = Flat(own.Length > 0 ? own : title.Length > 0 ? title : start.Length > 0 ? start : first != null ? first.Text : "");
        return chat;
    }

    static bool Yes(Dictionary<string, object> d, string key) { object v; return d.TryGetValue(key, out v) && v is bool && (bool)v; }

    // null = nichts zum Lesen: Werkzeuge, Hinweise des Programms
    static ChatLine Line(Dictionary<string, object> d)
    {
        string kind = AgentJson.Str(d, "type");
        bool mine = kind == "user";
        if ((!mine && kind != "assistant") || Yes(d, "isMeta") || Yes(d, "isCompactSummary") || Yes(d, "isVisibleInTranscriptOnly")) return null;
        string origin = AgentJson.Str(AgentJson.Map(d, "origin"), "kind");
        if (mine && origin.Length > 0 && origin != "human") return null;
        var m = AgentJson.Map(d, "message");
        string text = AgentJson.Str(m, "content");
        foreach (var b in AgentJson.List(m, "content"))
        {
            var block = b as Dictionary<string, object>;
            if (AgentJson.Str(block, "type") == "text") text += (text.Length > 0 ? "\n" : "") + AgentJson.Str(block, "text");
        }
        if (mine)
        {
            text = Regex.Replace(text, @"<(system-reminder|system-note|session-context)\b[^>]*>.*?</\1>", "", RegexOptions.Singleline).Trim();
            // Aus einem Projekt der Claude-App gesteuert: Die Nachricht des Benutzers steckt in einer Hülle
            if (Regex.IsMatch(text, @"\A<(wake|coordinator-relay)\b"))
            {
                var parts = new List<string>();
                foreach (Match hit in Regex.Matches(text, @"<message\b[^>]*\btrigger=""true""[^>]*>(.*?)</message>|<cited\b[^>]*\bauthor=""user""[^>]*>(.*?)</cited>", RegexOptions.Singleline))
                    parts.Add(System.Net.WebUtility.HtmlDecode(hit.Groups[1].Value + hit.Groups[2].Value).Trim());
                text = string.Join("\n\n", parts.ToArray());
            }
            if (text.StartsWith("[Request interrupted") || Regex.IsMatch(text, @"\A<(command-|local-command|bash-|task-notification)")) return null;
        }
        else
        {
            if (text == "No response requested.") return null;
            // die häufigsten Auszeichnungen weg, der Rest bleibt, wie er ist
            text = Regex.Replace(text, @"\*\*(.+?)\*\*", "$1");
            text = Regex.Replace(text, @"^#{1,6} +", "", RegexOptions.Multiline);
        }
        text = Agents.Clean(text, false);
        return text.Length == 0 ? null : new ChatLine { Mine = mine, Text = text };
    }

    // ---------- Antworten
    // Nur feste Orte und der Suchpfad. WindowsApps nicht: Dort heißt die Claude-App genauso.
    static string Find()
    {
        Func<Environment.SpecialFolder, string, string> at = (f, rest) => Path.Combine(Environment.GetFolderPath(f), rest);
        var places = new List<string> { at(Environment.SpecialFolder.UserProfile, @".local\bin"), at(Environment.SpecialFolder.ApplicationData, "npm"), at(Environment.SpecialFolder.LocalApplicationData, @"Microsoft\WinGet\Links") };
        places.AddRange((Environment.GetEnvironmentVariable("PATH") ?? "").Split(';'));
        foreach (var p in places)
            try
            {
                string folder = p.Trim().Trim('"');
                if (folder.Length < 3 || folder[1] != ':' || folder.IndexOf("WindowsApps", StringComparison.OrdinalIgnoreCase) >= 0) continue;
                foreach (var name in new[] { "claude.exe", "claude.cmd" }) if (File.Exists(Path.Combine(folder, name))) return Path.Combine(folder, name);
            }
            catch (ArgumentException) { }
        return null;
    }

    // copy = die Nachricht geht in eine Kopie des Chats, das Original bleibt unberührt
    public static void Send(Chat chat, string text, bool copy)
    {
        Guid id;
        text = text.Trim();
        if (text.Length == 0 || !Guid.TryParseExact(chat.Id, "D", out id)) return;
        lock (gate) { if (!working.Add(chat.Id)) return; problems.Remove(chat.Id); }
        new Thread(() =>
        {
            string problem;
            try { problem = Run(chat, text, copy); }
            catch (Exception e) { problem = e.Message; }
            lock (gate)
            {
                working.Remove(chat.Id);
                if (problem != null) { problems[Follow(chat.Id)] = Agents.Clean(problem, false); drafts[Follow(chat.Id)] = text; }
                next = Environment.TickCount;
            }
        }) { IsBackground = true }.Start();
    }

    // null = angekommen
    static string Run(Chat chat, string text, bool copy)
    {
        // Seit dem letzten Nachsehen wieder geöffnet?
        if (!copy) { var now = Running(); if (now == null || now.ContainsKey(chat.Id)) return Lang.T("Dieser Chat ist auf dem PC noch offen."); }
        string program = Program();
        if (program == null) return Lang.T("Claude Code wurde auf diesem PC nicht gefunden.");
        var start = new ProcessStartInfo(program, "-p --resume " + chat.Id + (copy ? " --fork-session" : "") + " --output-format json")
        {
            UseShellExecute = false, CreateNoWindow = true, RedirectStandardInput = true, RedirectStandardOutput = true, RedirectStandardError = true,
            StandardOutputEncoding = Encoding.UTF8, StandardErrorEncoding = Encoding.UTF8,
            WorkingDirectory = Directory.Exists(chat.Folder) ? chat.Folder : Environment.GetFolderPath(Environment.SpecialFolder.UserProfile)
        };
        using (var p = Process.Start(start))
        {
            string wrong = "";
            var side = new Thread(() => { try { wrong = p.StandardError.ReadToEnd(); } catch (Exception) { } }) { IsBackground = true };
            side.Start();
            // Der Text geht über die Eingabe, nie über die Befehlszeile
            var bytes = new UTF8Encoding(false).GetBytes(text);
            p.StandardInput.BaseStream.Write(bytes, 0, bytes.Length);
            p.StandardInput.Close();
            string said = p.StandardOutput.ReadToEnd();
            p.WaitForExit();
            side.Join(1000);
            Dictionary<string, object> result = null;
            try
            {
                object o = AgentJson.Any(said);
                var many = o as object[];
                result = (many == null ? o : many[many.Length - 1]) as Dictionary<string, object>;
            }
            catch (Exception) { }
            string fresh = AgentJson.Str(result, "session_id");
            if (copy && fresh.Length > 0) lock (gate) copies[chat.Id] = fresh;
            if (p.ExitCode == 0 && result != null && !Yes(result, "is_error")) return null;
            string why = AgentJson.Str(result, "result");
            if (why.Length == 0) why = wrong.Trim().Length > 0 ? wrong.Trim() : said.Trim();
            return Lang.T("Nicht gesendet: {0}", why.Length > 200 ? why.Substring(0, 200) + " …" : why);
        }
    }

    // ---------- Beispiel für die Vorschau
    public static List<Chat> Example()
    {
        return new List<Chat>
        {
            new Chat
            {
                Id = "beispiel", Project = Lang.T("mein-projekt"), Changed = DateTime.Now, Stamp = "beispiel",
                Lines =
                {
                    new ChatLine { Mine = true, Text = Lang.T("Kannst du den Knopf blau machen?") },
                    new ChatLine { Text = Lang.T("Erledigt, der Knopf ist jetzt blau. Soll ich die Schrift auch anpassen?") },
                    new ChatLine { Mine = true, Text = Lang.T("Ja, bitte etwas größer.") }
                }
            }
        };
    }
}

}
