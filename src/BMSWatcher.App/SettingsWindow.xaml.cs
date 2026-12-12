using System.Windows;
using BMSWatcher.Core;

namespace BMSWatcher.App;

/// <summary>Changes apply immediately, so the effect on the window is visible while adjusting.</summary>
public partial class SettingsWindow : Window
{
    private readonly bool _ready;

    /// <summary>Low-charge threshold (%), reserve (%), window opacity (0 to 1).</summary>
    public event Action<int, int, double>? Changed;
    public event Action? ChangeBattery;

    public SettingsWindow(AppSettings settings)
    {
        InitializeComponent();
        Low.Value = settings.LowChargePercent;
        Reserve.Value = settings.ReservePercent;
        WindowOpacity.Value = settings.Opacity * 100;
        StartWithWindows.IsChecked = Autostart.IsEnabled;
        ShowBattery(settings.Battery);
        ShowLabels();
        _ready = true;
    }

    public void ShowBattery(BatteryDevice? battery) => BatteryName.Text = battery?.Name ?? "None chosen";

    private void ShowLabels()
    {
        LowLabel.Text = $"Notify when charge drops to {Low.Value:0}%";
        ReserveLabel.Text = Reserve.Value == 0
            ? "Time remaining counts down to empty (0%)"
            : $"Time remaining counts down to a {Reserve.Value:0}% reserve";
        OpacityLabel.Text = $"Window opacity {WindowOpacity.Value:0}%";
    }

    private void OnChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (!_ready)
            return;
        ShowLabels();
        Changed?.Invoke((int)Low.Value, (int)Reserve.Value, WindowOpacity.Value / 100);
    }

    private void OnChangeBattery(object sender, RoutedEventArgs e) => ChangeBattery?.Invoke();

    private void OnStartWithWindows(object sender, RoutedEventArgs e) =>
        Autostart.IsEnabled = StartWithWindows.IsChecked == true;

    private void OnClose(object sender, RoutedEventArgs e) => Close();
}
