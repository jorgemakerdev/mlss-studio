namespace MlssStudio.Tests;

public sealed class ArchitectureBoundaryTests
{
    [Fact]
    public void AppProject_DoesNotUseLowLevelRomIoApis()
    {
        var root = FindRepoRoot();
        var appDir = Path.Combine(root, "src", "MlssStudio.App");
        Assert.True(Directory.Exists(appDir), "App project directory not found.");

        var files = Directory.GetFiles(appDir, "*.cs", SearchOption.AllDirectories)
            .Where(file => !file.Contains("\\obj\\", StringComparison.OrdinalIgnoreCase) &&
                           !file.Contains("\\bin\\", StringComparison.OrdinalIgnoreCase))
            .ToArray();

        Assert.NotEmpty(files);

        var disallowedTokens = new[]
        {
            "new RomAccessor(",
            "IRomAccessor",
            ".ReadInt16(",
            ".ReadInt32(",
            ".WriteByte(",
            ".WriteInt16(",
            ".WriteInt32(",
            "ToFileOffset("
        };

        foreach (var file in files)
        {
            var text = File.ReadAllText(file);
            foreach (var token in disallowedTokens)
            {
                Assert.DoesNotContain(token, text, StringComparison.Ordinal);
            }
        }
    }

    private static string FindRepoRoot()
    {
        var current = AppContext.BaseDirectory;
        while (!string.IsNullOrWhiteSpace(current))
        {
            if (File.Exists(Path.Combine(current, "MlssStudio.sln")))
            {
                return current;
            }

            current = Directory.GetParent(current)?.FullName ?? string.Empty;
        }

        throw new InvalidOperationException("Could not locate repository root.");
    }
}
