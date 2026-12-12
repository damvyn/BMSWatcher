using System.Text.Json;

namespace BMSWatcher.Core;

/// <param name="Address">Bluetooth address; identifies the battery.</param>
/// <param name="IsRandomAddress">Bluetooth address type, needed to connect without scanning first.</param>
public sealed record BatteryDevice(ulong Address, bool IsRandomAddress, string Name)
{
    public override string ToString() => Name; // what screen readers announce in the battery list
}

public sealed record AppSettings
{
    public BatteryDevice? Battery { get; init; }
    public int LowChargePercent { get; init; } = 20;
    public int ReservePercent { get; init; }
    public double Opacity { get; init; } = 0.9;
    public double? WindowLeft { get; init; }
    public double? WindowTop { get; init; }

    public AppSettings Clamped() => this with
    {
        LowChargePercent = Math.Clamp(LowChargePercent, 1, 90),
        ReservePercent = Math.Clamp(ReservePercent, 0, 90),
        Opacity = double.IsFinite(Opacity) ? Math.Clamp(Opacity, 0.3, 1) : 0.9,
    };
}

public sealed class SettingsStore(string path)
{
    private static readonly JsonSerializerOptions Options = new() { WriteIndented = true };

    public static string DefaultPath => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "BMSWatcher", "settings.json");

    /// <summary>
    /// Returns defaults when the file is missing or unreadable. The next save replaces the file, so one that does not
    /// parse is first copied to settings.json.bad.
    /// </summary>
    public AppSettings Load()
    {
        try
        {
            return (JsonSerializer.Deserialize<AppSettings>(File.ReadAllText(path)) ?? new AppSettings()).Clamped();
        }
        catch (Exception e) when (e is IOException or JsonException or UnauthorizedAccessException)
        {
            if (e is JsonException)
                KeepCopy();
            return new AppSettings();
        }
    }

    private void KeepCopy()
    {
        try { File.Copy(path, path + ".bad", overwrite: true); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { /* defaults still work */ }
    }

    public void Save(AppSettings settings)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        var temp = path + ".tmp"; // replace in one step so a crash cannot leave half a file
        File.WriteAllText(temp, JsonSerializer.Serialize(settings, Options));
        File.Move(temp, path, overwrite: true);
    }
}
