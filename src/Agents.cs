// KI im Bildschirmschoner: Rückfragen und Antworten von Claude Code, dazu die Fenster offener KI-Programme.
// Copyright (C) 2026 Mexipepzi and contributors
// SPDX-License-Identifier: GPL-3.0-only
//
// Claude Code ruft bei jeder Rückfrage und jeder fertigen Antwort "ScreenMoon.exe -ClaudeHook" auf (eingetragen in seiner settings.json,
// nur auf Wunsch). Dieser kleine Prozess reicht die Meldung über eine Pipe an den laufenden ScreenMoon weiter und wartet auf die Entscheidung.
// Die normale Rückfrage in Claude Code bleibt dabei sichtbar; was zuerst beantwortet wird, gilt.
// Nichts davon verlässt den PC und nichts wird gespeichert.

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.IO.Pipes;
using System.Runtime.InteropServices;
using System.Security.AccessControl;
using System.Security.Principal;
using System.Text;
using System.Threading;
using System.Web.Script.Serialization;
using System.Windows.Forms;

namespace ScreenMoon
{

// Eine Rückfrage oder fertige Antwort
class AgentCard
{
    static int count;
    public readonly int Id = Interlocked.Increment(ref count);
    public readonly DateTime Time = DateTime.Now;
    public string Session = "", Project = "", Tool = "", Title = "", Text = "";
    public Dictionary<string, object> Input;                    // Eingaben des Werkzeugs, unverändert
    public List<AgentQuestion> Questions;                       // nur bei Rückfragen mit Auswahl
    public readonly Dictionary<string, object> Answers = new Dictionary<string, object>();
    public readonly List<string> Marked = new List<string>();   // angekreuzt, wenn mehrere Antworten gehen
    public int[] Parents = new int[0];                          // Programme, in denen Claude Code läuft
    public int Page;
    public Action<string> Reply;                                // null = fertige Antwort, nichts zu entscheiden
    public bool Asks { get { return Reply != null; } }
    public AgentQuestion Question { get { return Questions == null || Answers.Count >= Questions.Count ? null : Questions[Answers.Count]; } }
}

class AgentQuestion
{
    public string Text = "";
    public bool Many;
    public readonly List<KeyValuePair<string, string>> Options = new List<KeyValuePair<string, string>>();     // Name, Beschreibung
}

static class AgentJson
{
    static JavaScriptSerializer Serializer { get { return new JavaScriptSerializer { MaxJsonLength = 32 * 1024 * 1024, RecursionLimit = 200 }; } }
    public static Dictionary<string, object> Read(string json) { return Serializer.DeserializeObject(json) as Dictionary<string, object>; }
    public static object Any(string json) { return Serializer.DeserializeObject(json); }
    public static string Write(object value) { return Serializer.Serialize(value); }
    public static string Str(Dictionary<string, object> d, string key) { object v; return d != null && d.TryGetValue(key, out v) && v is string ? (string)v : ""; }
    public static Dictionary<string, object> Map(Dictionary<string, object> d, string key) { object v; return d != null && d.TryGetValue(key, out v) ? v as Dictionary<string, object> : null; }
    public static object[] List(Dictionary<string, object> d, string key) { object v; return d != null && d.TryGetValue(key, out v) ? v as object[] ?? new object[0] : new object[0]; }

    // eingerückt und mit lesbaren Umlauten, für die settings.json
    public static string Pretty(object value)
    {
        var sb = new StringBuilder();
        Pretty(sb, value, "");
        return sb.Append("\n").ToString();
    }

    static void Pretty(StringBuilder sb, object value, string indent)
    {
        var map = value as Dictionary<string, object>;
        var list = value as System.Collections.IEnumerable;
        string deeper = indent + "  ";
        if (map != null)
        {
            if (map.Count == 0) { sb.Append("{}"); return; }
            string gap = "{\n";
            foreach (var p in map) { sb.Append(gap).Append(deeper); Quote(sb, p.Key); sb.Append(": "); Pretty(sb, p.Value, deeper); gap = ",\n"; }
            sb.Append('\n').Append(indent).Append('}');
        }
        else if (value is string) Quote(sb, (string)value);
        else if (list != null)
        {
            string gap = "[\n";
            foreach (var v in list) { sb.Append(gap).Append(deeper); Pretty(sb, v, deeper); gap = ",\n"; }
            sb.Append(gap == "[\n" ? "[]" : "\n" + indent + "]");
        }
        else sb.Append(Write(value));
    }

