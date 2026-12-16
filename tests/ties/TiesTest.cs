using System;
using System.Collections.Generic;
using System.IO;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.Wpf;

namespace MinimalAi;

/// <summary>
/// Shows what the engine's control does with a page that asks to close, and with a page that has
/// moved to another window when its first window closes: once as the control ships, once with
/// the ties cut by Ties.Cut. Exit code 0 when the cut pages behave, 1 when one does not, 3 when
/// the engine never raised the thing being tested, 2 on an error.
/// </summary>
internal static class TiesTest
{
    private static readonly List<string> Lines = new();
    private static CoreWebView2Environment? _engine;
    private static bool _failed, _unsure;

    [STAThread]
    private static int Main(string[] args)
    {
        string? report = args.Length > 0 ? args[0] : null;
        int code = 2;
        var app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };

        // Never hang: give up after three minutes.
        var patience = new DispatcherTimer { Interval = TimeSpan.FromSeconds(180) };
        patience.Tick += (_, _) => { patience.Stop(); Say("RESULT: ERROR, gave up after 180 seconds"); app.Shutdown(); };
        patience.Start();

        app.Startup += async (_, _) =>
        {
            try
            {
                await Run();
                code = _failed ? 1 : _unsure ? 3 : 0;
                Say("RESULT: " + (_failed ? "FAIL" : _unsure ? "UNSURE" : "PASS"));
            }
            catch (Exception ex)
            {
                Say("RESULT: ERROR, " + ex);
            }
            app.Shutdown();
        };
        app.Run();

