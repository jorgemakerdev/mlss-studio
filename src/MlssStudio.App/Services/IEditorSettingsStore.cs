namespace MlssStudio.App.Services;

public interface IEditorSettingsStore
{
    EditorAppSettings Load();

    void Save(EditorAppSettings settings);
}