    static void Quote(StringBuilder sb, string s)
    {
        sb.Append('"');
        foreach (char c in s)
        {
            if (c == '"' || c == '\\') sb.Append('\\').Append(c);
            else if (c == '\n') sb.Append("\\n");
            else if (c == '\r') sb.Append("\\r");
            else if (c == '\t') sb.Append("\\t");
            else if (c < ' ' || char.IsSurrogate(c) || c == '\u2028' || c == '\u2029') sb.Append("\\u").Append(((int)c).ToString("x4"));
            else sb.Append(c);
        }
        sb.Append('"');
    }
}

// Verbindung zwischen dem kleinen Prozess und dem laufenden ScreenMoon, nur für den eigenen Benutzer
static class AgentPipe
{
    const int Longest = 16 * 1024 * 1024;
    internal static string Suffix = "";         // für Tests
    public static string Name { get { return "ScreenMoon_Agents_" + Me.Value + "_" + Process.GetCurrentProcess().SessionId + Suffix; } }
    static SecurityIdentifier Me { get { using (var id = WindowsIdentity.GetCurrent()) return id.User; } }

    public static NamedPipeServerStream Listen()
    {
        var who = new PipeSecurity();
        who.AddAccessRule(new PipeAccessRule(Me, PipeAccessRights.FullControl, AccessControlType.Allow));
        return new NamedPipeServerStream(Name, PipeDirection.InOut, NamedPipeServerStream.MaxAllowedServerInstances, PipeTransmissionMode.Byte, PipeOptions.Asynchronous, 65536, 65536, who);
    }

    // null = ScreenMoon läuft nicht oder zeigt keine KI
    public static NamedPipeClientStream Connect()
    {
        var pipe = new NamedPipeClientStream(".", Name, PipeDirection.InOut, PipeOptions.Asynchronous, TokenImpersonationLevel.Identification);
        try
        {
            pipe.Connect(400);
            // eine Pipe mit diesem Namen könnte auch ein anderer Benutzer angelegt haben
            var owner = (SecurityIdentifier)pipe.GetAccessControl().GetOwner(typeof(SecurityIdentifier));
            if (owner == Me || owner.IsWellKnown(WellKnownSidType.BuiltinAdministratorsSid)) return pipe;
        }
        catch (TimeoutException) { }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
        pipe.Dispose();
        return null;
    }

    public static void Send(Stream s, string text)
    {
        var bytes = Encoding.UTF8.GetBytes(text);
        var all = new byte[bytes.Length + 4];
        BitConverter.GetBytes(bytes.Length).CopyTo(all, 0);
        bytes.CopyTo(all, 4);
        s.Write(all, 0, all.Length);
        s.Flush();
    }

    // null = Gegenseite ist weg
    public static string Receive(Stream s)
    {
        try
        {
            var head = Exactly(s, 4);
            if (head == null) return null;
            int n = BitConverter.ToInt32(head, 0);
            if (n < 0 || n > Longest) return null;
            var body = Exactly(s, n);
            return body == null ? null : Encoding.UTF8.GetString(body);
        }
        catch (IOException) { return null; }
        catch (ObjectDisposedException) { return null; }
        catch (InvalidOperationException) { return null; }
    }

    static byte[] Exactly(Stream s, int n)
    {
        var b = new byte[n];
        for (int at = 0; at < n;)
        {
            int got = s.Read(b, at, n - at);
            if (got <= 0) return null;
            at += got;
        }
        return b;
    }
}

// Der kleine Prozess, den Claude Code startet. Darf nie stören: Bei jedem Problem endet er still, dann läuft alles wie ohne ScreenMoon.
static class AgentHook
{
    public const string Switch = "-ClaudeHook";

