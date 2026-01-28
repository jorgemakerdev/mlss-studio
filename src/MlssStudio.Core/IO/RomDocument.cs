using System.Security.Cryptography;

namespace MlssStudio.Core.IO;

public sealed class RomDocument
{
    private readonly byte[] _originalBytes;
    private string _expectedOnDiskSha256;

    private RomDocument(string path, byte[] originalBytes)
    {
        Path = path;
        _originalBytes = originalBytes;
        _expectedOnDiskSha256 = ComputeSha256(originalBytes);
    }

    public string Path { get; }

    public ReadOnlyMemory<byte> OriginalBytes => _originalBytes;

    public static RomDocument Load(string path)
    {
        if (!File.Exists(path))
        {
            throw new FileNotFoundException("ROM file not found.", path);
        }

        return new RomDocument(path, File.ReadAllBytes(path));
    }

    public byte[] CloneOriginalBytes() => (byte[])_originalBytes.Clone();

    [Obsolete("Use ComputeSha256 for integrity checks.")]
    public string ComputeSha1(byte[] bytes)
    {
        using var sha1 = SHA1.Create();
        var hash = sha1.ComputeHash(bytes);
        return Convert.ToHexString(hash).ToLowerInvariant();
    }

    public RomSaveResult SaveTransactional(byte[] outputBytes, string? outputPath = null)
    {
        ArgumentNullException.ThrowIfNull(outputBytes);
        if (outputBytes.Length != _originalBytes.Length)
        {
            throw new InvalidOperationException($"ROM size changed from {_originalBytes.Length} to {outputBytes.Length} bytes. Save was blocked.");
        }

        var targetPath = outputPath ?? Path;
        var targetDirectory = System.IO.Path.GetDirectoryName(targetPath);
        if (string.IsNullOrWhiteSpace(targetDirectory))
        {
            throw new InvalidOperationException("Target path directory is invalid.");
        }

        targetPath = System.IO.Path.GetFullPath(targetPath);
        targetDirectory = System.IO.Path.GetDirectoryName(targetPath);
        Directory.CreateDirectory(targetDirectory!);
        var tempPath = System.IO.Path.Combine(
            targetDirectory!,
            $".{System.IO.Path.GetFileName(targetPath)}.{Guid.NewGuid():N}.tmp");
        var backupPath = targetPath + ".bak";
        var targetExisted = File.Exists(targetPath);
        var replacedExistingTarget = false;
        var createdNewTarget = false;

        if (targetExisted)
        {
            var currentHash = ComputeSha256(File.ReadAllBytes(targetPath));
            if (string.Equals(targetPath, System.IO.Path.GetFullPath(Path), StringComparison.OrdinalIgnoreCase) &&
                !string.Equals(currentHash, _expectedOnDiskSha256, StringComparison.OrdinalIgnoreCase))
            {
                throw new IOException("The working ROM changed on disk after it was opened. Reload the project before saving.");
            }
        }

        try
        {
            using (var stream = new FileStream(
                       tempPath,
                       FileMode.CreateNew,
                       FileAccess.Write,
                       FileShare.None,
                       bufferSize: 1024 * 128,
                       options: FileOptions.WriteThrough))
            {
                stream.Write(outputBytes);
                stream.Flush(flushToDisk: true);
            }

            if (targetExisted)
            {
                File.Replace(tempPath, targetPath, backupPath, ignoreMetadataErrors: true);
                replacedExistingTarget = true;
            }
            else
            {
                File.Move(tempPath, targetPath);
                createdNewTarget = true;
            }

            var persisted = File.ReadAllBytes(targetPath);
            if (!persisted.AsSpan().SequenceEqual(outputBytes))
            {
                throw new IOException("Saved ROM verification failed.");
            }

            var sha256 = ComputeSha256(persisted);
            if (string.Equals(targetPath, System.IO.Path.GetFullPath(Path), StringComparison.OrdinalIgnoreCase))
            {
                _expectedOnDiskSha256 = sha256;
            }

            return new RomSaveResult
            {
                TargetPath = targetPath,
                BackupPath = File.Exists(backupPath) ? backupPath : string.Empty,
                Sha256 = sha256,
                BytesWritten = outputBytes.Length
            };
        }
        catch (Exception saveError)
        {
            try
            {
                if (replacedExistingTarget && File.Exists(backupPath))
                {
                    File.Copy(backupPath, targetPath, overwrite: true);
                }
                else if (createdNewTarget && File.Exists(targetPath))
                {
                    File.Delete(targetPath);
                }
            }
            catch (Exception restoreError)
            {
                throw new IOException(
                    "ROM save failed and the previous file could not be restored automatically.",
                    new AggregateException(saveError, restoreError));
            }

            throw;
        }
        finally
        {
            if (File.Exists(tempPath))
            {
                File.Delete(tempPath);
            }
        }
    }

    public static string ComputeSha256(ReadOnlySpan<byte> bytes)
    {
        return Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant();
    }
}
