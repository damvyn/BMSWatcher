using System.Collections.ObjectModel;
using System.Windows;
using System.Windows.Controls;
using BMSWatcher.Core;

namespace BMSWatcher.App;

/// <summary>Lists nearby JBD batteries. The caller must release the battery first: a connected one does not advertise.</summary>
public partial class BatteryPickerWindow : Window
{
    private readonly ObservableCollection<BatteryDevice> _found = [];
    private readonly BatteryScanner _scanner = new();

    public BatteryDevice? Selected => Batteries.SelectedItem as BatteryDevice;

    public BatteryPickerWindow()
    {
        InitializeComponent();
        Batteries.ItemsSource = _found;
        Status.Text = "Searching… If your battery does not appear, close its phone app and move closer.";

        _scanner.Found += device => Dispatcher.BeginInvoke(() => Add(device));
        _scanner.Failed += () => Dispatcher.BeginInvoke(ShowBluetoothError);
        Loaded += (_, _) =>
        {
            try { _scanner.Start(); }
            catch (Exception) { ShowBluetoothError(); }
        };
        Closed += (_, _) => _scanner.Dispose();
    }

    private void ShowBluetoothError() =>
        Status.Text = "Bluetooth is off or unavailable. Turn it on, then open this window again.";

    private void Add(BatteryDevice device)
    {
        for (var i = 0; i < _found.Count; i++)
        {
            if (_found[i].Address != device.Address)
                continue;
            if (_found[i] != device) // its name arrived later
            {
                var selected = Batteries.SelectedIndex;
                _found[i] = device;
                Batteries.SelectedIndex = selected;
            }
            return;
        }
        _found.Add(device);
        if (_found.Count == 1)
            Batteries.SelectedIndex = 0;
    }

    private void OnSelectionChanged(object sender, SelectionChangedEventArgs e) => Use.IsEnabled = Selected is not null;

    private void OnUse(object sender, RoutedEventArgs e) => DialogResult = true;
}
