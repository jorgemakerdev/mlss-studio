namespace MlssStudio.Core.Projects;

public sealed class MlssProjectManifest
{
    public const int CurrentSchemaVersion = 1;

    public int SchemaVersion { get; set; } = CurrentSchemaVersion;

    public string ProfileId { get; set; } = "MLSS_US_A88E";

    public string BaseRomMd5 { get; set; } = string.Empty;

    public string BaseRomSha256 { get; set; } = string.Empty;

    public bool CompatibilityOverride { get; set; }

    public string WorkingRomRelativePath { get; set; } = "rom/working.gba";

    public string WorkingRomSha256 { get; set; } = string.Empty;

    public Dictionary<int, RoomDebugSpawn> DebugSpawns { get; set; } = [];
}