    public static int Run()
    {
        try
        {
            string input;
            using (var r = new StreamReader(Console.OpenStandardInput(), new UTF8Encoding(false))) input = r.ReadToEnd();
            using (var pipe = AgentPipe.Connect())
            {
                if (pipe == null) return 0;
                AgentPipe.Send(pipe, AgentJson.Write(new Dictionary<string, object> { { "input", input }, { "parents", Parents().ToArray() } }));
                string answer = AgentPipe.Receive(pipe);        // wartet, bis entschieden ist oder ScreenMoon endet
                if (string.IsNullOrEmpty(answer)) return 0;
                var bytes = new UTF8Encoding(false).GetBytes(answer);
                using (var o = Console.OpenStandardOutput()) o.Write(bytes, 0, bytes.Length);
            }
        }
        catch (Exception) { }
        return 0;
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    struct PROCESSENTRY32
    {
        public uint Size, Usage, Id;
        public IntPtr Heap;
        public uint Module, Threads, Parent;
        public int Priority;
        public uint Flags;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 260)] public string File;
    }
    [DllImport("kernel32.dll", SetLastError = true)] static extern IntPtr CreateToolhelp32Snapshot(uint flags, uint id);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, EntryPoint = "Process32FirstW")] static extern bool Process32First(IntPtr h, ref PROCESSENTRY32 e);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, EntryPoint = "Process32NextW")] static extern bool Process32Next(IntPtr h, ref PROCESSENTRY32 e);
    [DllImport("kernel32.dll")] static extern bool CloseHandle(IntPtr h);

    // Wer diesen Prozess gestartet hat, bis hinauf zum Terminal oder zur App
    static List<int> Parents()
    {
        var all = Parents(Process.GetCurrentProcess().Id);
        all.RemoveAt(0);
        return all;
    }

    // der Prozess selbst und alle darüber
    internal static List<int> Parents(int from)
    {
        var found = new List<int> { from };
        var parent = new Dictionary<uint, PROCESSENTRY32>();
        IntPtr shot = CreateToolhelp32Snapshot(2, 0);
        if (shot == new IntPtr(-1)) return found;
        try
        {
            var e = new PROCESSENTRY32 { Size = (uint)Marshal.SizeOf(typeof(PROCESSENTRY32)) };
            for (bool ok = Process32First(shot, ref e); ok; ok = Process32Next(shot, ref e)) parent[e.Id] = e;
        }
        finally { CloseHandle(shot); }
        PROCESSENTRY32 now;
        uint id = (uint)from;
        while (found.Count < 20 && parent.TryGetValue(id, out now) && parent.TryGetValue(now.Parent, out now) && now.Id != id && !found.Contains((int)now.Id))
        {
            if (string.Equals(now.File, "explorer.exe", StringComparison.OrdinalIgnoreCase)) break;
            found.Add((int)now.Id);
            id = now.Id;
        }
        return found;
    }
}

// Im laufenden ScreenMoon: nimmt die Meldungen an und hält sie bereit
static class Agents
{
    static readonly object gate = new object();
    static readonly List<AgentCard> cards = new List<AgentCard>();
    static readonly List<NamedPipeServerStream> open = new List<NamedPipeServerStream>();
    static bool running;
    static int round;
    const int MostAnswers = 10;

    // solange ein KI-Feld im Bildschirmschoner steckt
    public static void Run(bool on)
    {
        lock (gate)
        {
            if (on == running) return;
            running = on;
            round++;
            if (on)
            {
                int mine = round;
                new Thread(() => Accept(mine)) { IsBackground = true }.Start();
                return;
            }
            foreach (var p in open.ToArray()) try { p.Dispose(); } catch (IOException) { }
            open.Clear();
            cards.Clear();
        }
    }

    static void Accept(int mine)
    {
        while (true)
        {
            NamedPipeServerStream pipe = null;
            try
            {
                lock (gate)
                {
                    if (!running || round != mine) return;
                    pipe = AgentPipe.Listen();
                    open.Add(pipe);
                }
                pipe.WaitForConnection();
                var p = pipe;
                new Thread(() => Serve(p)) { IsBackground = true }.Start();
            }
            catch (Exception)           // geschlossen, oder der Name ist gerade belegt
            {
                if (pipe != null) Drop(pipe);
                Thread.Sleep(1000);
            }
        }
    }

    static void Drop(NamedPipeServerStream pipe)
    {
        lock (gate) open.Remove(pipe);
        try { pipe.Dispose(); } catch (IOException) { }
    }

    static void Serve(NamedPipeServerStream pipe)
    {
        AgentCard card = null;
        try
        {
            card = Read(AgentPipe.Receive(pipe));
            if (card == null || !card.Asks) { if (card != null) Add(card); return; }
            card.Reply = text =>
            {
                lock (gate) if (!cards.Remove(card)) return;            // schon beantwortet oder weg
                try { AgentPipe.Send(pipe, text); pipe.WaitForPipeDrain(); }
                catch (IOException) { }
                catch (InvalidOperationException) { }
                Drop(pipe);
            };
            Add(card);
            AgentPipe.Receive(pipe);        // kehrt zurück, wenn die Rückfrage woanders beantwortet wurde
        }
        catch (Exception) { }
        finally
        {
            if (card != null && card.Asks) lock (gate) cards.Remove(card);
            Drop(pipe);
        }
    }

