namespace MlssStudio.App.Services;

public interface IMgbaLaunchService
{
    MgbaLaunchResult LaunchOrActivate(MgbaLaunchRequest request);

    string? GetTrackedProcessFailureMessage();
}
