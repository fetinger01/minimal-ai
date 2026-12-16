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

    /// <summary>One engine for every window. Each account gets its own storage inside it.</summary>
    public static Task<CoreWebView2Environment> Engine()
    {
        if (_engine == null)
        {
            Directory.CreateDirectory(Session.Folder);
            _engine = CoreWebView2Environment.CreateAsync(null, Path.Combine(Session.Folder, "Engine"));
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

    public static void Closed(ShellWindow window, SavedWindow saved)
    {
        Windows.Remove(window);
        if (_last == window) _last = Windows.LastOrDefault();
        // The last window to close is the one that comes back next time. A window closed while
        // others stay open is gone, the way a browser window is.
        if (Windows.Count > 0 && !Leaving)
        {
            Saved.Windows.Remove(saved);
            Saved.Save();
        }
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
