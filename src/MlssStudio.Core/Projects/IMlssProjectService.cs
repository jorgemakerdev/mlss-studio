namespace MlssStudio.Core.Projects;

public interface IMlssProjectService
{
    RomCompatibilityResult InspectBaseRom(string romPath);

    MlssProject Create(string baseRomPath, string projectDirectory, bool allowHashMismatch = false);

    MlssProject Open(string manifestPath);

    void SaveManifest(MlssProject project);

    void RefreshWorkingRomHash(MlssProject project);
}
