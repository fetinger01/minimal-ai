using System;
using System.Collections.Generic;
using System.Globalization;
using System.Windows;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;

namespace MinimalAi;

/// <summary>
/// The one row at the top of the window. On the left, the open tabs, each with a small cross to
/// close it, and a plus that opens the list of assistants. On the right, five small buttons:
/// reload, always on top, usage, new window and close. Empty parts of the row move the window, the way
/// a title bar would. A tab pulled down or up out of the row becomes a window of its own.
/// </summary>
internal sealed class TabRow : FrameworkElement
{
    public const double RowHeight = 30;

    private const double Pad = 12;          // space before a label
    private const double MaxTab = 220;
    private const double MinTab = 64;
    private const double CloseBox = 20;     // the square the cross sits in
    private const double PlusWidth = 30;
    private const double ButtonWidth = 30;
    private const double EndPad = 4;        // space after the last button
    private const double GrabWidth = 96;    // always left free between tabs and buttons, to move the window by
    private const double PullAway = 18;     // how far a pressed tab is dragged up or down before it leaves the row
    private const double TouchHeight = 22;  // the rounded patch behind whatever the pointer is on

    private enum Spot { None, Tab, Cross, Plus, Reload, OnTop, Usage, Window, Close }

    private readonly List<Rect> _tabs = new();
    private readonly List<Rect> _crosses = new();
    private Rect _plus = Rect.Empty;
    private Rect _reload = Rect.Empty, _pin = Rect.Empty, _usage = Rect.Empty, _window = Rect.Empty, _close = Rect.Empty;

    private IReadOnlyList<string> _labels = Array.Empty<string>();
    private int _current = -1;
    private bool _onTop, _hasUsage, _hasPage;
    private string _usageNote = "Usage";

    private Spot _over = Spot.None;
    private int _overTab = -1;
    private int _pressed = -1;              // the tab the left button went down on, while it is still down
    private Point _pressedAt;

    private Brush _ground = Brushes.White, _soft = Brushes.Gray, _plain = Brushes.DimGray, _strong = Brushes.Black;
    private Brush _touch = Brushes.Transparent, _accent = Brushes.IndianRed, _accentFaint = Brushes.IndianRed;
    private Brush? _topEdge;                // Windows 10 only: the window's edge along the top, which Windows 11 draws itself

    // The name of a button, shown under it after the pointer has rested there for a moment.
    private readonly Hint _hint = new();
    private readonly Popup _hintWindow;
    private readonly DispatcherTimer _hintSoon;

    /// <summary>A tab was clicked.</summary>
    public event Action<int>? TabChosen;
    /// <summary>A tab's cross was clicked, or the tab was middle-clicked.</summary>
    public event Action<int>? TabDismissed;
    /// <summary>A tab was dragged out of the row.</summary>
    public event Action<int>? TabPulled;
    /// <summary>The plus after the last tab was clicked.</summary>
    public event Action? AddAsked;
    public event Action? ReloadAsked;
    public event Action? OnTopAsked;
    public event Action? UsageAsked;
    public event Action? WindowAsked;
    /// <summary>The cross at the far right was clicked: close this window.</summary>
    public event Action? CloseAsked;