    internal static void Add(AgentCard card)
    {
        lock (gate)
        {
            // Je Unterhaltung nur die neueste Antwort
            if (!card.Asks) cards.RemoveAll(c => !c.Asks && c.Session == card.Session);
            cards.Add(card);
            while (cards.FindAll(c => !c.Asks).Count > MostAnswers) cards.Remove(cards.Find(c => !c.Asks));
        }
    }

    // Rückfragen zuerst, die älteste vorn; danach die Antworten, die neueste vorn
    public static List<AgentCard> All(bool answers)
    {
        lock (gate)
        {
            var list = cards.FindAll(c => c.Asks);
            if (answers) { var done = cards.FindAll(c => !c.Asks); done.Reverse(); list.AddRange(done); }
            return list;
        }
    }

    public static void Remove(AgentCard card) { lock (gate) if (!card.Asks) cards.Remove(card); }
    public static void Clear() { lock (gate) cards.Clear(); }

    // ---------- Meldung von Claude Code lesen; null = geht uns nichts an
    internal static AgentCard Read(string message)
    {
        if (message == null) return null;
        var outer = AgentJson.Read(message);
        var m = AgentJson.Read(AgentJson.Str(outer, "input"));
        if (m == null) return null;
        var card = new AgentCard { Session = AgentJson.Str(m, "session_id"), Project = Folder(AgentJson.Str(m, "cwd")) };
        card.Parents = Array.ConvertAll(AgentJson.List(outer, "parents"), Convert.ToInt32);
        string what = AgentJson.Str(m, "hook_event_name");
        if (what == "Stop")
        {
            card.Text = Clean(AgentJson.Str(m, "last_assistant_message"));
            return card.Text.Length == 0 ? null : card;
        }
        if (what != "PermissionRequest") return null;
        card.Reply = delegate { };
        card.Tool = AgentJson.Str(m, "tool_name");
        card.Input = AgentJson.Map(m, "tool_input") ?? new Dictionary<string, object>();
        if (card.Tool == "AskUserQuestion") return ReadQuestions(card) ? card : null;
        card.Title = AgentJson.Str(card.Input, "description");
        card.Text = Describe(card.Tool, card.Input);
        return card;
    }

    static bool ReadQuestions(AgentCard card)
    {
        card.Questions = new List<AgentQuestion>();
        foreach (var o in AgentJson.List(card.Input, "questions"))
        {
            var q = o as Dictionary<string, object>;
            object many;
            var made = new AgentQuestion { Text = Clean(AgentJson.Str(q, "question")), Many = q != null && q.TryGetValue("multiSelect", out many) && many is bool && (bool)many };
            foreach (var a in AgentJson.List(q, "options"))
            {
                var option = a as Dictionary<string, object>;
                made.Options.Add(new KeyValuePair<string, string>(AgentJson.Str(option, "label"), Clean(AgentJson.Str(option, "description"))));
            }
            if (AgentJson.Str(q, "question").Length == 0 || made.Options.Count == 0) return false;
            card.Questions.Add(made);
        }
        return card.Questions.Count > 0;
    }

    internal static string Folder(string path)
    {
        string p = path.TrimEnd('\\', '/');
        return p.Substring(p.LastIndexOfAny(new[] { '\\', '/' }) + 1);
    }

    // Was genau erlaubt werden soll. Immer vollständig, damit niemand etwas freigibt, das er nicht sieht.
    static string Describe(string tool, Dictionary<string, object> input)
    {
        string command = AgentJson.Str(input, "command");
        var sb = new StringBuilder(command);
        foreach (var p in input)
        {
            if (p.Key == "command" || p.Key == "description") continue;
            if (sb.Length > 0) sb.Append('\n');
            sb.Append(p.Key).Append(": ").Append(p.Value is string ? (string)p.Value : AgentJson.Write(p.Value));
        }
        return Clean(sb.ToString());
    }

    // Steuerzeichen und Zeichen, die die Schreibrichtung umdrehen, könnten einen Befehl anders aussehen lassen, als er ist
    internal static string Clean(string s, bool strict = true)
    {
        var sb = new StringBuilder(s.Length);
        foreach (char c in s.Replace("\r\n", "\n").Replace("\t", "    "))
        {
            var kind = char.GetUnicodeCategory(c);
            if (c == '\n') sb.Append(c);
            else if (kind == System.Globalization.UnicodeCategory.Control || kind == System.Globalization.UnicodeCategory.Format) { if (strict) sb.Append('\uFFFD'); }
            else sb.Append(c);
        }
        return sb.ToString().Trim('\n', ' ');
    }

