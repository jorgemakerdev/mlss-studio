namespace MlssStudio.App.Services;

public enum MgbaLaunchOutcome
{
    Launched,
    ActivatedExisting,
    NeedsExecutablePath,
    NeedsSaveStatePath,
    BlockedDirtySession,
    BlockedNoSession,
    BlockedNoRoom,
    Failed
}
