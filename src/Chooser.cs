using System;
using System.Collections.Generic;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;

namespace MinimalAi;

/// <summary>
/// One line of the list: an assistant account, with the assistant's small mark and, where the
/// mark has a colour of its own, that colour. Extra accounts can be forgotten.
/// </summary>
internal readonly record struct Choice(string Name, bool Extra, Geometry? Mark, Brush? Tint);

/// <summary>
/// The small list that drops from the plus: every assistant and account, numbered from 1, each
/// with the assistant's own small mark between the number and the name.
/// It is frosted glass where Windows allows it (the page behind shows through, blurred), with
/// small rounded corners and a one-pixel edge. A line shows one small mark when pointed at:
/// a plus to add another account of that assistant, or a cross to forget an extra account.
/// </summary>
internal sealed class Chooser : FrameworkElement
{
    public const double BoxWidth = 236;

    private const double LineHeight = 28;
    private const double Edge = 5;          // space above the first line and below the last
    private const double Inset = 4;         // the marked line's wash stops this far from the sides
    private const double MarkBox = 24;      // the square the plus or cross sits in
    private const double Corner = 4;
    private const double IconLeft = 32;     // where the mark starts, after the number
    private const double IconSize = 16;
    private const double NameLeft = 56;

    private IReadOnlyList<Choice> _lines = Array.Empty<Choice>();
    private int _marked = -1, _armed = -1;
    private bool _overMark;
    private bool _frosted, _round = true;

    private Color _groundColor = Colors.White;
    private Brush _veil = Brushes.White, _touch = Brushes.Transparent, _wash = Brushes.LightGray;
    private Brush _quiet = Brushes.Gray, _plain = Brushes.DimGray, _strong = Brushes.Black;
    private Brush _faint = Brushes.LightGray;   // the ring that stands in for a mark the app does not have

    /// <summary>The pointer moved onto a line.</summary>
    public event Action<int>? Pointed;
    /// <summary>A line was clicked. The flag is true when Shift was held.</summary>
    public event Action<int, bool>? Picked;
    /// <summary>The plus or cross at the end of a line was clicked.</summary>
    public event Action<int>? MarkPicked;

    public Chooser()
    {
        Width = BoxWidth;
        Focusable = false;
    }

    public void SetColors(Color ground, Color quiet, Color plain, Color strong)
    {
        _groundColor = ground;
        _veil = Ink.Brush(Color.FromArgb(0xEC, ground.R, ground.G, ground.B));     // used when there is no frost
        _touch = Ink.Brush(Color.FromArgb(0x01, ground.R, ground.G, ground.B));    // invisible, but takes clicks
        _wash = Ink.Brush(Color.FromArgb(0x24, strong.R, strong.G, strong.B));
        // The list can hang over any page, bright or dark, so its ink is a step stronger than the row's.
        _quiet = Ink.Brush(Ink.Between(quiet, plain, 0.6)); _plain = Ink.Brush(Ink.Between(plain, strong, 0.5)); _strong = Ink.Brush(strong);
        _faint = Ink.Brush(Color.FromArgb(0x80, quiet.R, quiet.G, quiet.B));
        InvalidateVisual();
    }

    /// <summary>Show the lines, with one marked and perhaps one armed for forgetting.</summary>
    public void Show(IReadOnlyList<Choice> lines, int marked, int armed)
    {
        _lines = lines; _marked = marked; _armed = armed;
        Height = lines.Count * LineHeight + 2 * Edge;
        InvalidateVisual();
    }

    /// <summary>Called each time the list's own little window opens, to put the frost behind it.</summary>
    public void Dress(IntPtr hwnd)
    {
        _frosted = Frost.Apply(hwnd, _groundColor);
        _round = !_frosted || Frost.RoundsCorners;
        InvalidateVisual();
    }

    protected override void OnRender(DrawingContext dc)
    {
        double width = ActualWidth, height = ActualHeight;
        if (width <= 0 || height <= 0) return;
        double dip = VisualTreeHelper.GetDpi(this).PixelsPerDip;
        var pen = Ink.Hairline(_quiet, dip);
        double half = pen.Thickness / 2, corner = _round ? Corner : 0;

        // The ground: frost drawn by Windows behind us, or failing that a nearly solid veil.
        dc.DrawRoundedRectangle(_frosted ? _touch : _veil, pen,
            new Rect(half, half, width - 2 * half, height - 2 * half), corner, corner);

        for (int i = 0; i < _lines.Count; i++)
        {
            double y = Edge + i * LineHeight;
            bool marked = i == _marked, armed = i == _armed;
            if (marked) dc.DrawRoundedRectangle(_wash, null, new Rect(Inset, y + 1, width - 2 * Inset, LineHeight - 2), 4, 4);

            if (i < 9)
            {
                var number = Ink.Line((i + 1).ToString(CultureInfo.InvariantCulture), _quiet, 20, dip);
                dc.DrawText(number, new Point(14, Ink.Whole(y + (LineHeight - number.Height) / 2 - 0.5, dip)));
            }
            var spot = Ink.Snap(new Rect(IconLeft, y + (LineHeight - IconSize) / 2, IconSize, IconSize), dip);
            if (_lines[i].Mark is { } mark)
            {
                // Every mark is drawn on a square of Marks.Size units; fit that square to the spot.
                double scale = IconSize / Marks.Size;
                dc.PushTransform(new MatrixTransform(scale, 0, 0, scale, spot.X, spot.Y));
                dc.DrawGeometry(_lines[i].Tint ?? _strong, null, mark);
                dc.Pop();
            }
            else dc.DrawEllipse(null, Ink.Stroke(_faint, 1.2), new Point(spot.X + spot.Width / 2, spot.Y + spot.Height / 2), 3.6, 3.6);

            string words = armed ? "Forget " + _lines[i].Name + "?" : _lines[i].Name;
            var name = Ink.Line(words, marked || armed ? _strong : _plain, width - NameLeft - MarkBox - Inset, dip);
            dc.DrawText(name, new Point(NameLeft, Ink.Whole(y + (LineHeight - name.Height) / 2 - 0.5, dip)));

            if (!marked && !armed) continue;
            var box = MarkBoxOf(i, width);
            Brush ink = armed || (marked && _overMark) ? _strong : _quiet;
            if (_lines[i].Extra) Ink.Cross(dc, box, 3.4, ink, dip);
            else Ink.Plus(dc, box, 4.4, ink, dip);
        }
    }