    // ---------- Antworten
    static string Decision(Dictionary<string, object> decision)
    {
        return AgentJson.Write(new Dictionary<string, object>
        {
            { "hookSpecificOutput", new Dictionary<string, object> { { "hookEventName", "PermissionRequest" }, { "decision", decision } } }
        });
    }

    internal static string AllowText { get { return Decision(new Dictionary<string, object> { { "behavior", "allow" } }); } }
    internal static string DenyText { get { return Decision(new Dictionary<string, object> { { "behavior", "deny" }, { "message", "The user declined this in the ScreenMoon screensaver." } }); } }

    public static void Allow(AgentCard card) { Later(card, AllowText); }
    public static void Deny(AgentCard card) { Later(card, DenyText); }

    // eine Antwort gewählt; bei mehreren möglichen nur an- oder abgekreuzt
    public static void Choose(AgentCard card, string option)
    {
        var q = card.Question;
        if (q == null) return;
        if (q.Many) { if (!card.Marked.Remove(option)) card.Marked.Add(option); return; }
        Answer(card, q, option);
    }

    public static void ChooseMarked(AgentCard card)
    {
        var q = card.Question;
        if (q == null || card.Marked.Count == 0) return;
        Answer(card, q, string.Join(", ", q.Options.FindAll(o => card.Marked.Contains(o.Key)).ConvertAll(o => o.Key).ToArray()));
    }

    static void Answer(AgentCard card, AgentQuestion q, string answer)
    {
        var original = (Dictionary<string, object>)AgentJson.List(card.Input, "questions")[card.Answers.Count];
        card.Answers[AgentJson.Str(original, "question")] = answer;
        card.Marked.Clear();
        card.Page = 0;
        if (card.Question == null) Later(card, AnswerText(card));
    }

    internal static string AnswerText(AgentCard card)
    {
        var input = new Dictionary<string, object>(card.Input);
        input["answers"] = card.Answers;
        return Decision(new Dictionary<string, object> { { "behavior", "allow" }, { "updatedInput", input } });
    }

    // die Pipe könnte klemmen, das Fenster soll dann nicht stehen bleiben
    static void Later(AgentCard card, string text) { ThreadPool.QueueUserWorkItem(delegate { card.Reply(text); }); }

    // ---------- Beispiele für die Vorschau
    public static List<AgentCard> Example()
    {
        return new List<AgentCard> { new AgentCard { Project = Lang.T("mein-projekt"), Tool = "Bash", Title = "", Text = "npm run build", Reply = delegate { } } };
    }
}

// Trägt ScreenMoon in der settings.json von Claude Code ein und wieder aus. Alles andere darin bleibt stehen.
static class ClaudeCode
{
    static readonly string[] Events = { "PermissionRequest", "Stop" };
    internal static string Folder = Environment.GetEnvironmentVariable("CLAUDE_CONFIG_DIR") ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".claude");
    static string FilePath { get { return Path.Combine(Folder, "settings.json"); } }

#if STORE
    // Der Programmordner heißt nach jedem Update anders, dieser Name bleibt (AppxManifest.xml)
    internal static string Command = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), @"Microsoft\WindowsApps\ScreenMoon.exe");
#else
    internal static string Command = Application.ExecutablePath;
