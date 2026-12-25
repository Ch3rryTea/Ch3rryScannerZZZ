using System.Text.Json;

namespace ZzzScanner.Core;

public sealed record SettingsLoadResult(AppSettings Settings, string? WarningMessage);

public sealed class SettingsStore
{
    private static readonly JsonSerializerOptions SerializerOptions = new()
    {
        WriteIndented = true,
    };

    private readonly string _filePath;

    public SettingsStore(string filePath)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(filePath);
        _filePath = filePath;
    }

    public string FilePath => _filePath;

    public SettingsLoadResult Load()
    {
        if (!File.Exists(_filePath))
        {
            return new SettingsLoadResult(new AppSettings(), null);
        }

        try
        {
            string json = File.ReadAllText(_filePath);
            AppSettings? parsed = JsonSerializer.Deserialize<AppSettings>(json, SerializerOptions);
            if (parsed is null)
            {
                return new SettingsLoadResult(
                    new AppSettings(),
                    $"Settings file '{_filePath}' was empty; defaults loaded.");
            }

            return new SettingsLoadResult(parsed.Normalized(), null);
        }
        catch (JsonException ex)
        {
            return new SettingsLoadResult(
                new AppSettings(),
                $"Failed to parse settings file '{_filePath}': {ex.Message}. Defaults loaded.");
        }
        catch (IOException ex)
        {
            return new SettingsLoadResult(
                new AppSettings(),
                $"Failed to read settings file '{_filePath}': {ex.Message}. Defaults loaded.");
        }
        catch (UnauthorizedAccessException ex)
        {
            return new SettingsLoadResult(
                new AppSettings(),
                $"Access denied reading settings file '{_filePath}': {ex.Message}. Defaults loaded.");
        }
    }

    public void Save(AppSettings settings)
    {
        ArgumentNullException.ThrowIfNull(settings);

        string? directory = Path.GetDirectoryName(_filePath);
        if (!string.IsNullOrEmpty(directory))
        {
            Directory.CreateDirectory(directory);
        }

        string json = JsonSerializer.Serialize(settings.Normalized(), SerializerOptions);
        string tempPath = $"{_filePath}.{Guid.NewGuid():N}.tmp";
        try
        {
            File.WriteAllText(tempPath, json);
            File.Move(tempPath, _filePath, overwrite: true);
        }
        catch
        {
            TryDeleteTempFile(tempPath);
            throw;
        }
    }

    private static void TryDeleteTempFile(string tempPath)
    {
        try
        {
            if (File.Exists(tempPath))
            {
                File.Delete(tempPath);
            }
        }
        catch (IOException)
        {
            // Best-effort cleanup of failed temp write.
        }
        catch (UnauthorizedAccessException)
        {
            // Best-effort cleanup of failed temp write.
        }
    }
}