    public TabRow()
    {
        Height = RowHeight;
        Focusable = true;
        FocusVisualStyle = null;

        _hintWindow = new Popup
        {
            Child = _hint,
            PlacementTarget = this,
            Placement = PlacementMode.Relative,
            AllowsTransparency = true,
            StaysOpen = true,
            Focusable = false,
            IsHitTestVisible = false,
            PopupAnimation = PopupAnimation.None,
        };
        _hintSoon = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(650) };
        _hintSoon.Tick += (_, _) => { _hintSoon.Stop(); ShowHint(); };
    }

    /// <summary>Where the plus starts, so the list of assistants can open under it.</summary>
    public double PlusLeft => _plus.IsEmpty ? 0 : _plus.X;

    public void SetColors(Color ground, Color quiet, Color plain, Color strong, Color accent, Color? topEdge)
    {
        _topEdge = topEdge is { } edge ? Ink.Brush(edge) : null;
        _ground = Ink.Brush(ground);
        _soft = Ink.Brush(Ink.Between(quiet, plain, 0.6));
        _plain = Ink.Brush(plain);
        _strong = Ink.Brush(strong);
        _touch = Ink.Brush(Color.FromArgb(0x20, strong.R, strong.G, strong.B));
        _accent = Ink.Brush(accent);
        _accentFaint = Ink.Brush(Color.FromArgb(0x5C, accent.R, accent.G, accent.B));
        _hint.SetColors(ground, quiet, strong);
        InvalidateVisual();
    }

    /// <summary>Show the open tabs, with one of them marked as current.</summary>
    public void ShowTabs(IReadOnlyList<string> labels, int current)
    {
        _labels = labels; _current = current;
        InvalidateVisual();
    }

    /// <summary>What the buttons say: whether the window stays on top, and what the current tab offers.</summary>
    public void ShowState(bool onTop, bool hasPage, bool hasUsage, string usageNote)
    {
        if (onTop == _onTop && hasPage == _hasPage && hasUsage == _hasUsage && usageNote == _usageNote) return;
        _onTop = onTop; _hasPage = hasPage; _hasUsage = hasUsage; _usageNote = usageNote;
        InvalidateVisual();
    }

    /// <summary>True where a click means something. Everywhere else the row moves the window.</summary>
    public bool IsOverControl(Point p) => At(p, out _) != Spot.None;

    /// <summary>Put away the little name under a button, if one is showing.</summary>
    public void HideHint()
    {
        _hintSoon.Stop();
        if (_hintWindow.IsOpen) _hintWindow.IsOpen = false;
    }

    private Spot At(Point p, out int tab)
    {
        tab = -1;
        if (_reload.Contains(p)) return Spot.Reload;
        if (_pin.Contains(p)) return Spot.OnTop;
        if (_usage.Contains(p)) return Spot.Usage;
        if (_window.Contains(p)) return Spot.Window;
        // Close reaches to the end of the row, so the very corner of the screen presses it when
        // the window is maximized.
        if (!_close.IsEmpty && p.X >= _close.X && p.Y >= _close.Top && p.Y <= _close.Bottom) return Spot.Close;
        if (_plus.Contains(p)) return Spot.Plus;
        for (int i = 0; i < _tabs.Count; i++)
        {
            if (!_tabs[i].Contains(p)) continue;
            tab = i;
            return _crosses[i].Contains(p) ? Spot.Cross : Spot.Tab;
        }
        return Spot.None;
    }

    // ------------------------------------------------------------------ drawing

    protected override void OnRender(DrawingContext dc)
    {
        double width = ActualWidth, height = ActualHeight;
        double dip = VisualTreeHelper.GetDpi(this).PixelsPerDip;
        dc.DrawRectangle(_ground, null, new Rect(0, 0, width, height));
        if (_topEdge != null && width > 0) dc.DrawRectangle(_topEdge, null, Ink.Snap(new Rect(0, 0, width, 1 / dip), dip));
        _tabs.Clear();
        _crosses.Clear();
        _plus = _reload = _pin = _usage = _window = _close = Rect.Empty;
        if (width <= 0) return;

        // The five buttons sit at the right end, in this order. Close is last, where a window's
        // close button is expected.
        double buttons = 5 * ButtonWidth + EndPad;
        if (width >= buttons + PlusWidth)
        {
            double x = width - buttons;
            _reload = new Rect(x, 0, ButtonWidth, height);
            _pin = new Rect(x + ButtonWidth, 0, ButtonWidth, height);
            _usage = new Rect(x + 2 * ButtonWidth, 0, ButtonWidth, height);
            _window = new Rect(x + 3 * ButtonWidth, 0, ButtonWidth, height);
            _close = new Rect(x + 4 * ButtonWidth, 0, ButtonWidth, height);
        }
        else buttons = 0;

        int count = _labels.Count;
        double room = Math.Max(0, width - PlusWidth - GrabWidth - buttons);
        double each = count == 0 ? 0 : Math.Max(MinTab, Math.Min(MaxTab, room / count));
        double all = count * each;

        // More tabs than fit: slide the row so the current tab stays in view.
        double slide = 0;
        if (all > room && _current >= 0)
            slide = Math.Max(0, Math.Min(all - room, _current * each - (room - each) / 2));

        dc.PushClip(new RectangleGeometry(new Rect(0, 0, Math.Min(all, room), height)));
        for (int i = 0; i < count; i++)
        {
            var box = new Rect(i * each - slide, 0, each, height);
            var seen = Rect.Intersect(box, new Rect(0, 0, room, height));
            var cross = new Rect(box.Right - CloseBox - 5, (height - CloseBox) / 2, CloseBox, CloseBox);
            _tabs.Add(seen.IsEmpty ? Rect.Empty : seen);
            _crosses.Add(seen.IsEmpty ? Rect.Empty : Rect.Intersect(cross, seen));
            if (seen.IsEmpty) continue;

            bool current = i == _current;
            bool pointed = i == _overTab;
            var text = Ink.Line(_labels[i], current || pointed ? _strong : _plain, each - Pad - CloseBox - 10, dip);
            double left = Ink.Whole(box.X + Pad, dip), top = Ink.Whole((height - text.Height) / 2 - 0.5, dip);
            dc.DrawText(text, new Point(left, top));
            if (current)
                dc.DrawRoundedRectangle(_strong, null, Ink.Snap(new Rect(left, height - 5, text.Width, 2), dip), 1, 1);

            bool lit = pointed && _over == Spot.Cross;
            if (lit) dc.DrawRoundedRectangle(_touch, null, cross, 4, 4);
            Ink.Cross(dc, cross, 3.4, lit ? _strong : _soft, dip);
        }
        dc.Pop();

        _plus = new Rect(Math.Min(all, room), 0, PlusWidth, height);
        Touch(dc, _plus, Spot.Plus);
        Ink.Plus(dc, _plus, 4.4, _over == Spot.Plus ? _strong : _soft, dip);

        if (buttons <= 0) return;
        Touch(dc, _reload, Spot.Reload);
        Ink.Reload(dc, _reload, !_hasPage ? _soft : _over == Spot.Reload ? _strong : _plain);

        Touch(dc, _pin, Spot.OnTop);
        Ink.Pin(dc, _pin, _onTop || _over == Spot.OnTop ? _strong : _plain, _onTop);

        Touch(dc, _usage, Spot.Usage);
        Ink.Bars(dc, _usage, _hasUsage ? _accent : _accentFaint, dip);

        Touch(dc, _window, Spot.Window);
        Ink.NewWindow(dc, _window, _over == Spot.Window ? _strong : _plain, dip);

        Touch(dc, _close, Spot.Close);
        Ink.Cross(dc, _close, 4.4, _over == Spot.Close ? _strong : _plain, dip);
    }

    protected override void OnRenderSizeChanged(SizeChangedInfo info)
    {
        base.OnRenderSizeChanged(info);
        HideHint();
    }

    // The soft rounded patch behind the button the pointer is on.
    private void Touch(DrawingContext dc, Rect cell, Spot spot)
    {
        if (_over != spot) return;
        dc.DrawRoundedRectangle(_touch, null,
            new Rect(cell.X + 3, (cell.Height - TouchHeight) / 2, cell.Width - 6, TouchHeight), 5, 5);
    }

    // ------------------------------------------------------------------ pointer

    protected override void OnMouseMove(MouseEventArgs e)
    {
        Point p = e.GetPosition(this);
        if (_pressed >= 0)
        {
            if (e.LeftButton != MouseButtonState.Pressed)
            {
                EndPress();
            }
            else if (Math.Abs(p.Y - _pressedAt.Y) > PullAway ||
                     (_labels.Count == 1 && Math.Abs(p.X - _pressedAt.X) > PullAway))
            {
                // Dragged out of the row. (A window's only tab can be dragged any way: it moves the window.)
                int tab = _pressed;
                EndPress();
                Hover(Spot.None, -1);
                TabPulled?.Invoke(tab);
                return;
            }
            else return;        // still holding a tab inside the row
        }
        Spot spot = At(p, out int over);
        Hover(spot, over);
    }

    private void Hover(Spot spot, int tab)
    {
        if (spot == _over && tab == _overTab) return;
        _over = spot; _overTab = tab;
        InvalidateVisual();
        HideHint();
        if (spot is Spot.Reload or Spot.OnTop or Spot.Usage or Spot.Window or Spot.Close) _hintSoon.Start();
    }

    private void ShowHint()
    {
        Rect cell;
        string words;
        switch (_over)
        {
            case Spot.Reload: cell = _reload; words = "Reload"; break;
            case Spot.OnTop: cell = _pin; words = _onTop ? "Always on top: on" : "Always on top"; break;
            case Spot.Usage: cell = _usage; words = _usageNote; break;
            case Spot.Window: cell = _window; words = "New window"; break;
            case Spot.Close: cell = _close; words = "Close"; break;
            default: return;
        }
        if (cell.IsEmpty || !IsMouseOver) return;
        _hint.Say(words);
        double left = cell.X + cell.Width / 2 - _hint.Width / 2;
        _hintWindow.HorizontalOffset = Math.Max(4, Math.Min(left, ActualWidth - _hint.Width - 4));
        _hintWindow.VerticalOffset = RowHeight + 4;
        _hintWindow.IsOpen = true;
    }

    protected override void OnMouseLeave(MouseEventArgs e)
    {
        if (_pressed >= 0) return;
        Hover(Spot.None, -1);
    }

    protected override void OnMouseDown(MouseButtonEventArgs e)
    {
        HideHint();
        Spot spot = At(e.GetPosition(this), out int tab);
        if (spot == Spot.None) return;
        e.Handled = true;

        if (e.ChangedButton == MouseButton.Middle)
        {
            if (tab >= 0) TabDismissed?.Invoke(tab);
            return;
        }
        if (e.ChangedButton != MouseButton.Left) return;

        switch (spot)
        {
            case Spot.Cross: TabDismissed?.Invoke(tab); break;
            case Spot.Plus: AddAsked?.Invoke(); break;
            case Spot.Reload: ReloadAsked?.Invoke(); break;
            case Spot.OnTop: OnTopAsked?.Invoke(); break;
            case Spot.Usage: UsageAsked?.Invoke(); break;
            case Spot.Window: WindowAsked?.Invoke(); break;
            case Spot.Close: CloseAsked?.Invoke(); break;
            case Spot.Tab:
                TabChosen?.Invoke(tab);
                // Keep hold of the tab while the button is down, in case it is dragged out of the row.
                _pressed = tab;
                _pressedAt = e.GetPosition(this);
                CaptureMouse();
                break;
        }
    }

    protected override void OnMouseUp(MouseButtonEventArgs e)
    {
        if (e.ChangedButton == MouseButton.Left) EndPress();
    }

    protected override void OnLostMouseCapture(MouseEventArgs e) => _pressed = -1;

    private void EndPress()
    {
        _pressed = -1;
        if (IsMouseCaptured) ReleaseMouseCapture();
    }
}

