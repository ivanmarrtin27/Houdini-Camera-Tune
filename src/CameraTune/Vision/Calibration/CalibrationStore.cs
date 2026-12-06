using System.IO;
using System.Text.Json;

namespace CameraTune.Vision.Calibration;

public static class CalibrationStore
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase
    };

    public static string AppDataDirectory =>
        Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
            "CameraTune");

    public static string CalibrationPath => Path.Combine(AppDataDirectory, "calibration.json");

    public static CalibrationData LoadOrDefault()
    {
        try
        {
            if (!File.Exists(CalibrationPath))
                return CalibrationData.CreateDefault();

            var json = File.ReadAllText(CalibrationPath);
            var data = JsonSerializer.Deserialize<CalibrationData>(json, JsonOptions);
            if (data is null || !data.IsValid)
                return CalibrationData.CreateDefault();
            return data;
        }
        catch
        {
            return CalibrationData.CreateDefault();
        }
    }

    public static bool HasPersistedCalibration()
    {
        try
        {
            if (!File.Exists(CalibrationPath))
                return false;
            var json = File.ReadAllText(CalibrationPath);
            var data = JsonSerializer.Deserialize<CalibrationData>(json, JsonOptions);
            return data is { IsValid: true };
        }
        catch
        {
            return false;
        }
    }

    public static void Save(CalibrationData data)
    {
        Directory.CreateDirectory(AppDataDirectory);
        data.UpdatedAt = DateTimeOffset.UtcNow.ToString("O");
        var json = JsonSerializer.Serialize(data, JsonOptions);
        File.WriteAllText(CalibrationPath, json);
    }
}
