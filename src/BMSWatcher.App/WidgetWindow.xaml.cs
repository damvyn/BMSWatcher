using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using BMSWatcher.Core;

namespace BMSWatcher.App;

/// <summary>What the window shows. A null level means the values are not current and are drawn grey.</summary>
public sealed record WidgetContent(
    string Charge, string Detail, string Power, string Remaining, int ChargePercent, ChargeLevel? Level);

public partial class WidgetWindow : Window
{
    private const double BarWidth = 190; // window width minus border and padding
    private const double EdgeGap = 12;
    private const int MinVisible = 16; // pixels

    private static readonly Brush Good = Frozen(0x5F, 0xD0, 0x7A);
    private static readonly Brush Medium = Frozen(0xF2, 0xB1, 0x3C);
    private static readonly Brush Low = Frozen(0xFF, 0x6B, 0x6B);
    private static readonly Brush Stale = Frozen(0x8E, 0x90, 0x96);
    private static readonly Brush Normal = Frozen(0xF2, 0xF2, 0xF2);

    private Point? _saved;

    /// <summary>Raised after a drag with the new top-left corner in screen pixels.</summary>
    public event Action<Point>? Moved;

    public WidgetWindow() => InitializeComponent();

    public void Display(WidgetContent content)
    {
        var accent = content.Level switch
        {
            ChargeLevel.Good => Good,
            ChargeLevel.Medium => Medium,
            ChargeLevel.Low => Low,
            _ => Stale,
        };
        Charge.Text = content.Charge;
        Charge.Foreground = accent;
        Bar.Background = accent;
        Bar.Width = BarWidth * content.ChargePercent / 100;
        Detail.Text = content.Detail;
        Power.Text = content.Power;
        Remaining.Text = content.Remaining;
        Power.Foreground = Remaining.Foreground = content.Level is null ? Stale : Normal;
    }

    /// <summary>
    /// Call before the window is first shown. Restores the saved position (screen pixels), or uses the bottom-right
    /// corner if it is no longer on a screen.
    /// </summary>
    public void Place(double? left, double? top)
    {
        // Applied once the window has a handle: Left and Top are scaled by the DPI of whichever monitor the window
        // is on, so they cannot express a position on a monitor with a different DPI.
        _saved = left is { } x && top is { } y ? new Point(x, y) : null;
        var area = SystemParameters.WorkArea;
        (Left, Top) = (area.Right - Width - EdgeGap, area.Bottom - Height - EdgeGap);
    }

    protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
    {
        base.OnMouseLeftButtonDown(e);
        DragMove(); // returns when the button is released
        if (GetWindowRect(new WindowInteropHelper(this).Handle, out var bounds))
            Moved?.Invoke(new Point(bounds.Left, bounds.Top));
    }

    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        // Tool windows stay out of Alt+Tab.
        var handle = new WindowInteropHelper(this).Handle;
        SetWindowLongPtr(handle, ExStyle, GetWindowLongPtr(handle, ExStyle) | ToolWindow);
        RestorePosition(handle);
    }

    private void RestorePosition(nint handle)
    {
        if (_saved is not { } saved || !GetWindowRect(handle, out var bounds))
            return;
        var (x, y) = ((int)saved.X, (int)saved.Y);
        // Hanging over an edge is fine as long as enough is visible to drag it back.
        var grabbable = new PixelRect
        {
            Left = x + MinVisible,
            Top = y + MinVisible,
            Right = x + (bounds.Right - bounds.Left) - MinVisible,
            Bottom = y + (bounds.Bottom - bounds.Top) - MinVisible,
        };
        if (MonitorFromRect(grabbable, MonitorDefaultToNull) != 0)
            SetWindowPos(handle, 0, x, y, 0, 0, NoSize | NoZOrder | NoActivate);
    }

    private static Brush Frozen(byte r, byte g, byte b)
    {
        var brush = new SolidColorBrush(Color.FromRgb(r, g, b));
        brush.Freeze();
        return brush;
    }

    private const int ExStyle = -20;
    private const nint ToolWindow = 0x80;
    private const uint MonitorDefaultToNull = 0;
    private const uint NoSize = 0x1, NoZOrder = 0x4, NoActivate = 0x10;

    [StructLayout(LayoutKind.Sequential)]
    private struct PixelRect
    {
        public int Left, Top, Right, Bottom;
    }

    [DllImport("user32.dll", EntryPoint = "GetWindowLongPtrW")]
    private static extern nint GetWindowLongPtr(nint window, int index);

    [DllImport("user32.dll", EntryPoint = "SetWindowLongPtrW")]
    private static extern nint SetWindowLongPtr(nint window, int index, nint value);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetWindowRect(nint window, out PixelRect bounds);

    [DllImport("user32.dll")]
    private static extern nint MonitorFromRect(in PixelRect bounds, uint flags);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool SetWindowPos(nint window, nint after, int x, int y, int width, int height, uint flags);
}
