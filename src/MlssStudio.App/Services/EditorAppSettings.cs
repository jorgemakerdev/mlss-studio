namespace MlssStudio.App.Services;

public sealed class EditorAppSettings
{
    public string? BaseRomPath { get; set; }

    public string? BaseRomMd5 { get; set; }

    public string? BaseRomSha256 { get; set; }

    public string? MgbaExecutablePath { get; set; }

    public string? MgbaSaveStatePath { get; set; }

    public List<string> RecentProjectPaths { get; set; } = [];
}
