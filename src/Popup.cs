// Webseite einer KI als kleines Fenster ohne Browserleiste über dem Bildschirmschoner, mit Edge oder Chrome von diesem PC.
// Copyright (C) 2026 Mexipepzi and contributors
// SPDX-License-Identifier: GPL-3.0-only
//
// Der Browser bekommt dafür ein eigenes Profil im Ordner von ScreenMoon. So ist klar, welches Fenster dazugehört, und der normale
// Browser bleibt unberührt. Anmelden muss man sich dort einmal selbst. ScreenMoon liest aus dem Profil nichts, es kann es nur löschen.

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;

namespace ScreenMoon
{

static class Popup
{
    delegate bool EnumProc(IntPtr h, IntPtr l);
    [DllImport("user32.dll")] static extern bool EnumWindows(EnumProc f, IntPtr l);
    [DllImport("user32.dll")] static extern bool IsWindow(IntPtr h);
    [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr h);
    [DllImport("user32.dll")] static extern IntPtr GetWindow(IntPtr h, uint what);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetClassName(IntPtr h, StringBuilder s, int max);
    [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr h, out uint id);
    [DllImport("user32.dll")] static extern bool PostMessage(IntPtr h, uint msg, IntPtr w, IntPtr l);

    static readonly Dictionary<string, IntPtr> open = new Dictionary<string, IntPtr>();        // Adresse und ihr Fenster
    static List<IntPtr> before = new List<IntPtr>();
    static Process started;
    static uint browser;                    // Prozess mit unserem Profil
    static string path;

    static string Folder { get { return Path.Combine(Program.BaseDir, "ScreenMoon.browser"); } }
    public static bool HasProfile { get { return Directory.Exists(Folder); } }

    // null = weder Edge noch Chrome gefunden
    internal static Func<string> Browser = () =>
    {
        if (path == null) path = Look();
        return path.Length == 0 ? null : path;
    };
    static string Look()
    {
        foreach (var exe in new[] { "msedge.exe", "chrome.exe" })
            foreach (var root in new[] { Microsoft.Win32.Registry.CurrentUser, Microsoft.Win32.Registry.LocalMachine })
                try
                {
                    using (var k = root.OpenSubKey(@"SOFTWARE\Microsoft\Windows\CurrentVersion\App Paths\" + exe))
                    {
                        string file = k == null ? null : k.GetValue(null) as string;
                        if (file != null && File.Exists(file.Trim('"'))) return file.Trim('"');
                    }
                }
                catch (System.Security.SecurityException) { }
        return "";
    }

    static uint Owner(IntPtr h) { uint id; GetWindowThreadProcessId(h, out id); return id; }

    // Hauptfenster von Edge und Chrome, ohne Menüs und Hinweise
    static List<IntPtr> Windows(bool hidden)
    {
        var list = new List<IntPtr>();
        EnumWindows((h, l) =>
        {
            var name = new StringBuilder(64);
            GetClassName(h, name, name.Capacity);
            if (name.ToString() == "Chrome_WidgetWin_1" && GetWindow(h, 4) == IntPtr.Zero && (hidden || IsWindowVisible(h))) list.Add(h);
            return true;
        }, IntPtr.Zero);
        return list;
    }

    // Fenster von vorhin, sonst wird eins gestartet und Found meldet es, sobald es da ist
    public static IntPtr Open(string url, Rectangle area)
    {
        IntPtr h;
        if (open.TryGetValue(url, out h) && IsWindow(h) && Owner(h) == browser) return h;
        open.Remove(url);
        Remember();
        before = Windows(true);
        started = Process.Start(new ProcessStartInfo(Browser(), "--app=\"" + url + "\" --user-data-dir=\"" + Folder + "\" --no-first-run --no-default-browser-check --disable-sync"
            + (area.IsEmpty ? "" : " --window-position=" + area.X + "," + area.Y + " --window-size=" + area.Width + "," + area.Height)) { UseShellExecute = false });
        return IntPtr.Zero;
    }

    public static IntPtr Found(string url)
    {
        bool over;
        try { over = started == null || started.HasExited; } catch (InvalidOperationException) { over = true; }
        foreach (var h in Windows(false))
        {
            // Läuft der Browser mit diesem Profil schon, gibt der neue Prozess nur die Adresse weiter und endet
            if (before.Contains(h) || (!over && Owner(h) != started.Id) || (over && browser != 0 && Owner(h) != browser && Alive(browser))) continue;
            browser = Owner(h);
            open[url] = h;
            return h;
        }
        return IntPtr.Zero;
    }

    // Beim Anmelden wartet niemand auf das Fenster, der Prozess ist trotzdem unserer
    static void Remember()
    {
        try { if (started != null && !started.HasExited) browser = (uint)started.Id; } catch (InvalidOperationException) { }
    }

    static bool Alive(uint id)
    {
        try { using (var p = Process.GetProcessById((int)id)) return !p.HasExited; }
        catch (Exception) { return false; }
    }

    // Mit dem Bildschirmschoner enden auch die Fenster, die Anmeldung bleibt
    public static void Close()
    {
        open.Clear();
        Remember();
        if (browser == 0) return;
        foreach (var h in Windows(true)) if (Owner(h) == browser) PostMessage(h, 0x10, IntPtr.Zero, IntPtr.Zero);
    }

    // Anmeldung vergessen. false = der Browser hält die Dateien noch fest
    public static bool Forget()
    {
        Close();
        // Solange der Browser noch läuft, legt er gelöschte Dateien neu an. Braucht er zu lange, wird er beendet: Das Profil soll ohnehin weg
        for (int i = 0; i < 30 && browser != 0 && Alive(browser); i++) Thread.Sleep(100);
        if (browser != 0 && Alive(browser))
            try { using (var p = Process.GetProcessById((int)browser)) p.Kill(); }
            catch (Exception) { }           // gerade von selbst zu Ende
        browser = 0;
        for (int i = 0; i < 30; i++)
        {
            try { if (HasProfile) Directory.Delete(Folder, true); return true; }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
            Thread.Sleep(100);
        }
        return false;
    }
}

}
