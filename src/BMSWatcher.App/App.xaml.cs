using System.ComponentModel;
using System.IO;
using System.Windows;
using System.Windows.Threading;
using BMSWatcher.Core;

namespace BMSWatcher.App;

/// <summary>Connects the battery monitor to the window, tray icon and settings. Everything here runs on the UI thread.</summary>
public partial class App : Application
{
    private const string InstanceName = "BMSWatcher.SingleInstance";

    /// <summary>Readings older than this are shown as stale. Each allows for a missed reading.</summary>
    private static readonly TimeSpan LiveMaxAge = TimeSpan.FromSeconds(10);
    private static readonly TimeSpan BackgroundMaxAge = TimeSpan.FromSeconds(150);

    private readonly SettingsStore _store = new(SettingsStore.DefaultPath);
    private readonly BatteryMonitor _monitor = new(new BleBatteryConnector());
    private readonly TimeEstimator _estimator = new();
    private readonly LowChargeAlert _alert = new();

    private EventWaitHandle? _showRequest;
    private AppSettings _settings = new();
    private WidgetWindow _widget = null!;
    private TrayIcon _tray = null!;
    private SettingsWindow? _settingsWindow;
    private BatteryReading? _reading;
    private string? _error;
    private bool _paused;
    private bool _choosing;
    private bool _exiting;

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        _showRequest = new EventWaitHandle(false, EventResetMode.AutoReset, InstanceName, out var isFirst);
        if (!isFirst)
        {
            _showRequest.Set(); // ask the running copy to show itself
            Shutdown();
            return;
        }

        _settings = _store.Load();
        Autostart.Refresh();

        _widget = new WidgetWindow { Opacity = _settings.Opacity };
        _widget.Place(_settings.WindowLeft, _settings.WindowTop);
        _widget.Moved += position => Save(_settings with { WindowLeft = position.X, WindowTop = position.Y });
        _widget.Closing += OnWidgetClosing;

        _tray = new TrayIcon();
        _tray.ToggleWindow += ToggleWidget;
        _tray.TogglePause += TogglePause;
        _tray.OpenSettings += OpenSettings;
        _tray.ToggleAutostart += () => Autostart.IsEnabled = !Autostart.IsEnabled;
        _tray.Exit += ExitAsync;

        _monitor.ReadingReceived += reading => Dispatcher.BeginInvoke(() => OnReading(reading));
        _monitor.ReadFailed += error => Dispatcher.BeginInvoke(() => OnReadFailed(error));
        _monitor.Start();

        ThreadPool.RegisterWaitForSingleObject(
            _showRequest, (_, _) => Dispatcher.BeginInvoke(ShowWidget), null, Timeout.Infinite, executeOnlyOnce: false);

        var clock = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
        clock.Tick += (_, _) => Render(); // keeps the age of stale values moving
        clock.Start();

        if (!e.Args.Contains(Autostart.TrayOnlyArgument))
            _widget.Show();
        Refresh();

