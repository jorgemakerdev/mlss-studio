namespace MlssStudio.App.Services;

public sealed class MgbaLaunchResult
{
    public required MgbaLaunchOutcome Outcome { get; init; }

    public required string StatusMessage { get; init; }
}