/// <summary>The small name that appears under a button: a rounded patch with one line of text.</summary>
internal sealed class Hint : FrameworkElement
{
    private const double Tall = 24, Side = 9;

    private string _words = "";
    private Brush _ground = Brushes.White, _edge = Brushes.Gray, _ink = Brushes.Black;

    public Hint()
    {
        Height = Tall;
        IsHitTestVisible = false;
    }

    public void SetColors(Color ground, Color quiet, Color strong)
    {
        _ground = Ink.Brush(Color.FromArgb(0xF4, ground.R, ground.G, ground.B));
        _edge = Ink.Brush(quiet);
        _ink = Ink.Brush(strong);
        InvalidateVisual();
    }

    public void Say(string words)
    {
        _words = words;
        double dip = VisualTreeHelper.GetDpi(this).PixelsPerDip;
        Width = Math.Ceiling(Ink.Line(words, _ink, 420, dip).Width) + 2 * Side;
        InvalidateVisual();
    }

    protected override void OnRender(DrawingContext dc)
    {
        double width = ActualWidth, height = ActualHeight;
        if (width <= 0 || height <= 0) return;
        double dip = VisualTreeHelper.GetDpi(this).PixelsPerDip;
        var pen = Ink.Hairline(_edge, dip);
        double half = pen.Thickness / 2;
        dc.DrawRoundedRectangle(_ground, pen, new Rect(half, half, width - 2 * half, height - 2 * half), 4, 4);
        var text = Ink.Line(_words, _ink, width, dip);
        dc.DrawText(text, new Point(Ink.Whole(Side, dip), Ink.Whole((height - text.Height) / 2 - 0.5, dip)));
    }
}

