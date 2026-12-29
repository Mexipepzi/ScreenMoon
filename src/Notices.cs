// Benachrichtigungen von Windows für den Bildschirmschoner. Nur gelesen, nie gespeichert, nichts verlässt den PC.
// Copyright (C) 2026 Mexipepzi and contributors
// SPDX-License-Identifier: GPL-3.0-only

using System;
using System.Collections.Generic;
using System.Threading;

namespace ScreenMoon
{

class Notice
{
    public string App = "", Title = "", Text = "";
    public DateTime Time;
}

static class Notices
{
    public enum Access { Unknown, Allowed, Denied, Missing }        // Missing = dieses Windows kann das nicht

    internal static Func<List<Notice>> Read = () => WindowsNotices.Read();      // austauschbar für Tests
    internal static Func<Access> Check = () => WindowsNotices.Check();
    static readonly object gate = new object();
    static List<Notice> now = new List<Notice>();
    static bool busy;
    static int next = Environment.TickCount, asked = Environment.TickCount, failed;
    static volatile int access;

    public static Access State { get { return (Access)access; } }

    // die neuesten zuerst; fragt Windows im Hintergrund, solange jemand danach fragt
    public static List<Notice> Get()
    {
        lock (gate)
        {
            int t = Environment.TickCount;
            if (unchecked(t - asked) > 10000) now = new List<Notice>();       // war lange nicht gefragt: nicht kurz alte Nachrichten zeigen
            asked = t;
            if (!busy && unchecked(t - next) >= 0) { busy = true; ThreadPool.QueueUserWorkItem(delegate { Load(); }); }
            return now;
        }
    }

    static void Load()
    {
        var found = new List<Notice>();
        bool ok = false;
        try
        {
            access = (int)Check();
            if (State == Access.Allowed) found = Read();
            ok = true;
        }
        catch (Exception) { }
        found.Sort((a, b) => b.Time.CompareTo(a.Time));
        lock (gate)
        {
            failed = ok ? 0 : failed + 1;
            if (ok || failed > 3) now = found;
            next = unchecked(Environment.TickCount + (failed > 3 ? 30000 : 1500));
            busy = false;
        }
    }

    // Windows fragt den Benutzer höchstens einmal. Vom Fenster aus aufrufen, wartet nicht.
    public static void Ask(Action<Access> done)
    {
        try { WindowsNotices.Ask(a => { access = (int)a; done(a); }); }
        catch (Exception) { access = (int)Access.Missing; done(Access.Missing); }
    }

    public static void OpenSettings()
    {
        try { System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("ms-settings:privacy-notifications") { UseShellExecute = true }); }
        catch (Exception) { }
    }

    public static List<Notice> Example()
    {
        return new List<Notice>
        {
            new Notice { App = "WhatsApp", Title = "Lena", Text = Lang.T("Bis gleich!"), Time = DateTime.Today.AddHours(18).AddMinutes(4) },
            new Notice { App = "Outlook", Title = Lang.T("Neuer Termin"), Text = Lang.T("Morgen, 10 Uhr"), Time = DateTime.Today.AddHours(17).AddMinutes(48) }
        };
    }
}

// Eigene Klasse, damit die Windows-Funktionen erst hier geladen werden und Fehler abgefangen sind
static class WindowsNotices
{
    static T Wait<T>(Windows.Foundation.IAsyncOperation<T> operation)
    {
        var task = WindowsRuntimeSystemExtensions.AsTask(operation);
        if (!task.Wait(3000)) throw new TimeoutException();
        return task.Result;
    }

    static Notices.Access From(Windows.UI.Notifications.Management.UserNotificationListenerAccessStatus s)
    {
        return s == Windows.UI.Notifications.Management.UserNotificationListenerAccessStatus.Allowed ? Notices.Access.Allowed
            : s == Windows.UI.Notifications.Management.UserNotificationListenerAccessStatus.Denied ? Notices.Access.Denied : Notices.Access.Unknown;
    }

    public static Notices.Access Check() { return From(Windows.UI.Notifications.Management.UserNotificationListener.Current.GetAccessStatus()); }

    public static void Ask(Action<Notices.Access> done)
    {
        var task = WindowsRuntimeSystemExtensions.AsTask(Windows.UI.Notifications.Management.UserNotificationListener.Current.RequestAccessAsync());
        task.ContinueWith(t => done(t.Status == System.Threading.Tasks.TaskStatus.RanToCompletion ? From(t.Result) : Notices.Access.Missing));
    }

    public static List<Notice> Read()
    {
        var list = new List<Notice>();
        var listener = Windows.UI.Notifications.Management.UserNotificationListener.Current;
        foreach (var n in Wait(listener.GetNotificationsAsync(Windows.UI.Notifications.NotificationKinds.Toast)))
            try
            {
                var made = new Notice { Time = n.CreationTime.LocalDateTime };
                try { made.App = Agents.Clean(n.AppInfo.DisplayInfo.DisplayName, false).Replace('\n', ' '); } catch (Exception) { }     // manche Programme nennen keinen Namen
                var content = n.Notification.Visual.GetBinding(Windows.UI.Notifications.KnownNotificationBindings.ToastGeneric);
                if (content != null)
                    foreach (var line in content.GetTextElements())
                    {
                        string text = Agents.Clean(line.Text ?? "", false).Replace('\n', ' ');
                        if (text.Length == 0) continue;
                        if (made.Title.Length == 0) made.Title = text;
                        else made.Text += (made.Text.Length > 0 ? " " : "") + text;
                    }
                if (made.App.Length + made.Title.Length > 0) list.Add(made);
            }
            catch (Exception) { }       // eine kaputte Meldung soll die anderen nicht verdecken
        return list;
    }
}

}