#endif

    public static bool Installed { get { return Directory.Exists(Folder); } }

    static bool Ours(object hook)
    {
        var h = hook as Dictionary<string, object>;
        return h != null && Array.IndexOf(AgentJson.List(h, "args"), AgentHook.Switch) >= 0;
    }

    static Dictionary<string, object> Load()
    {
        if (!File.Exists(FilePath)) return new Dictionary<string, object>();
        string text = File.ReadAllText(FilePath);
        if (text.Trim().Length == 0) return new Dictionary<string, object>();
        var root = AgentJson.Read(text);
        if (root == null) throw new InvalidDataException();
        return root;
    }

    // eingetragener Pfad, null = nicht verbunden
    static string Found()
    {
        var hooks = AgentJson.Map(Load(), "hooks");
        foreach (var e in Events)
            foreach (var group in AgentJson.List(hooks, e))
                foreach (var h in AgentJson.List(group as Dictionary<string, object>, "hooks"))
                    if (Ours(h)) return AgentJson.Str((Dictionary<string, object>)h, "command");
        return null;
    }

    public static bool Connected
    {
        get { try { return Found() != null; } catch (Exception) { return false; } }
    }

    // Wirft bei Fehlern, die Datei bleibt dann, wie sie war
    public static void Connect(bool on)
    {
        var root = Load();
        var hooks = AgentJson.Map(root, "hooks");
        if (hooks == null)
        {
            if (root.ContainsKey("hooks")) throw new InvalidDataException();
            if (!on) return;
            hooks = new Dictionary<string, object>();
        }
        foreach (var e in Events)
        {
            var groups = new List<object>();
            foreach (var g in AgentJson.List(hooks, e))
            {
                var group = g as Dictionary<string, object>;
                var all = AgentJson.List(group, "hooks");
                var rest = Array.FindAll(all, h => !Ours(h));
                if (rest.Length == all.Length) { groups.Add(g); continue; }
                if (rest.Length == 0) continue;
                group["hooks"] = rest;
                groups.Add(group);
            }
            if (on)
            {
                var hook = new Dictionary<string, object> { { "type", "command" }, { "command", Command }, { "args", new object[] { AgentHook.Switch } } };
                // Eine Rückfrage darf bis zu 12 Stunden offen bleiben; eine fertige Antwort wird nur gemeldet und hält Claude nicht auf
                if (e == "Stop") hook["async"] = true; else hook["timeout"] = 43200;
                groups.Add(new Dictionary<string, object> { { "hooks", new object[] { hook } } });
            }
            if (groups.Count > 0) hooks[e] = groups.ToArray(); else hooks.Remove(e);
        }
        if (hooks.Count > 0) root["hooks"] = hooks; else root.Remove("hooks");
        Save(AgentJson.Pretty(root));
    }

    static void Save(string text)
    {
        Directory.CreateDirectory(Folder);
        string fresh = FilePath + ".screenmoon-neu";
        File.WriteAllText(fresh, text, new UTF8Encoding(false));
        if (File.Exists(FilePath)) File.Replace(fresh, FilePath, FilePath + ".screenmoon-sicherung");
        else File.Move(fresh, FilePath);
    }

    // ScreenMoon liegt jetzt woanders: sonst würde Claude Code eine Datei aufrufen, die es nicht mehr gibt
    public static void Repair()
    {
        try
        {
            string old = Found();
            if (old != null && !string.Equals(old, Command, StringComparison.OrdinalIgnoreCase) && !File.Exists(old)) Connect(true);
        }
        catch (Exception) { }
    }
}

// Offene Fenster von KI-Programmen und Browsern, in denen gerade eine KI zu sehen ist
static class AgentWindows
{
    delegate bool EnumProc(IntPtr h, IntPtr l);
    [DllImport("user32.dll")] static extern bool EnumWindows(EnumProc f, IntPtr l);
    [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr h);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetWindowText(IntPtr h, StringBuilder s, int max);
    [DllImport("user32.dll")] static extern int GetWindowLong(IntPtr h, int index);
    [DllImport("user32.dll")] static extern IntPtr GetWindow(IntPtr h, uint what);
    [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr h, out uint id);
    [DllImport("dwmapi.dll")] static extern int DwmGetWindowAttribute(IntPtr h, int what, out int value, int size);

    public class Found { public IntPtr Handle; public int Process; public string Name = "", Title = ""; }

    static readonly string[] Programs = { "claude", "Claude", "chatgpt", "ChatGPT", "copilot", "Copilot", "m365copilot", "Copilot", "perplexity", "Perplexity", "lm studio", "LM Studio", "ollama app", "Ollama" };
    static readonly string[] Browsers = { "chrome", "msedge", "firefox", "brave", "opera", "vivaldi", "arc", "zen" };
    static readonly string[] Sites = { "ChatGPT", "Claude", "Gemini", "Perplexity", "Copilot", "Le Chat", "DeepSeek", "Grok" };

    static readonly object gate = new object();
    static List<Found> all = new List<Found>();
    static bool busy;
    static int next = Environment.TickCount;
    internal static Func<List<Found>> Look = Read;       // austauschbar für Tests

