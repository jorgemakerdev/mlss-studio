namespace MlssStudio.App.Services;

public sealed class MgbaPlaytestCoordinator
{
    private readonly IEditorSettingsStore _settingsStore;
    private readonly IMgbaLaunchService _launchService;
    private readonly IMgbaGdbClient _gdbClient;

    public MgbaPlaytestCoordinator(
        IEditorSettingsStore settingsStore,
        IMgbaLaunchService launchService,
        IMgbaGdbClient gdbClient)
    {
        _settingsStore = settingsStore;
        _launchService = launchService;
        _gdbClient = gdbClient;
    }

    public MgbaLaunchResult BeginLaunch(
        EditorAppSettings settings,
        string romPath,
        bool hasSession,
        int? roomIndex,
        bool isDirty)
    {
        if (!hasSession)
        {
            return Failure(MgbaLaunchOutcome.BlockedNoSession, "Load a ROM before launching mGBA.");
        }

        if (!roomIndex.HasValue)
        {
            return Failure(MgbaLaunchOutcome.BlockedNoRoom, "Select a room before launching mGBA.");
        }

        if (isDirty)
        {
            return Failure(MgbaLaunchOutcome.BlockedDirtySession, "Save changes before launching mGBA.");
        }

        var mgbaPath = settings.MgbaExecutablePath;
        if (string.IsNullOrWhiteSpace(mgbaPath) || !File.Exists(mgbaPath))
        {
            if (!string.IsNullOrWhiteSpace(settings.MgbaExecutablePath))
            {
                settings.MgbaExecutablePath = null;
                _settingsStore.Save(settings);
            }

            return Failure(MgbaLaunchOutcome.NeedsExecutablePath, "Select mGBA.exe to launch the emulator.");
        }

        var saveStatePath = settings.MgbaSaveStatePath;
        if (string.IsNullOrWhiteSpace(saveStatePath) || !File.Exists(saveStatePath))
        {
            if (!string.IsNullOrWhiteSpace(settings.MgbaSaveStatePath))
            {
                settings.MgbaSaveStatePath = null;
                _settingsStore.Save(settings);
            }

            return Failure(MgbaLaunchOutcome.NeedsSaveStatePath, "Select an mGBA save state before launching the emulator.");
        }

        return _launchService.LaunchOrActivate(new MgbaLaunchRequest
        {
            MgbaPath = mgbaPath,
            SaveStatePath = saveStatePath,
            RomPath = romPath,
            RoomIndex = roomIndex.Value
        });
    }

    public bool TrySetExecutablePath(EditorAppSettings settings, string path)
    {
        if (string.IsNullOrWhiteSpace(path) || !File.Exists(path))
        {
            return false;
        }

        settings.MgbaExecutablePath = path;
        _settingsStore.Save(settings);
        return true;
    }

    public bool TrySetSaveStatePath(EditorAppSettings settings, string path)
    {
        if (string.IsNullOrWhiteSpace(path) || !File.Exists(path))
        {
            return false;
        }

        settings.MgbaSaveStatePath = path;
        _settingsStore.Save(settings);
        return true;
    }

    public Task<MgbaGdbCommandResult> WriteDebugSpawnAndContinueAsync(
        MgbaDebugSpawnRequest request,
        CancellationToken cancellationToken = default) =>
        _gdbClient.WriteDebugSpawnAndContinueAsync(
            request,
            _launchService.GetTrackedProcessFailureMessage,
            cancellationToken);

    private static MgbaLaunchResult Failure(MgbaLaunchOutcome outcome, string message) => new()
    {
        Outcome = outcome,
        StatusMessage = message
    };
}
