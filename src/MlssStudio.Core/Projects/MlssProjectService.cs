using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using MlssStudio.Core.IO;
using MlssStudio.Core.Profiles;

namespace MlssStudio.Core.Projects;

public sealed class MlssProjectService : IMlssProjectService
{
    public const string KnownA88EMd5 = "4b1a5897d89d9e74ec7f630eefdfd435";
    public const string ManifestFileName = "project.mlssproj";

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        WriteIndented = true
    };

    public RomCompatibilityResult InspectBaseRom(string romPath)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(romPath);
        var fullPath = Path.GetFullPath(romPath);
        var bytes = File.ReadAllBytes(fullPath);
        var md5 = Convert.ToHexString(MD5.HashData(bytes)).ToLowerInvariant();
        var sha256 = RomDocument.ComputeSha256(bytes);
        var isA88E = MlssUsA88EProfile.Instance.IsSupportedRom(bytes);
        var known = isA88E && string.Equals(md5, KnownA88EMd5, StringComparison.OrdinalIgnoreCase);

        return new RomCompatibilityResult
        {
            IsA88E = isA88E,
            IsKnownCleanRom = known,
            Md5 = md5,
            Sha256 = sha256,
            Length = bytes.LongLength,
            Message = known
                ? "Known clean A88E ROM detected."
                : isA88E
                    ? "The ROM has an A88E header, but its MD5 is not the known clean revision."
                    : "The selected file is not a supported A88E ROM."
        };
    }

    public MlssProject Create(string baseRomPath, string projectDirectory, bool allowHashMismatch = false)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(projectDirectory);
        var compatibility = InspectBaseRom(baseRomPath);
        if (!compatibility.IsA88E)
        {
            throw new NotSupportedException(compatibility.Message);
        }

        if (!compatibility.IsKnownCleanRom && !allowHashMismatch)
        {
            throw new InvalidOperationException("ROM hash mismatch. Explicit compatibility override is required.");
        }

        var root = Path.GetFullPath(projectDirectory);
        Directory.CreateDirectory(root);
        var manifestPath = Path.Combine(root, ManifestFileName);
        if (File.Exists(manifestPath))
        {
            throw new IOException($"A project already exists at '{manifestPath}'.");
        }

        var romDirectory = Path.Combine(root, "rom");
        Directory.CreateDirectory(romDirectory);
        var workingRomPath = Path.Combine(romDirectory, "working.gba");
        if (File.Exists(workingRomPath))
        {
            throw new IOException($"The working ROM already exists at '{workingRomPath}'.");
        }

        var tempRomPath = Path.Combine(romDirectory, $".working.{Guid.NewGuid():N}.tmp");
        try
        {
            File.Copy(Path.GetFullPath(baseRomPath), tempRomPath, overwrite: false);
            File.Move(tempRomPath, workingRomPath);
        }
        finally
        {
            if (File.Exists(tempRomPath))
            {
                File.Delete(tempRomPath);
            }
        }

        var manifest = new MlssProjectManifest
        {
            BaseRomMd5 = compatibility.Md5,
            BaseRomSha256 = compatibility.Sha256,
            CompatibilityOverride = !compatibility.IsKnownCleanRom,
            WorkingRomSha256 = compatibility.Sha256
        };

        var project = new MlssProject
        {
            ManifestPath = manifestPath,
            RootDirectory = root,
            WorkingRomPath = workingRomPath,
            Manifest = manifest
        };

        WriteProjectGitIgnore(root);
        SaveManifest(project);
        return project;
    }

    public MlssProject Open(string manifestPath)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(manifestPath);
        var fullManifestPath = Path.GetFullPath(manifestPath);
        var root = Path.GetDirectoryName(fullManifestPath)
            ?? throw new InvalidOperationException("Project manifest directory is invalid.");
        var json = File.ReadAllText(fullManifestPath);
        var manifest = JsonSerializer.Deserialize<MlssProjectManifest>(json, JsonOptions)
            ?? throw new InvalidDataException("Project manifest is empty.");

        if (manifest.SchemaVersion != MlssProjectManifest.CurrentSchemaVersion)
        {
            throw new NotSupportedException($"Unsupported project schema version {manifest.SchemaVersion}.");
        }

        if (!string.Equals(manifest.ProfileId, MlssUsA88EProfile.Instance.Id, StringComparison.Ordinal))
        {
            throw new NotSupportedException($"Unsupported project profile '{manifest.ProfileId}'.");
        }

        var workingRomPath = ResolveContainedPath(root, manifest.WorkingRomRelativePath);
        if (!File.Exists(workingRomPath))
        {
            throw new FileNotFoundException("Project working ROM was not found.", workingRomPath);
        }

        var compatibility = InspectBaseRom(workingRomPath);
        if (!compatibility.IsA88E)
        {
            throw new InvalidDataException("Project working ROM no longer has a valid A88E structure.");
        }

        return new MlssProject
        {
            ManifestPath = fullManifestPath,
            RootDirectory = root,
            WorkingRomPath = workingRomPath,
            Manifest = manifest
        };
    }

    public void SaveManifest(MlssProject project)
    {
        ArgumentNullException.ThrowIfNull(project);
        var json = JsonSerializer.Serialize(project.Manifest, JsonOptions);
        WriteTextAtomic(project.ManifestPath, json);
    }

    public void RefreshWorkingRomHash(MlssProject project)
    {
        project.Manifest.WorkingRomSha256 = RomDocument.ComputeSha256(File.ReadAllBytes(project.WorkingRomPath));
        SaveManifest(project);
    }

    private static string ResolveContainedPath(string root, string relativePath)
    {
        if (string.IsNullOrWhiteSpace(relativePath) || Path.IsPathRooted(relativePath))
        {
            throw new InvalidDataException("Project working ROM path must be relative.");
        }

        var rootFull = Path.GetFullPath(root).TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar;
        var candidate = Path.GetFullPath(Path.Combine(rootFull, relativePath));
        if (!candidate.StartsWith(rootFull, StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidDataException("Project working ROM path escapes the project directory.");
        }

        return candidate;
    }

    private static void WriteProjectGitIgnore(string root)
    {
        var path = Path.Combine(root, ".gitignore");
        if (File.Exists(path))
        {
            return;
        }

        WriteTextAtomic(path, "*.gba\r\n*.gba.bak\r\n*.ss?\r\n*.ss??\r\n");
    }

    private static void WriteTextAtomic(string path, string content)
    {
        var directory = Path.GetDirectoryName(path)
            ?? throw new InvalidOperationException("Destination directory is invalid.");
        Directory.CreateDirectory(directory);
        var tempPath = Path.Combine(directory, $".{Path.GetFileName(path)}.{Guid.NewGuid():N}.tmp");
        try
        {
            using (var stream = new FileStream(tempPath, FileMode.CreateNew, FileAccess.Write, FileShare.None, 16 * 1024, FileOptions.WriteThrough))
            using (var writer = new StreamWriter(stream, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false)))
            {
                writer.Write(content);
                writer.Flush();
                stream.Flush(flushToDisk: true);
            }

            if (File.Exists(path))
            {
                File.Replace(tempPath, path, destinationBackupFileName: null, ignoreMetadataErrors: true);
            }
            else
            {
                File.Move(tempPath, path);
            }
        }
        finally
        {
            if (File.Exists(tempPath))
            {
                File.Delete(tempPath);
            }
        }
    }
}