    static List<Found> Read()
    {
        var list = new List<Found>();
        int own = Process.GetCurrentProcess().Id;
        var names = new Dictionary<int, string>();
        EnumWindows((h, l) =>
        {
            int hidden;
            uint id;
            if (!IsWindowVisible(h) || GetWindow(h, 4) != IntPtr.Zero || (GetWindowLong(h, -20) & 0x80) != 0) return true;       // Unterfenster, TOOLWINDOW
            if (DwmGetWindowAttribute(h, 14, out hidden, 4) == 0 && hidden != 0) return true;       // auf einem anderen virtuellen Desktop oder schlafend
            var title = new StringBuilder(300);
            GetWindowText(h, title, title.Capacity);
            GetWindowThreadProcessId(h, out id);
            if (title.Length == 0 || id == own) return true;
            string name;
            if (!names.TryGetValue((int)id, out name))
            {
                try { using (var p = Process.GetProcessById((int)id)) name = p.ProcessName; } catch (Exception) { name = ""; }
                names[(int)id] = name;
            }
            list.Add(new Found { Handle = h, Process = (int)id, Name = name, Title = title.ToString() });
            return true;
        }, IntPtr.Zero);
        return list;
    }

    static List<Found> Now()
    {
        lock (gate)
        {
            if (!busy && unchecked(Environment.TickCount - next) >= 0)
            {
                busy = true;
                ThreadPool.QueueUserWorkItem(delegate
                {
                    List<Found> found = null;
                    try { found = Look(); } catch (Exception) { }
                    lock (gate) { if (found != null) all = found; busy = false; next = unchecked(Environment.TickCount + 2000); }
                });
            }
            return all;
        }
    }

    // Name fürs Feld, null = keine KI
    internal static string Label(Found w)
    {
        for (int i = 0; i < Programs.Length; i += 2) if (string.Equals(w.Name, Programs[i], StringComparison.OrdinalIgnoreCase)) return Programs[i + 1];
        if (Array.Exists(Browsers, b => string.Equals(b, w.Name, StringComparison.OrdinalIgnoreCase)))
            foreach (var s in Sites)
                if (System.Text.RegularExpressions.Regex.IsMatch(w.Title, @"(^|[-–—|:·] ?|\bGoogle )" + s + @"( ?[-–—|:·]|$)")) return s;
        return null;
    }

    // je KI ein Fenster, das oberste
    public static List<KeyValuePair<string, IntPtr>> Apps()
    {
        var list = new List<KeyValuePair<string, IntPtr>>();
        foreach (var w in Now())
        {
            string name = Label(w);
            if (name != null && !list.Exists(p => p.Key == name)) list.Add(new KeyValuePair<string, IntPtr>(name, w.Handle));
        }
        list.Sort((a, b) => string.CompareOrdinal(a.Key, b.Key));       // feste Reihenfolge, sonst springen die Knöpfe
        return list;
    }

    // KIs, die sich auch starten lassen, wenn sie nicht offen sind
    static readonly string[] Starts = { "Claude", "https://claude.ai/", "ChatGPT", "https://chatgpt.com/", "Gemini", "https://gemini.google.com/app" };
    internal static Action<string> Start = s => { using (Process.Start(new ProcessStartInfo(s) { UseShellExecute = true })) { } };       // austauschbar für Tests

    // Auswahl unter UNTERHALTUNGEN: die üblichen und was sonst noch offen ist
    public static List<string> Names()
    {
        var list = new List<string>();
        for (int i = 0; i < Starts.Length; i += 2) list.Add(Starts[i]);
        foreach (var a in Apps()) if (!list.Contains(a.Key)) list.Add(a.Key);
        return list;
    }
    public static string Address(string name) { return Starts[Array.IndexOf(Starts, name) + 1]; }
    public static bool CanStart(string name) { return Array.IndexOf(Starts, name) % 2 == 0; }
    // Die Claude-App meldet sich bei Windows für claude:// an, sonst geht es im Browser weiter
    static bool HasApp()
    {
        using (var k = Microsoft.Win32.Registry.ClassesRoot.OpenSubKey("claude")) return k != null && k.GetValue("URL Protocol") != null;
    }
    internal static Func<bool> App = HasApp;            // austauschbar für Tests
    // path = bestimmtes Projekt oder Chat bei Claude
    public static void Launch(string name, string path = "")
    {
        if (name == "Claude" && path.Length > 0) Start((App() ? "claude://claude.ai/" : "https://claude.ai/") + path);
        else Start(name == "Claude" && App() ? "claude://" : Starts[Array.IndexOf(Starts, name) + 1]);
    }

    // Fenster, in dem diese Rückfrage steht
    public static IntPtr For(AgentCard card) { return For(card.Parents, card.Project); }
    public static IntPtr For(int[] parents, string project)
    {
        var windows = Now();
        foreach (int id in parents)
        {
            var mine = windows.FindAll(w => w.Process == id);
            if (mine.Count == 0) continue;
            // mehrere Fenster desselben Programms: das mit dem Ordnernamen im Titel
            return (mine.Find(w => project.Length > 0 && w.Title.IndexOf(project, StringComparison.OrdinalIgnoreCase) >= 0) ?? mine[0]).Handle;
        }
        return IntPtr.Zero;
    }
}

