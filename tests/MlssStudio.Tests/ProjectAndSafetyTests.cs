using System.Text;
using System.Text.Json;
using MlssStudio.Core.Codecs;
using MlssStudio.Core.IO;
using MlssStudio.Core.Projects;
using MlssStudio.Core.Undo;

namespace MlssStudio.Tests;

public sealed class ProjectAndSafetyTests
{
    [Fact]
    public void ProjectService_CreatesWorkingCopyAndManifestWithoutEmbeddingRomBytes()
    {
        var root = CreateTempDirectory();
        try
        {
            var baseRom = Path.Combine(root, "base.gba");
            var bytes = CreateA88ERomStub();
            File.WriteAllBytes(baseRom, bytes);
            var projectDirectory = Path.Combine(root, "project");
            var service = new MlssProjectService();

            var project = service.Create(baseRom, projectDirectory, allowHashMismatch: true);

            Assert.Equal(bytes, File.ReadAllBytes(project.WorkingRomPath));
            Assert.True(File.Exists(project.ManifestPath));
            Assert.True(File.Exists(Path.Combine(projectDirectory, ".gitignore")));
            var manifestText = File.ReadAllText(project.ManifestPath);
            Assert.DoesNotContain(Convert.ToBase64String(bytes), manifestText, StringComparison.Ordinal);
            Assert.Contains("working.gba", manifestText, StringComparison.Ordinal);
            Assert.True(project.Manifest.CompatibilityOverride);
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public void ProjectService_RejectsWorkingRomPathOutsideProject()
    {
        var root = CreateTempDirectory();
        try
        {
            var projectDirectory = Path.Combine(root, "project");
            Directory.CreateDirectory(projectDirectory);
            var manifestPath = Path.Combine(projectDirectory, MlssProjectService.ManifestFileName);
            var manifest = new MlssProjectManifest { WorkingRomRelativePath = "../outside.gba" };
            File.WriteAllText(manifestPath, JsonSerializer.Serialize(manifest, new JsonSerializerOptions
            {
                PropertyNamingPolicy = JsonNamingPolicy.CamelCase
            }));

            Assert.Throws<InvalidDataException>(() => new MlssProjectService().Open(manifestPath));
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public void RomDocument_SaveTransactional_BlocksSizeChangeAndExternalModification()
    {
        var root = CreateTempDirectory();
        try
        {
            var path = Path.Combine(root, "working.gba");
            File.WriteAllBytes(path, [1, 2, 3, 4]);
            var document = RomDocument.Load(path);

            Assert.Throws<InvalidOperationException>(() => document.SaveTransactional([1, 2, 3]));

            File.WriteAllBytes(path, [9, 9, 9, 9]);
            Assert.Throws<IOException>(() => document.SaveTransactional([4, 3, 2, 1]));
            Assert.Equal(new byte[] { 9, 9, 9, 9 }, File.ReadAllBytes(path));
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public void UndoManager_CheckpointTracksUndoRedoAndDoesNotMergeAcrossSave()
    {
        var manager = new UndoManager(10);
        var value = 0;
        manager.MarkCheckpoint();

        Push(1, "field");
        Assert.False(manager.IsAtCheckpoint);
        manager.Undo();
        Assert.True(manager.IsAtCheckpoint);
        manager.Redo();
        manager.MarkCheckpoint();
        Assert.True(manager.IsAtCheckpoint);

        Push(2, "field");
        manager.Undo();
        Assert.Equal(1, value);
        Assert.True(manager.IsAtCheckpoint);

        void Push(int next, string key)
        {
            var before = value;
            value = next;
            manager.Push(new DelegateUndoAction(() => value = before, () => value = next), key);
        }
    }

    [Theory]
    [InlineData(new byte[] { })]
    [InlineData(new byte[] { 0x00, 0x80 })]
    [InlineData(new byte[] { 0x00, 0x00, 0x00 })]
    [InlineData(new byte[] { 0x00, 0x7F })]
    public void Codec_StrictResultRejectsMalformedStreams(byte[] source)
    {
        var result = new MlssRoomCodec().TryDecompressRoomChunk(source);

        Assert.False(result.Success);
        Assert.False(result.Terminated);
        Assert.NotEmpty(result.Error);
    }

    private static byte[] CreateA88ERomStub()
    {
        var bytes = new byte[0x00980000];
        Encoding.ASCII.GetBytes("MARIO&LUIGIUA88E").CopyTo(bytes, 0xA0);
        return bytes;
    }

    private static string CreateTempDirectory()
    {
        var path = Path.Combine(Path.GetTempPath(), $"mlss-project-tests-{Guid.NewGuid():N}");
        Directory.CreateDirectory(path);
        return path;
    }
}
