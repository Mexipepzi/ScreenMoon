// Elemente des Bildschirmschoners dauerhaft auf dem Desktop, je Element ein eigenes durchsichtiges Fenster. Klicks gehen hindurch.
// Copyright (C) 2026 Mexipepzi and contributors
// SPDX-License-Identifier: GPL-3.0-only

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows.Forms;

namespace ScreenMoon
{

// Durchsichtiges Fenster für ein Element. Bekommt nie den Fokus.
class DeskWindow : NativeWindow
{
    [StructLayout(LayoutKind.Sequential)] struct POINT { public int X, Y; }
    [StructLayout(LayoutKind.Sequential)] struct SIZE { public int W, H; }
    [StructLayout(LayoutKind.Sequential, Pack = 1)] struct BLEND { public byte Op, Flags, Alpha, Format; }
    [DllImport("user32.dll", SetLastError = true)] static extern bool UpdateLayeredWindow(IntPtr h, IntPtr screen, ref POINT at, ref SIZE size, IntPtr dc, ref POINT from, int key, ref BLEND blend, int flags);
    [DllImport("user32.dll")] static extern IntPtr GetDC(IntPtr h);
    [DllImport("user32.dll")] static extern int ReleaseDC(IntPtr h, IntPtr dc);
    [DllImport("gdi32.dll")] static extern IntPtr CreateCompatibleDC(IntPtr dc);
    [DllImport("gdi32.dll")] static extern bool DeleteDC(IntPtr dc);
    [DllImport("gdi32.dll")] static extern IntPtr SelectObject(IntPtr dc, IntPtr o);
    [DllImport("gdi32.dll")] static extern bool DeleteObject(IntPtr o);
    [DllImport("user32.dll")] static extern int GetWindowLong(IntPtr h, int index);
    [DllImport("user32.dll")] static extern int SetWindowLong(IntPtr h, int index, int value);
    [DllImport("user32.dll")] static extern bool SetWindowPos(IntPtr h, IntPtr after, int x, int y, int w, int hh, uint flags);
    [DllImport("user32.dll")] static extern bool ShowWindow(IntPtr h, int how);
    [DllImport("user32.dll")] static extern bool SetWindowDisplayAffinity(IntPtr h, uint how);

    const int Through = 0x20, Style = 0x80000 | Through | 0x80 | 0x08000000;      // LAYERED | TRANSPARENT | TOOLWINDOW | NOACTIVATE

    public Action<Point> Down, Up;          // Punkt auf dem ganzen Desktop
    public Func<Point, int, bool> Wheel;
    public Func<bool> OverButton = () => false;
    public Rectangle Area { get; private set; }
    public bool Shown { get; private set; }
    bool active;                            // reagiert gerade auf die Maus
    byte alpha = 255;
    Bitmap picture;                         // zum Ein- und Ausblenden noch einmal gebraucht

    public DeskWindow(bool behind, bool secret)
    {
        CreateHandle(new CreateParams { Caption = "ScreenMoon", Style = unchecked((int)0x80000000), ExStyle = Style | (behind ? 0 : 8) });
        // 0x11 = fehlt in Screenshots, ab Windows 10 2004. Davor nur 1 = dort steht eine schwarze Fläche.
        if (secret && !SetWindowDisplayAffinity(Handle, 0x11)) SetWindowDisplayAffinity(Handle, 1);
    }

    public bool Active
    {
        set
        {
            if (value == active) return;
            active = value;
            int now = GetWindowLong(Handle, -20);
            SetWindowLong(Handle, -20, value ? now & ~Through : now | Through);
        }
    }

    public void Paint(Rectangle area, Bitmap b)
    {
        if (picture != null) picture.Dispose();
        picture = b;
        Area = area;
        Push();
    }

    public byte Alpha { get { return alpha; } set { if (value == alpha) return; alpha = value; if (picture != null) Push(); } }

    void Push()
    {
        IntPtr screen = GetDC(IntPtr.Zero), dc = CreateCompatibleDC(screen), bits = picture.GetHbitmap(Color.FromArgb(0)), old = SelectObject(dc, bits);
        try
        {
            var at = new POINT { X = Area.X, Y = Area.Y };
            var size = new SIZE { W = Area.Width, H = Area.Height };
            var from = new POINT();
            var blend = new BLEND { Alpha = alpha, Format = 1 };
            UpdateLayeredWindow(Handle, screen, ref at, ref size, dc, ref from, 0, ref blend, 2);
        }
        finally
        {
            SelectObject(dc, old);
            DeleteObject(bits);
            DeleteDC(dc);
            ReleaseDC(IntPtr.Zero, screen);
        }
    }