        if (_settings.Battery is null)
            ChooseBattery();
    }

    private void OnReading(BatteryReading reading)
    {
        if (_paused || _choosing || _exiting)
            return;
        _reading = reading;
        _error = null;
        _estimator.Add(reading);
        if (_alert.ShouldNotify(reading.ChargePercent, _settings.LowChargePercent))
        {
            var estimate = Display.Estimate(_estimator.Estimate(_settings.ReservePercent));
            _tray.Notify($"Battery at {reading.ChargePercent}%", $"{Display.Power(reading)}, {estimate}");
        }
        Render();
    }

    private void OnReadFailed(Exception error)
    {
        _error = error is IOException or TimeoutException ? error.Message : "Cannot reach the battery.";
        Render();
    }

    /// <summary>Applies the current state to the monitor, then redraws.</summary>
    private void Refresh()
    {
        var mode = _paused || _choosing ? MonitorMode.Paused
            : _widget.IsVisible ? MonitorMode.Live
            : MonitorMode.Background;
        _monitor.Configure(_settings.Battery, mode);
        Render();
    }

    private void Render()
    {
        if (_exiting)
            return;

        var status = _settings.Battery is null ? "No battery chosen"
            : _paused ? "Paused"
            : _error is not null ? "Reconnecting…"
            : "Connecting…";

        if (_reading is null)
        {
            _widget.Display(new WidgetContent("–", "", status, "", 0, null));
            _tray.Update("–", null, $"BMSWatcher: {_error ?? status}", _widget.IsVisible, _paused);
            return;
        }

        var age = DateTimeOffset.UtcNow - _reading.Time;
        var current = _error is null && !_paused && age <= (_widget.IsVisible ? LiveMaxAge : BackgroundMaxAge);
        var estimate = Display.Estimate(_estimator.Estimate(_settings.ReservePercent));
        var power = Display.Power(_reading);
        ChargeLevel? level = current ? Display.Level(_reading.ChargePercent, _settings.LowChargePercent) : null;

        _widget.Display(new WidgetContent(
            $"{_reading.ChargePercent}%",
            current ? Display.Capacity(_reading) : _paused ? $"Paused, {Display.Age(age)}" : Display.Age(age),
            power, estimate, _reading.ChargePercent, level));
        _tray.Update(
            _reading.ChargePercent.ToString(), level,
            current ? $"{_reading.ChargePercent}%, {power}, {estimate}"
                : $"{_reading.ChargePercent}% {Display.Age(age)}. {_error ?? status}",
            _widget.IsVisible, _paused);
    }

    private void ShowWidget()
    {
        if (_exiting)
            return;
        _widget.Show();
        Refresh();
    }

    private void ToggleWidget()
    {
        if (_widget.IsVisible)
            _widget.Hide();
        else
            _widget.Show();
        Refresh();
    }

    private void OnWidgetClosing(object? sender, CancelEventArgs e)
    {
        if (_exiting)
            return;
        e.Cancel = true; // Alt+F4 hides; only the tray menu exits
        _widget.Hide();
        Refresh();
    }

    private void TogglePause()
    {
        _paused = !_paused;
        _error = null;
        Refresh();
    }

    private void OpenSettings()
    {
        if (_settingsWindow is not null)
        {
            _settingsWindow.Activate();
            return;
        }
        _settingsWindow = new SettingsWindow(_settings);
        _settingsWindow.ChangeBattery += ChooseBattery;
        _settingsWindow.Changed += (low, reserve, opacity) =>
        {
            _settings = _settings with { LowChargePercent = low, ReservePercent = reserve, Opacity = opacity };
            _widget.Opacity = opacity;
            Render();
        };
        _settingsWindow.Closed += (_, _) =>
        {
            _settingsWindow = null;
            Save(_settings);
        };
        _settingsWindow.Show();
        _settingsWindow.Activate();
    }

    private void ChooseBattery()
    {
        if (_choosing)
            return;
        _choosing = true;
        Refresh(); // release the battery so that it shows up in the scan

        var picker = new BatteryPickerWindow { Owner = _settingsWindow };
        if (picker.ShowDialog() == true && picker.Selected is { } battery && !_exiting)
        {
            if (battery.Address != _settings.Battery?.Address)
            {
                _reading = null;
                _estimator.Reset();
                _alert.Reset();
            }
            Save(_settings with { Battery = battery });
            _settingsWindow?.ShowBattery(battery);
        }

        _choosing = false;
        _error = null;
        if (!_exiting)
            Refresh();
    }

    private void Save(AppSettings settings)
    {
        _settings = settings;
        try
        {
            _store.Save(settings);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            if (!_exiting)
                _tray.Notify("Settings were not saved", e.Message);
        }
    }

    private async void ExitAsync()
    {
        if (_exiting)
            return;
        _exiting = true;
        Save(_settings);
        _tray.Dispose();
        await _monitor.DisposeAsync(); // lets go of the battery cleanly
        Shutdown();
    }
}
