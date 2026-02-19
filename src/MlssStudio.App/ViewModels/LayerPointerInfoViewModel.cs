using System.Globalization;

namespace MlssStudio.App.ViewModels;

public sealed class LayerPointerInfoViewModel
{
    public LayerPointerInfoViewModel(string slot, short pointerId, IReadOnlyList<int> referencedRoomIds)
    {
        Slot = slot;
        PointerId = pointerId;

        var unsignedId = (ushort)pointerId;
        PointerHex = $"0x{unsignedId:X4}";
        PointerDec = unsignedId.ToString(CultureInfo.InvariantCulture);
        DisplayText = $"{Slot}:{PointerHex}";

        ReferencedRoomIds = referencedRoomIds;
        ReferencedRoomsText = referencedRoomIds.Count == 0
            ? "none"
            : string.Join(", ", referencedRoomIds.Select(id => id.ToString("000", CultureInfo.InvariantCulture)));
        IsShared = referencedRoomIds.Count > 0;

        TooltipText = $"{Slot} pointer\nHex: {PointerHex}\nDec: {PointerDec}\nReferenced by: {ReferencedRoomsText}";
    }

    public string Slot { get; }

    public short PointerId { get; }

    public string PointerHex { get; }

    public string PointerDec { get; }

    public string DisplayText { get; }

    public IReadOnlyList<int> ReferencedRoomIds { get; }

    public string ReferencedRoomsText { get; }

    public bool IsShared { get; }

    public string TooltipText { get; }
}