    public void Show(bool on)
    {
        if (on == Shown) return;
        Shown = on;
        ShowWindow(Handle, on ? 8 : 0);             // SHOWNA, ohne den Fokus zu nehmen
    }

    // direkt hinter dieses Fenster, 0 = ganz nach vorn, 1 = ganz nach hinten
    public void Place(IntPtr after) { SetWindowPos(Handle, after, 0, 0, 0, 0, 0x13); }

    static Point At(IntPtr l) { int v = unchecked((int)l.ToInt64()); return new Point((short)(v & 0xFFFF), (short)(v >> 16)); }

    protected override void WndProc(ref Message m)
    {
        switch (m.Msg)
        {
            case 0x21: m.Result = new IntPtr(3); return;            // MOUSEACTIVATE: nicht aktiv werden
            case 0x20: Cursor.Current = OverButton() ? Cursors.Hand : Cursors.Default; m.Result = new IntPtr(1); return;
            case 0x201: case 0x202:
                var p = At(m.LParam);
                p.Offset(Area.Location);
                var act = m.Msg == 0x201 ? Down : Up;
                if (act != null) act(p);
                return;
            case 0x20A: if (Wheel != null) Wheel(At(m.LParam), unchecked((short)(m.WParam.ToInt64() >> 16))); return;
        }
        base.WndProc(ref m);
    }

    public void Close()
    {
        DestroyHandle();
        if (picture != null) picture.Dispose();
        picture = null;
    }
}

// Alle Elemente eines Bildschirms
class DeskBoard
{
    public readonly Screen Screen;
    readonly Scene scene;
    readonly FeedView feed = new FeedView();
    readonly List<DeskWindow> windows = new List<DeskWindow>();
    readonly string[] drawn;                // so sieht das Fenster gerade aus
    ItemPainter.Block[] blocks = new ItemPainter.Block[0];
    ItemPainter.Part pressed;
    string hot;
    bool active;

    public readonly int Pace;               // so oft muss neu gebaut werden, in ms
    public readonly bool Atomic;
    public bool Music { get { return scene.Items.Exists(i => i.Music || i.Lyrics); } }
    public List<DeskWindow> Windows { get { return windows; } }

    public DeskBoard(Screen screen, Scene scene, bool behind, bool secret)
    {
        Screen = screen;
        this.scene = scene;
        drawn = new string[scene.Items.Count];
        Pace = 500;
        foreach (var i in scene.Items)
        {
            Atomic |= i.Clock && i.Precision >= 2;
            Pace = Math.Min(Pace, i.Clock ? i.Precision >= 4 ? 30 : i.Precision == 3 ? 40 : i.Precision == 2 ? 100 : 500 : i.Weather ? 500 : LyricsPainter.Lively(i) ? 40 : 100);
            var w = new DeskWindow(behind, secret) { Down = Down, Up = Up, OverButton = () => hot != null };
            w.Wheel = Wheel;
            windows.Add(w);
        }
        feed.Open = DeskLayer.Bring;
        feed.Launch = (name, path) => { try { AgentWindows.Launch(name, path); } catch (Exception) { } };     // kein Browser eingerichtet
        feed.Write = (chat, copy) => DeskWriteForm.Ask(chat, copy, Screen);
    }

    public void Build(NowPlaying music)
    {
        long now = AtomTime.UtcTicks;
        blocks = scene.Items.ConvertAll(i => Stage.Make(i, Screen.Bounds.Size, now, music, feed, false, false)).ToArray();
    }

