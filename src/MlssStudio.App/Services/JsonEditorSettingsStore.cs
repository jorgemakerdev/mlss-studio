using System.Text.Json;

namespace MlssStudio.App.Services;

public sealed class JsonEditorSettingsStore : IEditorSettingsStore
{
    private static readonly JsonSerializerOptions SerializerOptions = new()
    {
        WriteIndented = true
    };

    private readonly string _settingsFilePath;

    public JsonEditorSettingsStore(string? settingsDirectory = null)
    {
        var baseDirectory = settingsDirectory;
        if (string.IsNullOrWhiteSpace(baseDirectory))
        {
            baseDirectory = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "MlssStudio");
        }

        _settingsFilePath = Path.Combine(baseDirectory, "settings.json");
    }

    public EditorAppSettings Load()
    {
        if (!File.Exists(_settingsFilePath))
        {
            return new EditorAppSettings();
        }

        try
        {
            var json = File.ReadAllText(_settingsFilePath);
            return JsonSerializer.Deserialize<EditorAppSettings>(json, SerializerOptions) ?? new EditorAppSettings();
        }
        catch (IOException)
        {
            return new EditorAppSettings();
        }
        catch (JsonException)
        {
            return new EditorAppSettings();
        }
        catch (UnauthorizedAccessException)
        {
            return new EditorAppSettings();
        }
    }

    public void Save(EditorAppSettings settings)
    {
        ArgumentNullException.ThrowIfNull(settings);

        var directory = Path.GetDirectoryName(_settingsFilePath);
        if (string.IsNullOrWhiteSpace(directory))
        {
            throw new InvalidOperationException("Settings directory path is invalid.");
        }

        Directory.CreateDirectory(directory);
        var json = JsonSerializer.Serialize(settings, SerializerOptions);
        var tempPath = Path.Combine(directory, $".settings.{Guid.NewGuid():N}.tmp");
        try
        {
            using (var stream = new FileStream(tempPath, FileMode.CreateNew, FileAccess.Write, FileShare.None, 16 * 1024, FileOptions.WriteThrough))
            using (var writer = new StreamWriter(stream))
            {
                writer.Write(json);
                writer.Flush();
                stream.Flush(flushToDisk: true);
            }

            if (File.Exists(_settingsFilePath))
            {
                File.Replace(tempPath, _settingsFilePath, destinationBackupFileName: null, ignoreMetadataErrors: true);
            }
            else
            {
                File.Move(tempPath, _settingsFilePath);
            }
        }
        finally
        {
            if (File.Exists(tempPath))
            {
                File.Delete(tempPath);
            }
        }
    }
}
