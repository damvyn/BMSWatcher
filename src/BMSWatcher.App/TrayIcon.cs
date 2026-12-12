using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Runtime.InteropServices;
using BMSWatcher.Core;
using WinForms = System.Windows.Forms;

namespace BMSWatcher.App;

/// <summary>The tray icon: a coloured badge with the charge percentage, plus the right-click menu.</summary>
public sealed class TrayIcon : IDisposable
{
    private readonly WinForms.NotifyIcon _icon = new();
    private readonly WinForms.ToolStripMenuItem _show = new("Show window");
    private readonly WinForms.ToolStripMenuItem _pause = new("Pause");
    private readonly WinForms.ToolStripMenuItem _autostart = new("Start with Windows");
    private (string Text, Color Color)? _drawn;

    public event Action? ToggleWindow;
    public event Action? TogglePause;
    public event Action? OpenSettings;
    public event Action? ToggleAutostart;
    public event Action? Exit;

    public TrayIcon()
    {
        var settings = new WinForms.ToolStripMenuItem("Settings…");
        var exit = new WinForms.ToolStripMenuItem("Exit");
        _show.Click += (_, _) => ToggleWindow?.Invoke();
        _pause.Click += (_, _) => TogglePause?.Invoke();
        settings.Click += (_, _) => OpenSettings?.Invoke();
        _autostart.Click += (_, _) => ToggleAutostart?.Invoke();
        exit.Click += (_, _) => Exit?.Invoke();

        var menu = new WinForms.ContextMenuStrip();
        menu.Items.AddRange([_show, _pause, new WinForms.ToolStripSeparator(),
            settings, _autostart, new WinForms.ToolStripSeparator(), exit]);
        menu.Opening += (_, _) => _autostart.Checked = Autostart.IsEnabled;

        _icon.ContextMenuStrip = menu;
        _icon.MouseClick += (_, e) =>
        {
            if (e.Button == WinForms.MouseButtons.Left)
                ToggleWindow?.Invoke();
        };
    }

    /// <param name="level">Null draws the badge grey: no current data.</param>
    public void Update(string badge, ChargeLevel? level, string tooltip, bool windowVisible, bool paused)
    {
        _show.Text = windowVisible ? "Hide window" : "Show window";
        _pause.Checked = paused;
        _icon.Text = tooltip.Length > 127 ? tooltip[..127] : tooltip; // longer text throws

        var color = level switch
        {
            ChargeLevel.Good => Color.FromArgb(0x2E, 0x9E, 0x4F),
            ChargeLevel.Medium => Color.FromArgb(0xB8, 0x6E, 0x00),
            ChargeLevel.Low => Color.FromArgb(0xD1, 0x34, 0x38),
            _ => Color.FromArgb(0x6E, 0x6E, 0x6E),
        };
        if (_drawn != (badge, color))
        {
            var previous = _icon.Icon;
            _icon.Icon = Draw(badge, color);
            _drawn = (badge, color);
            Release(previous);
        }
        _icon.Visible = true;
    }

    public void Notify(string title, string text)
    {
        if (!Toast.TryShow(title, text))
            _icon.ShowBalloonTip(10_000, title, text, WinForms.ToolTipIcon.Warning);
    }

    public void Dispose()
    {
        _icon.Visible = false;
        _icon.ContextMenuStrip?.Dispose();
        Release(_icon.Icon);
        _icon.Dispose();
    }

    private static Icon Draw(string text, Color color)
    {
        const int size = 32; // Windows scales this down for the tray
        const int corner = 12;
        using var bitmap = new Bitmap(size, size);
        using (var g = Graphics.FromImage(bitmap))
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;

            using var shape = new GraphicsPath();
            shape.AddArc(0, 0, corner, corner, 180, 90);
            shape.AddArc(size - corner - 1, 0, corner, corner, 270, 90);
            shape.AddArc(size - corner - 1, size - corner - 1, corner, corner, 0, 90);
            shape.AddArc(0, size - corner - 1, corner, corner, 90, 90);
            shape.CloseFigure();
            using var fill = new SolidBrush(color);
            g.FillPath(fill, shape);

            using var font = new Font("Segoe UI", text.Length > 2 ? 16 : 22, System.Drawing.FontStyle.Bold, GraphicsUnit.Pixel);
            using var format = new StringFormat(StringFormat.GenericTypographic)
            {
                Alignment = StringAlignment.Center,
                LineAlignment = StringAlignment.Center,
                FormatFlags = StringFormatFlags.NoWrap | StringFormatFlags.NoClip,
            };
            g.DrawString(text, font, Brushes.White, new RectangleF(0, 0, size, size), format);
        }
        return Icon.FromHandle(bitmap.GetHicon());
    }

    private static void Release(Icon? icon)
    {
        if (icon is null)
            return;
        DestroyIcon(icon.Handle); // Icon.FromHandle does not own the handle
        icon.Dispose();
    }

    [DllImport("user32.dll")]
    private static extern bool DestroyIcon(IntPtr handle);
}