/// <summary>
/// The drawing helpers the row and the list share: one typeface and one weight of line. Text is
/// fitted to the pixel grid so it stays sharp, and every mark (cross, plus, the button drawings)
/// is drawn with the same rounded, smoothed stroke, about as heavy as the letters beside it.
/// Only the edge of a window is a hard one-pixel line.
/// </summary>
internal static class Ink
{
    public const double Weight = 1.35;      // the thickness of every drawn mark
    private const double FontSize = 12;
    private static readonly Typeface Face = new("Segoe UI");

    public static Brush Brush(Color c)
    {
        var b = new SolidColorBrush(c);
        b.Freeze();
        return b;
    }

    /// <summary>A colour part of the way from one to another.</summary>
    public static Color Between(Color a, Color b, double t) => Color.FromRgb(
        (byte)Math.Round(a.R + (b.R - a.R) * t), (byte)Math.Round(a.G + (b.G - a.G) * t), (byte)Math.Round(a.B + (b.B - a.B) * t));

    /// <summary>A pen exactly one screen pixel thick, whatever the display scaling. For window edges.</summary>
    public static Pen Hairline(Brush brush, double dip)
    {
        var pen = new Pen(brush, Math.Max(1, Math.Round(dip)) / dip);
        pen.Freeze();
        return pen;
    }