    private static Rect MarkBoxOf(int line, double width) =>
        new(width - Inset - MarkBox - 2, Edge + line * LineHeight + (LineHeight - MarkBox) / 2, MarkBox, MarkBox);

    private int LineAt(Point p)
    {
        if (p.X < 0 || p.X >= ActualWidth || p.Y < Edge) return -1;
        int line = (int)((p.Y - Edge) / LineHeight);
        return line < _lines.Count ? line : -1;
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        Point p = e.GetPosition(this);
        int line = LineAt(p);
        bool overMark = line >= 0 && MarkBoxOf(line, ActualWidth).Contains(p);
        if (overMark != _overMark) { _overMark = overMark; InvalidateVisual(); }
        if (line >= 0 && line != _marked) Pointed?.Invoke(line);
    }

    protected override void OnMouseLeave(MouseEventArgs e)
    {
        if (!_overMark) return;
        _overMark = false;
        InvalidateVisual();
    }

    protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
    {
        Point p = e.GetPosition(this);
        int line = LineAt(p);
        if (line < 0) return;
        e.Handled = true;
        if (MarkBoxOf(line, ActualWidth).Contains(p)) MarkPicked?.Invoke(line);
        else Picked?.Invoke(line, (Keyboard.Modifiers & ModifierKeys.Shift) != 0);
    }
}

/// <summary>
/// Frosted glass behind a small window: the blur Windows itself uses for its own menus and flyouts.
/// Windows has no public call for this on a plain pop-up, so it goes through the same long-standing
/// one that many Windows apps use (available since Windows 10 version 1803). If Windows refuses, the
/// caller draws a nearly solid ground instead and nothing else changes.
/// </summary>
internal static class Frost
{
    private static readonly int Build = Environment.OSVersion.Version.Build;

    /// <summary>Windows 11 rounds the corners of the frost; Windows 10 leaves them square.</summary>
    public static bool RoundsCorners => Build >= 22000;

    public static bool Apply(IntPtr hwnd, Color tint)
    {
        if (hwnd == IntPtr.Zero) return false;
        try
        {
            bool acrylic = Build >= 17134;
            var policy = new AccentPolicy
            {
                AccentState = acrylic ? ACCENT_ENABLE_ACRYLICBLURBEHIND : ACCENT_ENABLE_BLURBEHIND,
                AccentFlags = acrylic ? 0 : 2,
                // How much of the row's own colour is laid over the blur: three quarters, so the names stay
                // readable over a white page and the page still shows through. (Alpha, blue, green, red.)
                GradientColor = (0xC0u << 24) | ((uint)tint.B << 16) | ((uint)tint.G << 8) | tint.R,
            };
            int size = Marshal.SizeOf<AccentPolicy>();
            IntPtr memory = Marshal.AllocHGlobal(size);
            try
            {
                Marshal.StructureToPtr(policy, memory, false);
                var data = new CompositionData { Attribute = WCA_ACCENT_POLICY, Data = memory, Size = size };
                if (SetWindowCompositionAttribute(hwnd, ref data) == 0) return false;
            }
            finally
            {
                Marshal.FreeHGlobal(memory);
            }

            if (RoundsCorners)
            {
                int small = DWMWCP_ROUNDSMALL, none = DWMWA_COLOR_NONE;
                DwmSetWindowAttribute(hwnd, DWMWA_WINDOW_CORNER_PREFERENCE, ref small, sizeof(int));
                DwmSetWindowAttribute(hwnd, DWMWA_BORDER_COLOR, ref none, sizeof(int));   // we draw the one-pixel edge
            }
            return true;
        }
        catch (Exception)
        {
            return false;
        }
    }

    private const int WCA_ACCENT_POLICY = 19;
    private const int ACCENT_ENABLE_BLURBEHIND = 3, ACCENT_ENABLE_ACRYLICBLURBEHIND = 4;
    private const int DWMWA_WINDOW_CORNER_PREFERENCE = 33, DWMWA_BORDER_COLOR = 34;
    private const int DWMWCP_ROUNDSMALL = 3;
    private const int DWMWA_COLOR_NONE = unchecked((int)0xFFFFFFFE);

    [StructLayout(LayoutKind.Sequential)]
    private struct AccentPolicy
    {
        public int AccentState;
        public int AccentFlags;
        public uint GradientColor;
        public int AnimationId;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct CompositionData
    {
        public int Attribute;
        public IntPtr Data;
        public int Size;
    }

    [DllImport("user32.dll")] private static extern int SetWindowCompositionAttribute(IntPtr hwnd, ref CompositionData data);
    [DllImport("dwmapi.dll")] private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attribute, ref int value, int size);
}