        if (report != null)
        {
            try { File.WriteAllLines(report, Lines); } catch (Exception) { }
        }
        return code;
    }

    private static async Task Run()
    {
        string folder = Path.Combine(Path.GetTempPath(), "MinimalAiTiesTest-" + Guid.NewGuid().ToString("N"));
        Say("engine " + CoreWebView2Environment.GetAvailableBrowserVersionString());
        Say("control " + typeof(WebView2).Assembly.GetName().Version);
        // The same setting the app starts its engine with.
        var options = new CoreWebView2EnvironmentOptions { IsCustomCrashReportingEnabled = true };
        _engine = await Within(CoreWebView2Environment.CreateAsync(null, folder, options), "starting the engine", 60000);

        Say("1. A page asks to close (window.close in the page itself)");
        var shipped = await AsksToClose(cut: false);
        Say($"   as shipped: asked={shipped.Asked} window closing={shipped.Closing}");
        var cut = await AsksToClose(cut: true);
        Say($"   ties cut:   asked={cut.Asked} window closing={cut.Closing}");
        Judge(seen: cut.Asked, good: !cut.Closing);

        Say("2. A window opened by a page closes itself (as a finished sign-in does)");
        var shippedPopup = await OpenedPageClosesItself(cut: false);
        Say($"   as shipped: opened={shippedPopup.Opened} asked={shippedPopup.Asked} window closing={shippedPopup.Closing}");
        var cutPopup = await OpenedPageClosesItself(cut: true);
        Say($"   ties cut:   opened={cutPopup.Opened} asked={cutPopup.Asked} window closing={cutPopup.Closing}");
        Judge(seen: cutPopup.Opened && cutPopup.Asked, good: !cutPopup.Closing);

        Say("3. A page is moved to a second window, then its first window closes");
        var shippedMove = await OutlivesFirstWindow(cut: false);
        Say($"   as shipped: alive after the move={shippedMove.Moved} alive after the first window closed={shippedMove.After}");
        var cutMove = await OutlivesFirstWindow(cut: true);
        Say($"   ties cut:   alive after the move={cutMove.Moved} alive after the first window closed={cutMove.After}");
        Judge(seen: cutMove.Moved, good: cutMove.After);

        Say("4. A cut page still shuts down when it is disposed");
        bool shut = await ShutsWhenDisposed();
        Say($"   ties cut:   page gone after dispose={shut}");
        Judge(seen: true, good: shut);

        _engine = null;
        await Task.Delay(1500);
        try { Directory.Delete(folder, true); Say("engine folder removed"); }
        catch (Exception) { Say("engine folder left behind: " + folder); }
    }

    // "seen": the engine did raise what the test is about. "good": the cut page behaved.
    private static void Judge(bool seen, bool good)
    {
        if (!seen) { _unsure = true; Say("   -> UNSURE: the engine never raised it, so nothing was shown either way"); }
        else if (!good) { _failed = true; Say("   -> FAIL"); }
        else Say("   -> PASS");
    }

    // ------------------------------------------------------------------ the four checks

    private static async Task<(bool Asked, bool Closing)> AsksToClose(bool cut)
    {
        var (window, state) = MakeWindow();
        var view = await MakePage(window, cut);
        bool asked = false;
        view.CoreWebView2.WindowCloseRequested += (_, _) => asked = true;
        _ = Quietly(() => view.CoreWebView2.ExecuteScriptAsync("window.close(); 1"));
        await Until(() => asked || state.Closing, 4000);
        await Task.Delay(400);
        // Read before tidying up, which closes the window itself.
        bool closing = state.Closing;
        Tidy(window, state, view);
        return (asked, closing);
    }

    private static async Task<(bool Opened, bool Asked, bool Closing)> OpenedPageClosesItself(bool cut)
    {
        var (window, state) = MakeWindow();
        var opener = await MakePage(window, cut);
        WebView2? child = null;
        bool asked = false;
        var opened = new TaskCompletionSource<bool>();
        opener.CoreWebView2.NewWindowRequested += async (_, e) =>
        {
            // As the app does: the new window becomes a page of ours in the same window.
            var deferral = e.GetDeferral();
            try
            {
                child = new WebView2();
                ((Grid)window.Content).Children.Add(child);
                await child.EnsureCoreWebView2Async(_engine);
                if (cut) Ties.Cut(child);
                child.CoreWebView2.WindowCloseRequested += (_, _) => asked = true;
                e.NewWindow = child.CoreWebView2;
                e.Handled = true;
                opened.TrySetResult(true);
            }
            catch (Exception ex)
            {
                Say("   (could not hand over a page: " + ex.Message + ")");
                opened.TrySetResult(false);
            }
            finally
            {
                deferral.Complete();
            }
        };

        // Opened as if by a click, or the engine may refuse to open a window at all.
        const string open = "{\"expression\":\"window.w = window.open('about:blank', '_blank', 'width=300,height=200'); 1\",\"userGesture\":true}";
        _ = Quietly(() => opener.CoreWebView2.CallDevToolsProtocolMethodAsync("Runtime.evaluate", open));
        bool didOpen = await Task.WhenAny(opened.Task, Task.Delay(15000)) == opened.Task && opened.Task.Result;
        if (didOpen)
        {
            await Task.Delay(700);
            _ = Quietly(() => opener.CoreWebView2.ExecuteScriptAsync("window.w.close(); 1"));
            await Until(() => asked || state.Closing, 4000);
            await Task.Delay(400);
        }
        // Read before tidying up, which closes the window itself.
        bool closing = state.Closing;
        Tidy(window, state, child, opener);
        return (didOpen, asked, closing);
    }

    private static async Task<(bool Moved, bool After)> OutlivesFirstWindow(bool cut)
    {
        var (first, firstState) = MakeWindow();
        var view = await MakePage(first, cut);
        var (second, secondState) = MakeWindow();
        // As the app does when a tab is pulled out of its row.
        ((Grid)first.Content).Children.Remove(view);
        ((Grid)second.Content).Children.Add(view);
        await Task.Delay(700);
        bool moved = await Alive(view);
        first.Close();
        await Task.Delay(1200);
        bool after = await Alive(view);
        Tidy(second, secondState, view);
        if (!firstState.Closed) Say("   (the first window did not close)");
        return (moved, after);
    }

    private static async Task<bool> ShutsWhenDisposed()
    {
        var (window, state) = MakeWindow();
        var view = await MakePage(window, cut: true);
        bool before = await Alive(view);
        ((Grid)window.Content).Children.Remove(view);
        try { view.Dispose(); } catch (Exception ex) { Say("   (dispose threw: " + ex.Message + ")"); return false; }
        await Task.Delay(400);
        bool after = await Alive(view);
        Tidy(window, state);
        return before && !after;
    }

    // ------------------------------------------------------------------ helpers

    private sealed class Seen { public bool Closing, Closed; }

    // Far off every screen, never taking the keyboard, not on the taskbar.
    private static (Window, Seen) MakeWindow()
    {
        var seen = new Seen();
        var window = new Window
        {
            Title = "Minimal AI ties test",
            Width = 480, Height = 360, Left = -30000, Top = -30000,
            WindowStartupLocation = WindowStartupLocation.Manual,
            ShowActivated = false, ShowInTaskbar = false,
            Content = new Grid(),
        };
        window.Closing += (_, _) => seen.Closing = true;
        window.Closed += (_, _) => seen.Closed = true;
        window.Show();
        return (window, seen);
    }

    private static async Task<WebView2> MakePage(Window window, bool cut)
    {
        var view = new WebView2();
        ((Grid)window.Content).Children.Add(view);
        await Within(view.EnsureCoreWebView2Async(_engine), "starting a page", 60000);
        if (cut)
        {
            var found = Ties.Cut(view);
            if (!found.Closes || !found.Follows) Say($"   (ties found by name: closes={found.Closes} follows={found.Follows})");
        }
        var loaded = new TaskCompletionSource<bool>();
        view.CoreWebView2.NavigationCompleted += (_, e) => loaded.TrySetResult(e.IsSuccess);
        view.CoreWebView2.NavigateToString("<!doctype html><title>ties test</title><p>ties test</p>");
        await Within(loaded.Task, "loading a page", 30000);
        return view;
    }

    private static async Task<bool> Alive(WebView2 view)
    {
        try
        {
            if (view.CoreWebView2 is not { } core) return false;
            var answer = core.ExecuteScriptAsync("1+1");
            if (await Task.WhenAny(answer, Task.Delay(5000)) != answer) return false;
            return await answer == "2";
        }
        catch (Exception)
        {
            return false;
        }
    }

    private static void Tidy(Window window, Seen state, params WebView2?[] views)
    {
        foreach (var view in views)
        {
            if (view == null) continue;
            try { view.Dispose(); } catch (Exception) { }
        }
        try { if (!state.Closed) window.Close(); } catch (Exception) { }
    }

    private static async Task Quietly(Func<Task> work)
    {
        try { await work(); } catch (Exception) { }
    }

    private static async Task Until(Func<bool> done, int milliseconds)
    {
        var end = DateTime.UtcNow.AddMilliseconds(milliseconds);
        while (!done() && DateTime.UtcNow < end) await Task.Delay(50);
    }

    private static async Task<T> Within<T>(Task<T> task, string what, int milliseconds)
    {
        if (await Task.WhenAny(task, Task.Delay(milliseconds)) != task) throw new TimeoutException("timed out " + what);
        return await task;
    }

    private static async Task Within(Task task, string what, int milliseconds)
    {
        if (await Task.WhenAny(task, Task.Delay(milliseconds)) != task) throw new TimeoutException("timed out " + what);
        await task;
    }

    private static void Say(string line)
    {
        Lines.Add(line);
        Console.WriteLine(line);
    }
}