    /// <summary>The pen every mark is drawn with: round ends, round corners.</summary>
    public static Pen Stroke(Brush brush, double thickness = Weight)
    {
        var pen = new Pen(brush, thickness)
        {
            StartLineCap = PenLineCap.Round,
            EndLineCap = PenLineCap.Round,
            LineJoin = PenLineJoin.Round,
        };
        pen.Freeze();
        return pen;
    }

    /// <summary>One line of text, cut short with an ellipsis when it does not fit.</summary>
    public static FormattedText Line(string words, Brush brush, double room, double dip) =>
        new(words, CultureInfo.InvariantCulture, FlowDirection.LeftToRight, Face, FontSize, brush,
            null, TextFormattingMode.Display, dip)
        {
            MaxLineCount = 1,
            MaxTextWidth = Math.Max(1, room),
            Trimming = TextTrimming.CharacterEllipsis,
        };

    /// <summary>A length moved onto a whole screen pixel.</summary>
    public static double Whole(double value, double dip) => Math.Round(value * dip) / dip;

    /// <summary>A position moved onto the centre of a screen pixel, where a thin upright or level line is sharpest.</summary>
    public static double Mid(double value, double dip) => (Math.Floor(value * dip) + 0.5) / dip;

    /// <summary>Move a rectangle onto whole screen pixels.</summary>
    public static Rect Snap(Rect r, double dip)
    {
        double left = Math.Round(r.X * dip) / dip, top = Math.Round(r.Y * dip) / dip;
        double width = Math.Max(1, Math.Round(r.Width * dip)) / dip, height = Math.Max(1, Math.Round(r.Height * dip)) / dip;
        return new Rect(left, top, width, height);
    }

    public static void Cross(DrawingContext dc, Rect box, double reach, Brush brush, double dip)
    {
        var pen = Stroke(brush);
        Point c = Centre(box, dip);
        dc.DrawLine(pen, new Point(c.X - reach, c.Y - reach), new Point(c.X + reach, c.Y + reach));
        dc.DrawLine(pen, new Point(c.X - reach, c.Y + reach), new Point(c.X + reach, c.Y - reach));
    }

    public static void Plus(DrawingContext dc, Rect box, double reach, Brush brush, double dip)
    {
        var pen = Stroke(brush);
        Point c = Centre(box, dip);
        dc.DrawLine(pen, new Point(c.X - reach, c.Y), new Point(c.X + reach, c.Y));
        dc.DrawLine(pen, new Point(c.X, c.Y - reach), new Point(c.X, c.Y + reach));
    }

    // The button drawings are laid out in a square of 14 units, centred in the button.
    private const double Unit = 14;

