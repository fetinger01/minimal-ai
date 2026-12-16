using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.Wpf;
using Microsoft.Win32;

namespace MinimalAi;

/// <summary>One open tab: an assistant, the account it is signed in to, and its page.</summary>
internal sealed class Tab
{
    public Tab(Assistant assistant, int account) { Assistant = assistant; Account = account; }

    public Assistant Assistant { get; }
    public int Account { get; }
    public string? Url;
    public string Title = "";
    public bool Opened;        // opened by a page (a sign-in window, a link), not by the person
    public bool Unlisted;      // never shown; exists only to reach an account's storage
    public WebView2? View;
    public Task? Ready;
    public DateTime Revived;
    public ShellWindow? Owner;  // the window whose row shows this tab; it changes when the tab is pulled out
}

/// <summary>
/// One window: no title bar, one row of tabs with five small buttons at its end, and under it
/// the assistant's own page, drawn by the web engine that ships inside Windows. There can be
/// several windows; a tab pulled out of the row becomes a new one.
///
/// Each tab is an assistant plus an account. Every account has its own storage for cookies and
/// sign-ins inside the engine (a WebView2 profile), so two accounts of the same assistant stay
/// signed in side by side. The app never reads, copies or sends what is in that storage, and it
/// never touches the page: no scripts go in, and all it takes from a page is what a browser
/// shows on a tab: its title and its address.
/// </summary>
internal sealed class ShellWindow : Window
{
    private const double EdgeBand = 5;      // top strip that resizes the window
    private const double CornerBand = 12;

    private static readonly Color Clay = Color.FromRgb(0xE4, 0x67, 0x4A);   // the block in the Minimal Software mark

    private readonly SavedWindow _mine;     // this window's entry in the remembered session
    private readonly List<Tab> _tabs = new();
    private readonly TabRow _row = new();
    private readonly Grid _stage = new();
    private readonly Chooser _chooser = new();
    private readonly Popup _drop;
    private readonly DispatcherTimer _rememberSoon;

    // Tabs closed a moment ago, oldest first, each with the place it had in the row. See Remember.
    private readonly List<(SavedTab Tab, int Place, DateTime At)> _justShut = new();
    private static readonly TimeSpan Together = TimeSpan.FromSeconds(10);

    private readonly Point? _placeAt;       // where a window made from a pulled-out tab starts, in screen pixels
    private bool _follow;                   // such a window then follows the mouse until the button is let go
    private IntPtr _hwnd;
    private int _current = -1;
    private bool _started;
    private bool _dark;
    private System.Drawing.Color _pageGround = System.Drawing.Color.White;

    // While a tab is being added, a small list of every assistant and account hangs under the plus.
    private bool _choosing;
    private List<(Assistant Assistant, int Account)> _choices = new();
    private int _marked;
    private int _armed = -1;                // the account a first Delete, or a first click on its cross, has armed
    private int _wheel;                     // wheel movement over the row, saved up until it makes one notch
    private IntPtr _menu;                   // the window menu, which carries "Always on top"

    public ShellWindow(SavedWindow mine, Tab? carried = null, Point? at = null)
    {
        _mine = mine;
        _placeAt = at;
        _follow = at != null;
        Title = "Minimal AI";
        UseLayoutRounding = true;
        SnapsToDevicePixels = true;
        MinWidth = 360;
        MinHeight = 240;
        PlaceWindow();

        var dock = new DockPanel { LastChildFill = true };
        DockPanel.SetDock(_row, Dock.Top);
        dock.Children.Add(_row);
        dock.Children.Add(_stage);
        Content = dock;
        ApplyColors();
        if (carried != null) Adopt(carried, 0);

        // The list is its own small window, so it can hang over the page and be see-through.
        _drop = new Popup
        {
            Child = _chooser,
            PlacementTarget = _row,
            Placement = PlacementMode.Relative,
            AllowsTransparency = true,
            StaysOpen = true,
            Focusable = false,
            PopupAnimation = PopupAnimation.None,
        };
        _drop.Opened += (_, _) =>
            _chooser.Dress((PresentationSource.FromVisual(_chooser) as HwndSource)?.Handle ?? IntPtr.Zero);

        _row.TabChosen += i => { StopChoosing(); Bring(i); };
        _row.TabDismissed += i => { if (i >= 0 && i < _tabs.Count) Shut(_tabs[i]); };
        _row.TabPulled += PullOut;
        _row.AddAsked += () => { if (_choosing) StopChoosing(); else Choose(); };
        _row.ReloadAsked += Reload;
        _row.OnTopAsked += () => SetOnTop(!Topmost);
        _row.UsageAsked += ShowUsage;
        _row.WindowAsked += () => Later(() => Hub.NewWindow(this));
        _row.CloseAsked += () => Later(Close);
        _chooser.Pointed += Mark;
        _chooser.Picked += Open;
        _chooser.MarkPicked += OnMark;

        // The list goes away when attention does: a click in the page, another app, a moved window.
        _row.LostKeyboardFocus += (_, _) => Later(() => { if (_choosing && !_row.IsKeyboardFocused) StopChoosing(false); });
        Deactivated += (_, _) => { StopChoosing(false); _row.HideHint(); };
        LocationChanged += (_, _) => { StopChoosing(false); _row.HideHint(); };
        SizeChanged += (_, _) => { StopChoosing(false); _row.HideHint(); };

        _rememberSoon = new DispatcherTimer { Interval = TimeSpan.FromSeconds(2) };
        _rememberSoon.Tick += (_, _) => { _rememberSoon.Stop(); Remember(); };

        PreviewKeyDown += OnKey;
        Loaded += async (_, _) => await Begin();
        ContentRendered += (_, _) => Follow();
        Closing += (_, _) => Remember(closing: true);
        Closed += (_, _) => Leave();
        Activated += (_, _) => { Hub.Activated(this); if (IsDark() != _dark) ApplyColors(); };
        Hub.Opened(this);
    }