    // on = reagiert auf die Maus, away = weicht ihr aus
    public bool Step(bool visible, bool on, bool away, Point mouse)
    {
        active = on;
        var local = new Point(mouse.X - Screen.Bounds.X, mouse.Y - Screen.Bounds.Y);
        var over = on ? ButtonAt(local) : null;
        hot = over == null ? null : over.Id;
        bool fading = false;
        for (int i = 0; i < windows.Count; i++)
        {
            var w = windows[i];
            var b = blocks[i];
            bool usable = on && b.Parts.Exists(p => p.Id != null);
            var r = Rectangle.Ceiling(b.Box);
            r.Inflate(4, 4);
            r.Intersect(new Rectangle(Point.Empty, Screen.Bounds.Size));        // nicht auf den Bildschirm daneben
            bool empty = b.Parts.Count == 0 || r.Width <= 0 || r.Height <= 0;
            w.Active = usable;
            if (!visible || empty) { w.Show(false); drawn[i] = null; continue; }
            bool mine = usable && hot != null && b.Parts.Exists(p => p.Id == hot);
            string key = b.Key + "|" + r + "|" + usable + "|" + (mine ? hot : "");
            if (key != drawn[i]) { drawn[i] = key; w.Paint(new Rectangle(r.X + Screen.Bounds.X, r.Y + Screen.Bounds.Y, r.Width, r.Height), Picture(i, r, usable)); }
            int want = away && !usable && w.Area.Contains(mouse) ? 30 : 255, step = want - w.Alpha;
            if (step != 0) { w.Alpha = (byte)(w.Alpha + Math.Sign(step) * Math.Min(Math.Abs(step), 60)); fading |= w.Alpha != want; }
            w.Show(true);
        }
        return fading;
    }

    Bitmap Picture(int i, Rectangle r, bool usable)
    {
        var it = scene.Items[i];
        var front = new Bitmap(r.Width, r.Height, PixelFormat.Format32bppPArgb);
        using (var g = Graphics.FromImage(front)) { g.TranslateTransform(-r.X, -r.Y); ItemPainter.Draw(g, it, blocks[i], hot); }
        // Ohne Fläche dahinter braucht die Schrift einen Rand, sonst ist Weiß auf einem weißen Fenster nicht zu lesen
        bool edge = it.Back.A == 0 && !(it.Lyrics && it.Look.Edge != LyricsLook.NoEdge);
        if (!edge && !usable) return front;
        var all = new Bitmap(r.Width, r.Height, PixelFormat.Format32bppPArgb);
        using (front)
        using (var g = Graphics.FromImage(all))
        {
            if (usable)         // zeigt, dass es sich jetzt bedienen lässt, und fängt auch Klicks neben den Knöpfen
            {
                using (var plate = new SolidBrush(Color.FromArgb(110, 0, 0, 0))) g.FillRectangle(plate, 0, 0, r.Width, r.Height);
                using (var line = new Pen(Theme.Green)) g.DrawRectangle(line, 0, 0, r.Width - 1, r.Height - 1);
            }
            if (edge)
                using (var a = new ImageAttributes())
                {
                    float shade = it.Fore.GetBrightness() < 0.35f ? 1 : 0;
                    a.SetColorMatrix(new ColorMatrix(new[]
                    {
                        new float[] { 0, 0, 0, 0, 0 }, new float[] { 0, 0, 0, 0, 0 }, new float[] { 0, 0, 0, 0, 0 }, new float[] { 0, 0, 0, 0.45f, 0 }, new[] { shade, shade, shade, 0, 1 }
                    }));
                    foreach (var d in new[] { new Point(-1, 0), new Point(1, 0), new Point(0, -1), new Point(0, 1), new Point(2, 2) })
                        g.DrawImage(front, new Rectangle(d.X, d.Y, r.Width, r.Height), 0, 0, r.Width, r.Height, GraphicsUnit.Pixel, a);
                }
            g.DrawImageUnscaled(front, 0, 0);
        }
        return all;
    }

    // ---------- Maus, nur solange die Tasten gehalten werden
    ItemPainter.Part ButtonAt(Point p)
    {
        for (int i = blocks.Length - 1; i >= 0; i--) { var b = ItemPainter.ButtonAt(blocks[i], p); if (b != null) return b; }
        return null;
    }

    Point Local(Point p) { return new Point(p.X - Screen.Bounds.X, p.Y - Screen.Bounds.Y); }
    void Down(Point p) { pressed = active ? ButtonAt(Local(p)) : null; }
    void Up(Point p)
    {
        var b = active && pressed != null ? ButtonAt(Local(p)) : null;
        bool same = b != null && b.Id == pressed.Id && b.Click != null;
        pressed = null;
        if (same) b.Click();
    }

