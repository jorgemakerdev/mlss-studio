using MlssStudio.Core.IO;
using MlssStudio.Core.Profiles;

namespace MlssStudio.Core.Models;

public sealed class RoomSession
{
    private byte[] _lastSavedBytes = [];

    public required RomDocument Document { get; init; }

    public required GameProfile Profile { get; init; }

    public required RoomModuleState State { get; set; }

    public required byte[] LastSavedBytes
    {
        get => (byte[])_lastSavedBytes.Clone();
        set => _lastSavedBytes = (byte[])value.Clone();
    }

    internal ReadOnlySpan<byte> LastSavedSpan => _lastSavedBytes;
}
