namespace MlssStudio.Core.Models;

public sealed class RoomNameEntry
{
    public int Index { get; init; }

    public string Text { get; set; } = string.Empty;

    public int TextOffset { get; init; }

    public int MaxLengthBytes { get; init; }

    public bool Writable => TextOffset > 0 && MaxLengthBytes > 0;

    public RoomNameEntry Clone()
    {
        return (RoomNameEntry)MemberwiseClone();
    }
}
