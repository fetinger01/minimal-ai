using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using Microsoft.Web.WebView2.Core;

namespace MinimalAi;

/// <summary>
/// What every window shares: the remembered session, the one web engine with its per-account
/// storage, and the list of open windows.
/// </summary>
internal static class Hub
{
    private const int MostWindows = 12;     // how many remembered windows come back at once

    public static Session Saved { get; } = Session.Load();
    public static List<ShellWindow> Windows { get; } = new();

    /// <summary>Set when Windows is signing out or shutting down: every window closes, and all should come back.</summary>
    public static bool Leaving;

    private static Task<CoreWebView2Environment>? _engine;
    private static ShellWindow? _last;

    // Windows with tabs that were closed while others stayed open, when, and whether tabs were
    // still open in them then (and not only ones closed a moment before). See Closed.
    private static readonly List<(SavedWindow Saved, DateTime At, bool Open)> _shut = new();
    private static readonly TimeSpan Together = TimeSpan.FromSeconds(10);

    /// <summary>One engine for every window. Each account gets its own storage inside it.</summary>
    public static Task<CoreWebView2Environment> Engine()
    {
        if (_engine == null)
        {
            Directory.CreateDirectory(Session.Folder);
            // As it comes, the engine sends Microsoft a report when one of its processes crashes.
            // This keeps those reports on this PC, inside the Engine folder.
            var options = new CoreWebView2EnvironmentOptions { IsCustomCrashReportingEnabled = true };
            _engine = CoreWebView2Environment.CreateAsync(null, Path.Combine(Session.Folder, "Engine"), options);
        }
        return _engine;
    }

    /// <summary>Open the windows that were open last time, or one empty window.</summary>
    public static void Start()
    {
        foreach (var a in Assistant.All) Saved.AccountsOf(a);
        if (Saved.Windows.Count > 1) Saved.Windows.RemoveAll(w => w.Tabs.Count == 0);
        if (Saved.Windows.Count > MostWindows) Saved.Windows.RemoveRange(MostWindows, Saved.Windows.Count - MostWindows);
        if (Saved.Windows.Count == 0) Saved.Windows.Add(new SavedWindow());
        foreach (var saved in Saved.Windows.ToList()) new ShellWindow(saved).Show();
    }

    public static void Opened(ShellWindow window)
    {
        Windows.Add(window);
        _last = window;
    }

    public static void Activated(ShellWindow window) => _last = window;

    /// <summary>A window has closed. "open" says whether it still had tabs open when it did.</summary>
    public static void Closed(ShellWindow window, SavedWindow saved, bool open)
    {
        Windows.Remove(window);
        if (_last == window) _last = Windows.LastOrDefault();
        if (Leaving) return;

        if (Windows.Count > 0)
        {
            // A window closed while others stay open is gone, the way a browser window is.
            Saved.Windows.Remove(saved);
            if (saved.Tabs.Count > 0) _shut.Add((saved, DateTime.UtcNow, open));
            Saved.Save();
            return;
        }

        // The last window has closed, so the app is ending, and that window comes back next time.
        // Windows closed in the moments before it were closed to quit, not to be forgotten, so
        // they come back as well. And an empty last window never takes the place of tabs: the
        // last window that closed with tabs open returns instead, however long ago that was. One
        // that was emptied tab by tab does not: those tabs were closed on purpose.
        DateTime now = DateTime.UtcNow;
        var back = _shut.Where(s => now - s.At < Together && s.Saved.Tabs.Count > 0).Select(s => s.Saved).ToList();
        if (back.Count == 0 && saved.Tabs.Count == 0)
        {
            int last = _shut.FindLastIndex(s => s.Open && s.Saved.Tabs.Count > 0);
            if (last >= 0) back.Add(_shut[last].Saved);
        }
        if (back.Count == 0) return;
        if (saved.Tabs.Count == 0) Saved.Windows.Remove(saved);
        Saved.Windows.InsertRange(0, back);
        Saved.Save();
    }

    /// <summary>An account was forgotten: no closed window brings one of its tabs back.</summary>
    public static void Forgot(Assistant assistant, int account)
    {
        foreach (var s in _shut) s.Saved.Tabs.RemoveAll(t => t.Assistant == assistant.Id && t.Account == account);
    }

    /// <summary>
    /// A new window beside an existing one. It can start with a tab pulled out of that window, at
    /// a place on the screen given in screen pixels.
    /// </summary>
    public static ShellWindow NewWindow(ShellWindow from, Tab? carried = null, Point? at = null)
    {
        Rect b = from.RestingBounds;
        var saved = new SavedWindow { Bounds = b.IsEmpty ? null : new[] { b.X + 28, b.Y + 28, b.Width, b.Height } };
        Saved.Windows.Add(saved);
        var window = new ShellWindow(saved, carried, at);
        window.Show();
        return window;
    }

    /// <summary>Called when the app is launched a second time.</summary>
    public static void ComeForward() => (_last ?? Windows.LastOrDefault())?.ComeForward();

    /// <summary>Account names changed (one was added or forgotten), so every row is drawn again.</summary>
    public static void RepaintAll()
    {
        foreach (var w in Windows.ToList()) w.Repaint();
    }
}
