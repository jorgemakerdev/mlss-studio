namespace MlssStudio.Core.Models;

public sealed class WarpEntry
{
    public int Index { get; set; }

    public byte X1 { get; set; }

    public byte Y1 { get; set; }

    public byte X2 { get; set; }

    public byte Y2 { get; set; }

    public int Data1Raw { get; set; }

    public int Data2Raw { get; set; }

    public int TriggerSide
    {
        get => Data1Raw & 0x1;
        set => Data1Raw = (Data1Raw & ~0x1) | (value & 0x1);
    }

    public int WarpFrom
    {
        get => (Data1Raw & 0xE) >> 1;
        set => Data1Raw = (Data1Raw & ~0xE) | ((value & 0x7) << 1);
    }

    public int WarpTo
    {
        get => (Data1Raw & 0x10) >> 4;
        set => Data1Raw = (Data1Raw & ~0x10) | ((value & 0x1) << 4);
    }

    public int WarpMode
    {
        get => (Data1Raw & 0x20) >> 5;
        set => Data1Raw = (Data1Raw & ~0x20) | ((value & 0x1) << 5);
    }

    public int WarpFlags
    {
        get => (Data1Raw & 0x7FC0) >> 6;
        set => Data1Raw = (Data1Raw & ~0x7FC0) | ((value & 0x1FF) << 6);
    }

    public int DestinationRoom
    {
        get => (Data1Raw >> 24) & 0xFF;
        set => Data1Raw = (Data1Raw & 0x00FFFFFF) | ((value & 0xFF) << 24);
    }

    public int DestinationX
    {
        get => Data2Raw & 0xFF;
        set => Data2Raw = (Data2Raw & ~0xFF) | (value & 0xFF);
    }

    public int DestinationY
    {
        get => (Data2Raw & 0xF00) >> 8;
        set => Data2Raw = (Data2Raw & ~0xF00) | ((value & 0xF) << 8);
    }

    public int DestinationZ
    {
        get => (Data2Raw & 0xF000) >> 12;
        set => Data2Raw = (Data2Raw & ~0xF000) | ((value & 0xF) << 12);
    }

    public bool ExtraFlag
    {
        get => ((Data2Raw >> 16) & 0x1) != 0;
        set => Data2Raw = value ? (Data2Raw | (1 << 16)) : (Data2Raw & ~(1 << 16));
    }

    public bool IsTerminator
    {
        get => ((Data2Raw >> 17) & 0x1) != 0;
        set => Data2Raw = value ? (Data2Raw | (1 << 17)) : (Data2Raw & ~(1 << 17));
    }

    public WarpEntry Clone()
    {
        return (WarpEntry)MemberwiseClone();
    }
}