// Ein fremdes Fenster (Claude, ChatGPT, Terminal) für eine Weile über den Bildschirmschoner holen und danach genau so zurückstellen
class GuestWindow
{
    [StructLayout(LayoutKind.Sequential)] struct RECT { public int Left, Top, Right, Bottom; }
    [StructLayout(LayoutKind.Sequential)] struct POINT { public int X, Y; }
    [StructLayout(LayoutKind.Sequential)] struct PLACEMENT { public int Length, Flags, Show; public POINT Min, Max; public RECT Normal; }
    [DllImport("user32.dll")] static extern bool GetWindowPlacement(IntPtr h, ref PLACEMENT p);
    [DllImport("user32.dll")] static extern bool SetWindowPlacement(IntPtr h, ref PLACEMENT p);
    [DllImport("user32.dll")] static extern bool SetWindowPos(IntPtr h, IntPtr after, int x, int y, int w, int hh, uint flags);
    [DllImport("user32.dll")] static extern bool ShowWindowAsync(IntPtr h, int how);
    [DllImport("user32.dll")] static extern bool IsWindow(IntPtr h);
    [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr h);
    [DllImport("user32.dll")] static extern bool IsIconic(IntPtr h);
    [DllImport("user32.dll")] static extern int GetWindowLong(IntPtr h, int index);
    [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr h, out uint id);
    const uint NoMove = 2, NoSize = 1, NoActivate = 0x10, Async = 0x4000;

    public readonly IntPtr Handle;
    readonly uint process;
    readonly bool wasTop;
    readonly int started = Environment.TickCount;
    PLACEMENT before;

    readonly bool popup;                // eigenes Fenster (Popup): verschwindet danach, statt wieder an seinen Platz zu gehen

    public GuestWindow(IntPtr h, System.Drawing.Rectangle screen, bool popup)
    {
        this.popup = popup;
        Handle = h;
        GetWindowThreadProcessId(h, out process);
        wasTop = Topmost;
        before.Length = Marshal.SizeOf(typeof(PLACEMENT));
        GetWindowPlacement(h, ref before);
        if (before.Show != 1) ShowWindowAsync(h, 9);        // RESTORE: maximiert bliebe ringsum kein Platz zum Zurückklicken
        if (popup)
        {
            ShowWindowAsync(h, 5);
            SetWindowPos(h, new IntPtr(-1), screen.X, screen.Y, screen.Width, screen.Height, Async);
            return;
        }
        int w = screen.Width * 7 / 10, high = screen.Height * 8 / 10;
        SetWindowPos(h, new IntPtr(-1), screen.X + (screen.Width - w) / 2, screen.Y + (screen.Height - high) / 2, w, high, Async);
    }

    bool Topmost { get { return (GetWindowLong(Handle, -20) & 8) != 0; } }

    // Nach oben geholt? Fenster von Programmen mit Adminrechten lassen das nicht zu.
    public bool Alive
    {
        get
        {
            if (!IsWindow(Handle) || !IsWindowVisible(Handle)) return false;
            return unchecked(Environment.TickCount - started) < 1500 || (Topmost && !IsIconic(Handle));
        }
    }

    // auch Menüs und Dateifenster desselben Programms
    public bool Owns(IntPtr h) { uint id; GetWindowThreadProcessId(h, out id); return h != IntPtr.Zero && id == process; }

    // Ein weiteres Fenster des Pop-ups, etwa zum Anmelden, läge sonst unter dem Bildschirmschoner
    public void Lift(IntPtr h)
    {
        if (popup && h != Handle && Owns(h) && (GetWindowLong(h, -20) & 8) == 0) SetWindowPos(h, new IntPtr(-1), 0, 0, 0, 0, NoMove | NoSize | NoActivate | Async);
    }

    public void Back()
    {
        if (!IsWindow(Handle)) return;
        if (popup) { ShowWindowAsync(Handle, 0); return; }
        if (!wasTop) SetWindowPos(Handle, new IntPtr(-2), 0, 0, 0, 0, NoMove | NoSize | NoActivate | Async);
        before.Flags |= 4;          // WPF_ASYNCWINDOWPLACEMENT
        if (before.Show == 2) before.Show = 7;      // minimiert, ohne ein anderes Fenster nach vorn zu holen
        SetWindowPlacement(Handle, ref before);
    }
}

}