    // ------------------------------------------------------------------ start and finish

    private void PlaceWindow()
    {
        var b = _mine.Bounds;
        var desktop = new Rect(SystemParameters.VirtualScreenLeft, SystemParameters.VirtualScreenTop,
                               SystemParameters.VirtualScreenWidth, SystemParameters.VirtualScreenHeight);
        if (b is { Length: 4 } && b.All(double.IsFinite) && b[2] >= MinWidth && b[3] >= MinHeight &&
            desktop.IntersectsWith(new Rect(b[0], b[1], b[2], b[3])))
        {
            WindowStartupLocation = WindowStartupLocation.Manual;
            Left = b[0]; Top = b[1]; Width = b[2]; Height = b[3];
        }
        else
        {
            var work = SystemParameters.WorkArea;
            Width = Math.Min(1180, work.Width * 0.9);
            Height = Math.Min(860, work.Height * 0.9);
            WindowStartupLocation = WindowStartupLocation.CenterScreen;
        }
        if (_mine.Maximized) WindowState = WindowState.Maximized;
    }

    /// <summary>Where the window is, or would be if it were not maximized or minimized. Empty when unknown.</summary>
    public Rect RestingBounds
    {
        get
        {
            Rect b = WindowState == WindowState.Normal ? new Rect(Left, Top, Math.Max(0, Width), Math.Max(0, Height)) : RestoreBounds;
            bool known = !b.IsEmpty && double.IsFinite(b.X) && double.IsFinite(b.Y) &&
                         double.IsFinite(b.Width) && double.IsFinite(b.Height) && b.Width > 0 && b.Height > 0;
            return known ? b : Rect.Empty;
        }
    }

    private async Task Begin()
    {
        try
        {
            await Hub.Engine();
        }
        catch (WebView2RuntimeNotFoundException)
        {
            // Every remembered window gets here; one of them says so, the rest close quietly.
            // Nothing was shown, so no remembered window is forgotten.
            if (Hub.Leaving) { Close(); return; }
            Hub.Leaving = true;
            // Microsoft's page for people who need the engine. It opens in the PC's own browser,
            // and only on a yes.
            const string page = "https://developer.microsoft.com/microsoft-edge/webview2/consumer/";
            var answer = MessageBox.Show(this,
                "Minimal AI shows each assistant with the web engine built into Windows " +
                "(Microsoft Edge WebView2 Runtime), and this PC does not have it yet.\n\n" +
                "It is part of Windows 11 and already on most Windows 10 PCs. " +
                "Microsoft offers it at\n" + page + "\n\n" +
                "Open that page now? Once it is installed, open Minimal AI again.",
                "Minimal AI", MessageBoxButton.YesNo);
            if (answer == MessageBoxResult.Yes)
            {
                try
                {
                    System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(page) { UseShellExecute = true });
                }
                catch (Exception) { }
            }
            Close();
            return;
        }
        catch (Exception ex)
        {
            if (Hub.Leaving) { Close(); return; }
            Hub.Leaving = true;
            MessageBox.Show(this, "Minimal AI could not start the web engine.\n\n" + ex.Message, "Minimal AI");
            Close();
            return;
        }

        foreach (var saved in _mine.Tabs)
        {
            var a = Assistant.Find(saved.Assistant);
            if (a == null || !Hub.Saved.AccountsOf(a).Contains(saved.Account)) continue;
            _tabs.Add(new Tab(a, saved.Account) { Url = saved.Url, Owner = this });
        }
        _started = true;

