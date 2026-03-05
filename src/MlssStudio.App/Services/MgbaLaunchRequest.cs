namespace MlssStudio.App.Services;

public sealed class MgbaLaunchRequest
{
    public required string MgbaPath { get; init; }

    public required string SaveStatePath { get; init; }

    public required string RomPath { get; init; }

    public required int RoomIndex { get; init; }
}