    bool Wheel(Point p, int delta)
    {
        if (!active) return false;
        foreach (var k in blocks)
        {
            if (!k.Box.Contains(Local(p))) continue;
            if (k.Top) { feed.From -= Math.Sign(delta); return true; }
            var v = k.Parts.Find(q => q.Kind == 'V');
            if (v == null) continue;
            feed.Scroll += delta / 120f * v.Em * 2.4f;
            return true;
        }
        return false;
    }

    public void Close() { foreach (var w in windows) w.Close(); }
}

class DeskLayer : IDisposable
{
    [DllImport("user32.dll")] static extern short GetAsyncKeyState(int key);
    [DllImport("user32.dll")] static extern IntPtr GetWindow(IntPtr h, uint what);
    [DllImport("user32.dll")] static extern IntPtr FindWindowEx(IntPtr parent, IntPtr after, string cls, string text);
    [DllImport("user32.dll")] static extern bool SetForegroundWindow(IntPtr h);
    [DllImport("user32.dll")] static extern bool ShowWindowAsync(IntPtr h, int how);
    [DllImport("user32.dll")] static extern bool IsIconic(IntPtr h);

    // austauschbar für Tests
    internal static Func<int, bool> Pressed = key => GetAsyncKeyState(key) < 0;
    internal static Func<Point> Mouse = () => Cursor.Position;

    readonly System.Windows.Forms.Timer timer = new System.Windows.Forms.Timer();
    readonly Stopwatch watch = Stopwatch.StartNew();
    readonly List<DeskBoard> boards = new List<DeskBoard>();
    Settings settings;
    long built, sunk;
    bool hidden;

    public DeskLayer() { timer.Tick += delegate { Tick(); }; }

    internal List<DeskBoard> Boards { get { return boards; } }

    // Tasten zum Bedienen: 0 = aus, 1 = Strg + Umschalt, 2 = Strg + Alt
    static bool Held(int keys) { return keys > 0 && Pressed(0x11) && Pressed(keys == 1 ? 0x10 : 0x12); }

    public void Show(Settings s)
    {
        Clear();
        settings = s;
        if (!s.DeskOn) return;
        foreach (var screen in Screen.AllScreens)
        {
            var scene = s.Desk(Hardware.IdOf(screen.DeviceName) ?? screen.DeviceName);
            if (scene.Items.Count > 0) boards.Add(new DeskBoard(screen, scene.Clone(), s.DeskBehind, s.DeskSecret));
        }
        built = sunk = -100000;
        if (boards.Count > 0) { Tick(); timer.Start(); }
    }

    // nach dem An- oder Abstecken eines Monitors
    public void Again() { if (settings != null) Show(settings); }

    // der Bildschirmschoner läuft
    public bool Hidden { set { hidden = value; if (boards.Count > 0) Tick(); } }

    void Tick()
    {
        // Vor dem Weiterzählen: Ein Klick auf einen Knopf darf die Fenster austauschen
        long now = watch.ElapsedMilliseconds;
        IntPtr full = !hidden && settings.DeskSkipFullscreen && DimmerContext.IsFullscreen() ? Win.GetForegroundWindow() : IntPtr.Zero;
        string covered = full == IntPtr.Zero ? null : Screen.FromHandle(full).DeviceName;
        bool held = Held(settings.DeskHold);
        var mouse = Mouse();
        int pace = 500;
        foreach (var b in boards) pace = Math.Min(pace, b.Pace);
        if (!hidden && (held || now - built >= pace - 5))
        {
            built = now;
            if (boards.Exists(b => b.Atomic)) AtomTime.Refresh();
            var music = boards.Exists(b => b.Music) ? Media.Get() : null;
            foreach (var b in boards) b.Build(music);
        }
        else if (hidden && built < 0) return;
        bool fading = false;
        foreach (var b in boards) fading |= b.Step(!hidden && b.Screen.DeviceName != covered, held, settings.DeskAvoid, mouse);
        if (settings.DeskBehind && now - sunk >= 300) { sunk = now; Sink(); }
        int next = hidden ? 500 : fading ? 30 : Math.Min(100, pace);
        if (timer.Interval != next) timer.Interval = next;
    }