        if (_tabs.Count == 0) Choose();
        else Bring(Math.Clamp(_mine.Selected, 0, _tabs.Count - 1));
    }

    private void RememberSoon()
    {
        _rememberSoon.Stop();
        _rememberSoon.Start();
    }

    private void Remember(bool closing = false)
    {
        if (!_started) return;

        Rect b = RestingBounds;
        if (!b.IsEmpty) _mine.Bounds = new[] { b.X, b.Y, b.Width, b.Height };
        _mine.Maximized = WindowState == WindowState.Maximized;
        _mine.OnTop = Topmost;

        // A page that an assistant opened is only worth reopening if it is one of that assistant's own.
        var kept = _tabs.Where(Worth).ToList();
        var saved = kept.Select(Saved).ToList();
        // A window closed right after its last tabs comes back with them: they were closed to
        // quit, not to be forgotten. Each goes back to the place it had, newest closed first.
        if (closing && saved.Count == 0 && _justShut.Count > 0 && DateTime.UtcNow - _justShut[^1].At < Together)
        {
            for (int i = _justShut.Count - 1; i >= 0; i--)
                saved.Insert(Math.Clamp(_justShut[i].Place, 0, saved.Count), _justShut[i].Tab);
        }
        _mine.Tabs = saved;
        _mine.Selected = Math.Max(0, kept.IndexOf(Current!));
        Hub.Saved.Save();
    }

    private static bool Worth(Tab t) => !t.Unlisted && (!t.Opened || t.Assistant.Owns(t.Url));

    private static SavedTab Saved(Tab t) => new()
    {
        Assistant = t.Assistant.Id,
        Account = t.Account,
        Url = t.Assistant.Owns(t.Url) ? t.Url : null,
    };

    // The window has closed: let go of its pages and tell the others.
    private void Leave()
    {
        _rememberSoon.Stop();
        HideList();
        _row.HideHint();
        bool open = _tabs.Any(Worth);
        foreach (var t in _tabs.ToList()) Discard(t);
        _tabs.Clear();
        _current = -1;
        Hub.Closed(this, _mine, open);
    }

    /// <summary>Bring this window to the front.</summary>
    public void ComeForward()
    {
        if (WindowState == WindowState.Minimized) WindowState = WindowState.Normal;
        Activate();
        if (_hwnd != IntPtr.Zero) SetForegroundWindow(_hwnd);
    }

    // ------------------------------------------------------------------ tabs

    private Tab? Current => _current >= 0 && _current < _tabs.Count ? _tabs[_current] : null;

    private void Bring(int index)
    {
        if (index < 0 || index >= _tabs.Count) return;
        _current = index;
        var tab = _tabs[index];
        _ = Prepare(tab);
        foreach (var t in _tabs)
            if (t.View != null) t.View.Visibility = t == tab ? Visibility.Visible : Visibility.Collapsed;
        if (!_choosing) tab.View?.Focus();
        Paint();
        RememberSoon();
    }

    private void Step(int by)
    {
        if (_tabs.Count == 0) return;
        Bring(((_current + by) % _tabs.Count + _tabs.Count) % _tabs.Count);
    }

    // A tab's page is only created the first time the tab is looked at, so a long row of
    // remembered tabs costs nothing until each one is opened.
    private Task Prepare(Tab tab) => tab.Ready ??= Build(tab);

    private async Task Build(Tab tab)
    {
        var view = new WebView2 { DefaultBackgroundColor = _pageGround };
        tab.View = view;
        if (tab.Unlisted) { view.Width = 0; view.Height = 0; }
        else view.Visibility = tab == Current ? Visibility.Visible : Visibility.Collapsed;
        // The tab may be pulled into another window later, so everything it reports goes to
        // whichever window owns it at that moment.
        view.KeyDown += (sender, e) => tab.Owner?.OnKey(sender, e);
        _stage.Children.Add(view);

        try
        {
            var engine = await Hub.Engine();
            var options = engine.CreateCoreWebView2ControllerOptions();
            options.ProfileName = tab.Assistant.ProfileName(tab.Account);
            await view.EnsureCoreWebView2Async(engine, options);
        }
        catch (Exception)
        {
            return;     // closed while it was starting, or the engine refused; the tab stays blank
        }
        if (tab.View != view) return;

        // From here on the app decides what closes: see Ties.
        Ties.Cut(view);
        var core = view.CoreWebView2;
        core.DocumentTitleChanged += (_, _) => { tab.Title = core.DocumentTitle ?? ""; tab.Owner?.Paint(); };
        core.SourceChanged += (_, _) => { tab.Url = core.Source; tab.Owner?.RememberSoon(); };
        core.NewWindowRequested += (_, e) => tab.Owner?.OnNewWindow(tab, e);
        core.WindowCloseRequested += (_, _) => view.Dispatcher.BeginInvoke(() => tab.Owner?.Shut(tab));
        core.ProcessFailed += (_, e) =>
        {
            // A page that crashed is loaded again, but not in a loop.
            if (e.ProcessFailedKind != CoreWebView2ProcessFailedKind.RenderProcessExited) return;
            if (DateTime.UtcNow - tab.Revived < TimeSpan.FromSeconds(30)) return;
            tab.Revived = DateTime.UtcNow;
            view.Dispatcher.BeginInvoke(() => { try { core.Reload(); } catch (Exception) { } });
        };

        if (!tab.Opened) core.Navigate(tab.Assistant.Owns(tab.Url) ? tab.Url! : tab.Assistant.Home);
        // The page did not exist when the tab was first shown, so hand it the keyboard again now.
        var owner = tab.Owner;
        if (owner != null && tab == owner.Current && !owner._choosing) { owner._row.Focus(); view.Focus(); }
    }

    // Sign-in windows and links that ask for a new window become a tab on the same account.
    // Handing the engine our own page keeps the link between the two that sign-in flows rely on.
    private async void OnNewWindow(Tab parent, CoreWebView2NewWindowRequestedEventArgs e)
    {
        var deferral = e.GetDeferral();
        Tab? child = null;
        try
        {
            child = new Tab(parent.Assistant, parent.Account) { Opened = true, Owner = this };
            _tabs.Insert(_tabs.IndexOf(parent) + 1, child);
            HideList();
            Bring(_tabs.IndexOf(child));
            await Prepare(child);
            if (child.View?.CoreWebView2 is { } core)
            {
                e.NewWindow = core;
                e.Handled = true;
            }
            else
            {
                Shut(child);
            }
        }
        catch (Exception)
        {
            if (child != null) Shut(child);
        }
        finally
        {
            deferral.Complete();
        }
    }

    private void Shut(Tab tab)
    {
        int index = _tabs.IndexOf(tab);
        if (index < 0) return;
        // Kept for a moment, in case the window is closed next. A pause ends the run.
        DateTime now = DateTime.UtcNow;
        if (_justShut.Count > 0 && now - _justShut[^1].At > Together) _justShut.Clear();
        if (Worth(tab)) _justShut.Add((Saved(tab), index, now));
        // The page in front holds the keyboard. Take it back before the page goes, or the
        // keyboard can go with it and the window stops hearing keys until it is clicked.
        if (index == _current && IsActive) TakeKeys();
        _tabs.RemoveAt(index);
        Discard(tab);

        if (_tabs.Count == 0)
        {
            _current = -1;
            // An emptied window closes, unless it is the only one: then it offers the list again.
            // (Not while another program is in front, when the last page closed itself: the list
            // would open over that program.)
            if (Hub.Windows.Count > 1) { Paint(); Later(Close); }
            else if (IsActive) { Choose(); TakeKeysSoon(); }
            else Paint();
        }
        else if (index < _current) { _current--; Paint(); }
        else if (index == _current) Bring(Math.Min(index, _tabs.Count - 1));
        else Paint();
        RememberSoon();
    }

    // Give the keyboard to the row, which hears every shortcut.
    private void TakeKeys()
    {
        if (_hwnd != IntPtr.Zero) SetFocus(_hwnd);
        _row.Focus();
    }

    // The engine lets go of a closed page a moment after it is asked to. Once it has, make sure
    // an empty window still holds the keyboard, as long as it is the window in use.
    private void TakeKeysSoon()
    {
        var soon = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(250) };
        soon.Tick += (_, _) =>
        {
            soon.Stop();
            if (IsActive && _tabs.Count == 0) TakeKeys();
        };
        soon.Start();
    }

    private void Discard(Tab tab)
    {
        if (tab.View is not { } view) return;
        tab.View = null;
        _stage.Children.Remove(view);
        try { view.Dispose(); } catch (Exception) { }
    }

    // ------------------------------------------------------------------ windows

    // Take in a tab that another window let go of, page and all.
    private void Adopt(Tab tab, int index)
    {
        tab.Owner = this;
        _tabs.Insert(Math.Clamp(index, 0, _tabs.Count), tab);
        if (tab.View is { } view && view.Parent == null) _stage.Children.Add(view);
    }

    // A tab was dragged out of the row. It becomes a window of its own, under the pointer, and
    // keeps its page as it is: nothing reloads.
    private void PullOut(int index)
    {
        if (index < 0 || index >= _tabs.Count) return;
        if (_tabs.Count < 2)
        {
            // The only tab: pulling it moves the whole window.
            try { if (Mouse.LeftButton == MouseButtonState.Pressed) DragMove(); } catch (InvalidOperationException) { }
            return;
        }
        if (!GetCursorPos(out POINT pointer)) return;

        StopChoosing(false);
        var tab = _tabs[index];
        _tabs.RemoveAt(index);
        if (tab.View is { } view) _stage.Children.Remove(view);
        tab.Owner = null;
        if (index < _current) _current--;
        else if (index == _current) _current = Math.Min(index, _tabs.Count - 1);
        Bring(_current);

        // Put the new window's row under the pointer, roughly where the tab's name will be.
        double scale = VisualTreeHelper.GetDpi(this).DpiScaleX;
        try
        {
            Hub.NewWindow(this, tab, new Point(pointer.X - 90 * scale, pointer.Y - TabRow.RowHeight / 2 * scale));
        }
        catch (Exception)
        {
            // No new window after all: the tab goes back where it was.
            if (tab.Owner == null)
            {
                Adopt(tab, index);
                Bring(_tabs.IndexOf(tab));
            }
        }
    }

    // A window made from a pulled-out tab goes on following the mouse until the button is let go.
    private void Follow()
    {
        if (!_follow) return;
        _follow = false;
        try { if (Mouse.LeftButton == MouseButtonState.Pressed) DragMove(); } catch (InvalidOperationException) { }
    }

    private void Reload()
    {
        try { Current?.View?.CoreWebView2?.Reload(); } catch (Exception) { }
    }

    // The usage button opens the assistant's own usage page, signed in as the current tab's account.
    private void ShowUsage()
    {
        var here = Current;
        if (here?.Assistant.Usage is not { } address) return;

        int open = _tabs.FindIndex(t => t.Assistant == here.Assistant && t.Account == here.Account &&
                                        t.Url != null && t.Url.StartsWith(address, StringComparison.OrdinalIgnoreCase));
        if (open >= 0)
        {
            StopChoosing(false);
            Bring(open);
            Reload();           // the page does not refresh its numbers by itself
            return;
        }
        var tab = new Tab(here.Assistant, here.Account) { Url = address, Owner = this };
        _tabs.Insert(_current + 1, tab);
        HideList();
        Bring(_current + 1);
    }

    /// <summary>Close every tab on one account, because the account is being forgotten in another window.</summary>
    public void ShutAccount(Assistant assistant, int account)
    {
        foreach (var t in _tabs.Where(t => t.Assistant == assistant && t.Account == account).ToList()) Shut(t);
        DropFromRun(assistant, account);
    }

    // A forgotten account's tabs are not kept for a comeback.
    private void DropFromRun(Assistant assistant, int account) =>
        _justShut.RemoveAll(s => s.Tab.Assistant == assistant.Id && s.Tab.Account == account);

    /// <summary>Draw the row again, after something outside this window changed what it should say.</summary>
    public void Repaint() => Paint();

    // ------------------------------------------------------------------ adding a tab, and accounts

    private void Choose()
    {
        _choices = new List<(Assistant, int)>();
        foreach (var a in Assistant.All)
            foreach (int account in Hub.Saved.AccountsOf(a)) _choices.Add((a, account));

        var here = Current;
        _marked = here == null ? 0 : Math.Max(0, _choices.IndexOf((here.Assistant, here.Account)));
        _armed = -1;
        _choosing = true;
        Paint();
        _drop.HorizontalOffset = Math.Max(6, Math.Min(_row.PlusLeft, _row.ActualWidth - Chooser.BoxWidth - 6));
        _drop.VerticalOffset = TabRow.RowHeight + 3;
        _drop.IsOpen = true;
        // Take the keyboard back from the page, so the number keys reach the list and not the chat box.
        TakeKeys();
    }

    private void StopChoosing(bool returnKeyboard = true)
    {
        if (!_choosing) return;
        HideList();
        Paint();
        if (returnKeyboard) Current?.View?.Focus();
    }

    private void HideList()
    {
        _choosing = false;
        _armed = -1;
        _drop.IsOpen = false;
    }

    private bool IsExtra((Assistant Assistant, int Account) choice) =>
        Hub.Saved.AccountsOf(choice.Assistant).IndexOf(choice.Account) > 0;

    // The tiny mark at the end of a line: a plus adds an account, a cross forgets an extra one.
    private void OnMark(int choice)
    {
        if (choice < 0 || choice >= _choices.Count) return;
        if (!IsExtra(_choices[choice])) { Open(choice, true); return; }
        if (_armed == choice) { Forget(choice); return; }
        _marked = choice;
        _armed = choice;
        Paint();
    }

    private void Mark(int choice)
    {
        if (_choices.Count == 0) return;
        _marked = (choice % _choices.Count + _choices.Count) % _choices.Count;
        _armed = -1;
        Paint();
    }

    /// <summary>Open a tab on one of the listed accounts, or on a new account of that assistant.</summary>
    private void Open(int choice, bool newAccount)
    {
        if (choice < 0 || choice >= _choices.Count) return;
        var (assistant, account) = _choices[choice];
        if (newAccount) account = Hub.Saved.AddAccount(assistant);

        var tab = new Tab(assistant, account) { Owner = this };
        _tabs.Insert(_current + 1, tab);
        HideList();
        Bring(_current + 1);
        if (newAccount) Hub.RepaintAll();
    }

    private void OpenAnotherAccountHere()
    {
        var here = Current;
        if (here == null) { Choose(); return; }
        var tab = new Tab(here.Assistant, Hub.Saved.AddAccount(here.Assistant)) { Owner = this };
        _tabs.Insert(_current + 1, tab);
        HideList();
        Bring(_current + 1);
        Hub.RepaintAll();
    }

    /// <summary>Sign an account out of this app for good: close its tabs and delete its storage.</summary>
    private async void Forget(int choice)
    {
        if (choice < 0 || choice >= _choices.Count) return;
        var (assistant, account) = _choices[choice];
        foreach (var other in Hub.Windows.Where(w => w != this).ToList()) other.ShutAccount(assistant, account);
        var mine = _tabs.Where(t => t.Assistant == assistant && t.Account == account).ToList();
        var keep = Current;

        // The engine deletes an account's storage only through a live page on that account.
        var holder = mine.FirstOrDefault(t => t.View?.CoreWebView2 != null)
                     ?? new Tab(assistant, account) { Opened = true, Unlisted = true };
        try
        {
            await Prepare(holder);
            if (holder.View?.CoreWebView2?.Profile is { } storage)
            {
                try { storage.Delete(); }
                catch (Exception) { await storage.ClearBrowsingDataAsync(); }   // older engines: empty it instead
            }
        }
        catch (Exception) { }

        foreach (var t in mine) { _tabs.Remove(t); Discard(t); }
        Discard(holder);
        Hub.Saved.RemoveAccount(assistant, account);
        DropFromRun(assistant, account);
        Hub.Forgot(assistant, account);

        _current = keep != null && _tabs.Contains(keep) ? _tabs.IndexOf(keep) : Math.Min(_current, _tabs.Count - 1);
        if (_current >= 0) Bring(_current);
        Remember();
        Hub.RepaintAll();
        Choose();
    }

    private string NameOf(Assistant a, int account)
    {
        int place = Hub.Saved.AccountsOf(a).IndexOf(account);
        return place <= 0 ? a.Name : a.Name + " " + (place + 1);
    }

    private string LabelOf(Tab tab)
    {
        string name = NameOf(tab.Assistant, tab.Account);
        string title = Bare(tab.Title, tab.Assistant.Name);
        return title.Length > 0 ? name + "  \u00B7  " + title : name;
    }

    private static readonly string[] Joins = { " - ", " \u2013 ", " \u2014 ", " | ", " \u00B7 ", ": " };

    /// <summary>The page's title without the assistant's own name at either end, which the tab already says.</summary>
    private static string Bare(string title, string name)
    {
        title = title.Trim();
        foreach (string join in Joins)
        {
            if (title.EndsWith(join + name, StringComparison.OrdinalIgnoreCase))
                title = title[..^(join.Length + name.Length)];
            if (title.StartsWith(name + join, StringComparison.OrdinalIgnoreCase))
                title = title[(name.Length + join.Length)..];
        }
        title = title.Trim();
        return title.Equals(name, StringComparison.OrdinalIgnoreCase) ? "" : title;
    }

    private void Paint()
    {
        _row.ShowTabs(_tabs.Select(LabelOf).ToList(), _current);
        var here = Current;
        _row.ShowState(Topmost, here != null, here?.Assistant.Usage != null, here?.Assistant.UsageNote ?? "Usage");
        if (_choosing)
            _chooser.Show(_choices.Select(c => new Choice(NameOf(c.Assistant, c.Account), IsExtra(c), Marks.Of(c.Assistant.Id), Marks.TintOf(c.Assistant.Id))).ToList(), _marked, _armed);
    }

    // ------------------------------------------------------------------ keys

    // Keys arrive here two ways: from the window when the row has the keyboard, and from the page
    // when it does (the engine hands over shortcut keys before the page sees them).
    private void OnKey(object sender, KeyEventArgs e)
    {
        Key key = e.Key == Key.System ? e.SystemKey : e.Key;
        if (Handle(key, Keyboard.Modifiers, e.IsRepeat)) e.Handled = true;
    }

    // "repeat" is true while a key is being held down: nothing that closes or forgets repeats.
    private bool Handle(Key key, ModifierKeys held, bool repeat)
    {
        bool ctrl = (held & ModifierKeys.Control) != 0;
        bool shift = (held & ModifierKeys.Shift) != 0;
        bool alt = (held & ModifierKeys.Alt) != 0;

        if (alt && !ctrl && key == Key.Space) { Later(ShowWindowMenu); return true; }

        if (_choosing)
        {
            if (ctrl && !alt && key == Key.T) { Later(() => StopChoosing()); return true; }
            if (ctrl || alt) return false;

            int number = DigitOf(key);
            if (number >= 1)
            {
                if (number <= _choices.Count) Later(() => Open(number - 1, shift));
                return true;
            }
            switch (key)
            {
                case Key.Up: Mark(_marked - 1); return true;
                case Key.Down: Mark(_marked + 1); return true;
                case Key.Tab: Mark(_marked + (shift ? -1 : 1)); return true;
                case Key.Enter: { int c = _marked; Later(() => Open(c, shift)); return true; }
                case Key.Escape: Later(() => StopChoosing()); return true;
                case Key.Delete:
                    // As with the cross: only an extra account can be forgotten.
                    if (repeat || _marked < 0 || _marked >= _choices.Count || !IsExtra(_choices[_marked])) return true;
                    if (_armed == _marked) { int c = _marked; Later(() => Forget(c)); }
                    else { _armed = _marked; Paint(); }
                    return true;
            }
            return false;
        }

        if (!ctrl || alt) return false;
        switch (key)
        {
            case Key.T:
                if (shift) Later(OpenAnotherAccountHere); else Later(Choose);
                return true;
            case Key.N:
                if (shift) return false;
                Later(() => Hub.NewWindow(this));
                return true;
            case Key.W:
            case Key.F4:
                if (!repeat && Current is { } tab) Later(() => Shut(tab));
                return true;
            case Key.Tab:
                Later(() => Step(shift ? -1 : 1));
                return true;
            case Key.PageDown:
                Later(() => Step(1));
                return true;
            case Key.PageUp:
                Later(() => Step(-1));
                return true;
        }
        int place = DigitOf(key);
        if (place >= 1 && !shift)
        {
            Later(() => Bring(place == 9 ? _tabs.Count - 1 : place - 1));
            return true;
        }
        return false;
    }

    private static int DigitOf(Key key)
    {
        if (key >= Key.D1 && key <= Key.D9) return key - Key.D0;
        if (key >= Key.NumPad1 && key <= Key.NumPad9) return key - Key.NumPad0;
        return 0;
    }

    // Anything that closes or creates a page waits until the key that asked for it has returned.
    private void Later(Action action) => Dispatcher.BeginInvoke(action);

    // ------------------------------------------------------------------ colours

    private static bool IsDark()
    {
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize");
            return key?.GetValue("AppsUseLightTheme") is int light && light == 0;
        }
        catch (Exception) { return false; }
    }

    // The row follows the Windows light or dark setting. Nothing else here has a colour.
    private void ApplyColors()
    {
        _dark = IsDark();
        Color ground = _dark ? Color.FromRgb(0x1B, 0x1B, 0x1B) : Color.FromRgb(0xF4, 0xF4, 0xF4);
        Color quiet = _dark ? Color.FromRgb(0x7A, 0x7A, 0x7A) : Color.FromRgb(0x8A, 0x8A, 0x8A);
        Color plain = _dark ? Color.FromRgb(0xA8, 0xA8, 0xA8) : Color.FromRgb(0x5C, 0x5C, 0x5C);
        Color strong = _dark ? Color.FromRgb(0xF2, 0xF2, 0xF2) : Color.FromRgb(0x11, 0x11, 0x11);

        var brush = new SolidColorBrush(ground);
        brush.Freeze();
        Background = brush;
        _pageGround = System.Drawing.Color.FromArgb(255, ground.R, ground.G, ground.B);
        Color edge = _dark ? Color.FromRgb(0x40, 0x40, 0x40) : Color.FromRgb(0xBE, 0xBE, 0xBE);
        _row.SetColors(ground, quiet, plain, strong, Clay, Frost.RoundsCorners ? null : edge);
        _chooser.SetColors(ground, quiet, plain, strong);
        ApplyFrameTheme();
    }

    private void ApplyFrameTheme()
    {
        if (_hwnd == IntPtr.Zero) return;
        int dark = _dark ? 1 : 0;
        DwmSetWindowAttribute(_hwnd, DWMWA_USE_IMMERSIVE_DARK_MODE, ref dark, sizeof(int));
        // The one hard line: the window's own edge, a single pixel all the way round (Windows 11 draws it).
        int edge = _dark ? 0x00404040 : 0x00BEBEBE;
        DwmSetWindowAttribute(_hwnd, DWMWA_BORDER_COLOR, ref edge, sizeof(int));
    }

    // ------------------------------------------------------------------ the window frame

    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        _hwnd = new WindowInteropHelper(this).Handle;
        HwndSource.FromHwnd(_hwnd)?.AddHook(Hook);
        // Ask Windows to lay the frame out again now that the hook below is listening.
        SetWindowPos(_hwnd, IntPtr.Zero, 0, 0, 0, 0,
            SWP_NOMOVE | SWP_NOSIZE | SWP_NOZORDER | SWP_NOACTIVATE | SWP_FRAMECHANGED);
        if (_placeAt is { } at)
            SetWindowPos(_hwnd, IntPtr.Zero, (int)Math.Round(at.X), (int)Math.Round(at.Y), 0, 0,
                SWP_NOSIZE | SWP_NOZORDER | SWP_NOACTIVATE);
        ApplyFrameTheme();

        // One addition to the window's own menu (right-click the row, or Alt+Space).
        _menu = GetSystemMenu(_hwnd, false);
        if (_menu != IntPtr.Zero)
        {
            AppendMenu(_menu, MF_SEPARATOR, UIntPtr.Zero, null);
            AppendMenu(_menu, MF_STRING, (UIntPtr)IdOnTop, "Always on &top");
        }
        if (_mine.OnTop) SetOnTop(true);
    }

    private void SetOnTop(bool on)
    {
        Topmost = on;
        if (_menu != IntPtr.Zero) CheckMenuItem(_menu, IdOnTop, on ? MF_CHECKED : MF_UNCHECKED);
        Paint();
        RememberSoon();
    }

    // Where a mouse message happened, measured from the row's top-left corner. False when it was not over the row.
    private bool OverRow(IntPtr lParam, out Point p)
    {
        long packed = lParam.ToInt64();
        p = default;
        try { p = _row.PointFromScreen(new Point((short)(packed & 0xFFFF), (short)((packed >> 16) & 0xFFFF))); }
        catch (InvalidOperationException) { return false; }
        return p.X >= 0 && p.Y >= 0 && p.X < _row.ActualWidth && p.Y < _row.ActualHeight;
    }

    private IntPtr Hook(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        if (msg == WM_NCCALCSIZE && wParam != IntPtr.Zero)
        {
            // The frame is the native one: Windows keeps its own border, shadow, rounded corners,
            // snapping and its invisible resize edges at the left, right and bottom. Only the title
            // bar goes: after Windows has laid the frame out, the top of the content is moved back
            // up to the top of the window. (lParam starts with a RECT; its top is the second int.)
            int top = Marshal.ReadInt32(lParam, 4);
            DefWindowProc(hwnd, msg, wParam, lParam);
            if (IsZoomed(hwnd))
            {
                // A maximized window hangs over the screen edge by the frame's thickness.
                uint dpi = GetDpiForWindow(hwnd);
                top += GetSystemMetricsForDpi(SM_CYSIZEFRAME, dpi) + GetSystemMetricsForDpi(SM_CXPADDEDBORDER, dpi);
            }
            Marshal.WriteInt32(lParam, 4, top);
            handled = true;
            return IntPtr.Zero;
        }

        if (msg == WM_MOUSEWHEEL && OverRow(lParam, out _))
        {
            // The wheel over the row walks through the tabs.
            _wheel += (short)((wParam.ToInt64() >> 16) & 0xFFFF);
            int notches = _wheel / 120;
            if (notches != 0)
            {
                _wheel -= notches * 120;
                Later(() => Step(-notches));
            }
            handled = true;
            return IntPtr.Zero;
        }

        if (msg == WM_SYSCOMMAND && (wParam.ToInt64() & 0xFFFF) == IdOnTop)
        {
            Later(() => SetOnTop(!Topmost));
            handled = true;
            return IntPtr.Zero;
        }

        if (msg == WM_NCHITTEST)
        {
            // The row stands in for the missing title bar: its top strip resizes, its empty parts
            // move the window, double-click to maximize, right-click for the window menu.
            if (!OverRow(lParam, out Point p)) return IntPtr.Zero;
            double width = _row.ActualWidth;

            if (WindowState == WindowState.Normal && p.Y < EdgeBand)
            {
                handled = true;
                if (p.X < CornerBand) return (IntPtr)HTTOPLEFT;
                if (p.X >= width - CornerBand) return (IntPtr)HTTOPRIGHT;
                return (IntPtr)HTTOP;
            }
            if (!_row.IsOverControl(p))
            {
                handled = true;
                return (IntPtr)HTCAPTION;
            }
        }
        return IntPtr.Zero;
    }

    // Alt+Space, for the window menu (move, size, minimize, maximize, close) from the keyboard.
    private void ShowWindowMenu()
    {
        if (_hwnd != IntPtr.Zero) SendMessage(_hwnd, WM_SYSCOMMAND, (IntPtr)SC_KEYMENU, (IntPtr)' ');
    }

    private const int WM_NCCALCSIZE = 0x0083, WM_NCHITTEST = 0x0084, WM_SYSCOMMAND = 0x0112, WM_MOUSEWHEEL = 0x020A;
    private const uint IdOnTop = 0x1000;    // our one item in the window menu
    private const uint MF_STRING = 0x0000, MF_SEPARATOR = 0x0800, MF_CHECKED = 0x0008, MF_UNCHECKED = 0x0000;
    private const int SC_KEYMENU = 0xF100;
    private const int HTCAPTION = 2, HTTOP = 12, HTTOPLEFT = 13, HTTOPRIGHT = 14;
    private const int SM_CYSIZEFRAME = 33, SM_CXPADDEDBORDER = 92;
    private const int DWMWA_USE_IMMERSIVE_DARK_MODE = 20, DWMWA_BORDER_COLOR = 34;
    private const uint SWP_NOSIZE = 0x0001, SWP_NOMOVE = 0x0002, SWP_NOZORDER = 0x0004,
                       SWP_NOACTIVATE = 0x0010, SWP_FRAMECHANGED = 0x0020;

    [DllImport("user32.dll")] private static extern IntPtr DefWindowProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam);
    [DllImport("user32.dll")] private static extern IntPtr SendMessage(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam);
    [DllImport("user32.dll")] private static extern bool SetWindowPos(IntPtr hwnd, IntPtr after, int x, int y, int cx, int cy, uint flags);
    [StructLayout(LayoutKind.Sequential)] private struct POINT { public int X, Y; }

    [DllImport("user32.dll")] private static extern bool GetCursorPos(out POINT point);
    [DllImport("user32.dll")] private static extern bool SetForegroundWindow(IntPtr hwnd);
    [DllImport("user32.dll")] private static extern IntPtr SetFocus(IntPtr hwnd);
    [DllImport("user32.dll")] private static extern IntPtr GetSystemMenu(IntPtr hwnd, bool revert);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern bool AppendMenu(IntPtr menu, uint flags, UIntPtr id, string? text);
    [DllImport("user32.dll")] private static extern uint CheckMenuItem(IntPtr menu, uint id, uint check);
    [DllImport("user32.dll")] private static extern bool IsZoomed(IntPtr hwnd);
    [DllImport("user32.dll")] private static extern uint GetDpiForWindow(IntPtr hwnd);
    [DllImport("user32.dll")] private static extern int GetSystemMetricsForDpi(int index, uint dpi);
    [DllImport("dwmapi.dll")] private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attribute, ref int value, int size);
}