    /// <summary>Reload: most of a circle, turning clockwise, ending in an arrowhead at the upper right.</summary>
    public static void Reload(DrawingContext dc, Rect box, Brush brush)
    {
        Point o = Corner(box);
        const double radius = 4.6;
        double cx = o.X + Unit / 2, cy = o.Y + Unit / 2 + 0.4;
        var start = new Point(cx + radius, cy);
        var end = new Point(cx + radius * 0.5, cy - radius * 0.8660254);

        var shape = new StreamGeometry();
        using (var g = shape.Open())
        {
            g.BeginFigure(start, false, false);
            g.ArcTo(end, new Size(radius, radius), 0, true, SweepDirection.Clockwise, true, true);
            g.BeginFigure(new Point(end.X - 0.9, end.Y - 2.85), false, false);
            g.LineTo(end, true, true);
            g.LineTo(new Point(end.X - 2.9, end.Y + 0.65), true, true);
        }
        shape.Freeze();
        dc.DrawGeometry(null, Stroke(brush), shape);
    }

    /// <summary>Always on top: a pin, leaning. Filled in when it is on.</summary>
    public static void Pin(DrawingContext dc, Rect box, Brush brush, bool on)
    {
        Point o = Corner(box);
        Point P(double x, double y) => new(o.X + x, o.Y + y);

        var shape = new StreamGeometry();
        using (var g = shape.Open())
        {
            g.BeginFigure(P(5.5, 2.2), true, true);                 // the body, widening to its collar
            g.LineTo(P(5.5, 6.0), true, true);
            g.LineTo(P(3.7, 8.4), true, true);
            g.LineTo(P(10.3, 8.4), true, true);
            g.LineTo(P(8.5, 6.0), true, true);
            g.LineTo(P(8.5, 2.2), true, true);
            g.BeginFigure(P(4.4, 2.2), false, false);               // the cap
            g.LineTo(P(9.6, 2.2), true, true);
            g.BeginFigure(P(7, 8.4), false, false);                 // the needle
            g.LineTo(P(7, 12.6), true, true);
        }
        shape.Freeze();
        dc.PushTransform(new RotateTransform(40, o.X + Unit / 2, o.Y + Unit / 2));
        dc.DrawGeometry(on ? brush : null, Stroke(brush), shape);
        dc.Pop();
    }

    /// <summary>Usage: three bars, each taller than the last.</summary>
    public static void Bars(DrawingContext dc, Rect box, Brush brush, double dip)
    {
        Point o = Corner(box);
        var pen = Stroke(brush, 1.9);
        double foot = o.Y + 11.4;
        double a = Mid(o.X + 3.3, dip), b = Mid(o.X + 7, dip), c = Mid(o.X + 10.7, dip);
        dc.DrawLine(pen, new Point(a, foot), new Point(a, o.Y + 8.6));
        dc.DrawLine(pen, new Point(b, foot), new Point(b, o.Y + 5.8));
        dc.DrawLine(pen, new Point(c, foot), new Point(c, o.Y + 3.0));
    }

    /// <summary>New window: the outline of a window with a plus in it.</summary>
    public static void NewWindow(DrawingContext dc, Rect box, Brush brush, double dip)
    {
        Point o = Corner(box);
        var pen = Stroke(brush);
        double left = Mid(o.X + 2.0, dip), top = Mid(o.Y + 2.6, dip);
        double right = Mid(o.X + 12.0, dip), bottom = Mid(o.Y + 11.4, dip);
        dc.DrawRoundedRectangle(null, pen, new Rect(left, top, right - left, bottom - top), 2, 2);

        double cx = Mid((left + right) / 2, dip), cy = Mid((top + bottom) / 2, dip);
        dc.DrawLine(pen, new Point(cx - 2.2, cy), new Point(cx + 2.2, cy));
        dc.DrawLine(pen, new Point(cx, cy - 2.2), new Point(cx, cy + 2.2));
    }

    // The top-left corner of the 14-unit square in the middle of a button.
    private static Point Corner(Rect box) => new(box.X + (box.Width - Unit) / 2, box.Y + (box.Height - Unit) / 2);

    // The middle of a box, placed on the centre of a screen pixel so an upright line is not smeared over two.
    private static Point Centre(Rect box, double dip) =>
        new(Mid(box.X + box.Width / 2, dip), Mid(box.Y + box.Height / 2, dip));
}