    // Hinter alle Fenster, aber direkt vor den Desktop. Auch nach Win + D, das den Desktop nach vorn holt.
    void Sink()
    {
        var own = new List<DeskWindow>();
        foreach (var b in boards) own.AddRange(b.Windows);
        IntPtr desk = Desktop();
        if (desk == IntPtr.Zero) { foreach (var w in own) w.Place(new IntPtr(1)); return; }
        var ready = new List<IntPtr>();
        IntPtr above = GetWindow(desk, 3);
        while (above != IntPtr.Zero && own.Exists(w => w.Handle == above)) { ready.Add(above); above = GetWindow(above, 3); }
        if (ready.Count == own.Count) return;
        foreach (var w in own) if (!ready.Contains(w.Handle)) w.Place(above);
    }

    // Fenster, in dem die Symbole vom Desktop liegen
    internal static IntPtr Desktop()
    {
        foreach (var cls in new[] { "Progman", "WorkerW" })
            for (IntPtr h = FindWindowEx(IntPtr.Zero, IntPtr.Zero, cls, null); h != IntPtr.Zero; h = FindWindowEx(IntPtr.Zero, h, cls, null))
                if (FindWindowEx(h, IntPtr.Zero, "SHELLDLL_DefView", null) != IntPtr.Zero) return h;
        return IntPtr.Zero;
    }

    public static void Bring(IntPtr h)
    {
        if (h == IntPtr.Zero) return;
        if (IsIconic(h)) ShowWindowAsync(h, 9);
        SetForegroundWindow(h);
    }

    // Bild vom Desktop, als Hintergrund beim Gestalten
    public static Scene Preview(Scene items)
    {
        var s = items.Clone();
        string file = Microsoft.Win32.Registry.GetValue(@"HKEY_CURRENT_USER\Control Panel\Desktop", "WallPaper", "") as string;
        s.Kind = Scene.Plain;
        s.Color = Color.FromArgb(38, 42, 54);
        s.File = "";
        if (!string.IsNullOrEmpty(file) && System.IO.File.Exists(file) && !Stage.IsVideo(file)) { s.Kind = Scene.Picture; s.File = file; }
        return s;
    }

    // nur die Elemente, das Bild vom Desktop gehört nicht in die Einstellungen
    public static Scene Only(Scene s)
    {
        var o = new Scene();
        foreach (var i in s.Items) o.Add(SceneItem.Parse(i.Line));
        return o;
    }

    void Clear()
    {
        timer.Stop();
        foreach (var b in boards) b.Close();
        boards.Clear();
    }

    public void Dispose() { Clear(); timer.Dispose(); }
}

// Nachricht an Claude: Die Elemente selbst bekommen nie den Fokus, getippt wird deshalb in einem eigenen Fenster
class DeskWriteForm : TermForm
{
    static DeskWriteForm open;

    public static void Ask(Chat chat, bool copy, Screen screen)
    {
        if (open != null) open.Close();
        open = new DeskWriteForm(chat, copy);
        open.Location = new Point(screen.Bounds.X + (screen.Bounds.Width - open.Width) / 2, screen.Bounds.Y + (screen.Bounds.Height - open.Height) / 2);
        open.Show();
        open.Activate();
    }

    DeskWriteForm(Chat chat, bool copy) : base("Nachricht an Claude …", 560, 136)
    {
        TopMost = true;
        ShowInTaskbar = false;
        StartPosition = FormStartPosition.Manual;
        var field = new TermField(Chats.Draft(chat), 24, 46, 512, 28);
        field.Box.MaxLength = 8000;
        field.Box.AccessibleName = Lang.T("Nachricht an Claude …");
        Controls.Add(field);
        var cancel = new TermButton("ABBRECHEN", 288, 90, 120, 28);
        cancel.Click += (s, e) => Close();
        Controls[0].Click += (s, e) => Close();             // das X schließt sonst nur modale Fenster
        var send = new TermButton("SENDEN", 416, 90, 120, 28) { Primary = true };
        send.Click += (s, e) =>
        {
            if (field.Box.Text.Trim().Length == 0) return;
            Chats.Send(chat, field.Box.Text, copy);
            Close();
        };
        Controls.Add(cancel);
        Controls.Add(send);
        AcceptButton = send;
        CancelButton = cancel;
        ActiveControl = field.Box;
        FormClosed += (s, e) => { if (open == this) open = null; };
        Finish();
        StartPosition = FormStartPosition.Manual;
    }
}

}
