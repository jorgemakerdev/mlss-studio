namespace MlssStudio.App.Services;

public static class RecentProjectHistory
{
    public const int MaximumEntries = 10;

    public static List<string> Normalize(IEnumerable<string>? paths)
    {
        if (paths is null)
        {
            return [];
        }

        var normalized = new List<string>(MaximumEntries);
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var path in paths)
        {
            if (!TryNormalizePath(path, out var fullPath) || !seen.Add(fullPath))
            {
                continue;
            }

            normalized.Add(fullPath);
            if (normalized.Count == MaximumEntries)
            {
                break;
            }
        }

        return normalized;
    }

    public static List<string> Add(IEnumerable<string>? paths, string manifestPath)
    {
        if (!TryNormalizePath(manifestPath, out var fullPath))
        {
            throw new ArgumentException("Recent project path is invalid.", nameof(manifestPath));
        }

        var result = Normalize(paths);
        result.RemoveAll(path => string.Equals(path, fullPath, StringComparison.OrdinalIgnoreCase));
        result.Insert(0, fullPath);
        if (result.Count > MaximumEntries)
        {
            result.RemoveRange(MaximumEntries, result.Count - MaximumEntries);
        }

        return result;
    }

    public static List<string> Remove(IEnumerable<string>? paths, string manifestPath)
    {
        if (!TryNormalizePath(manifestPath, out var fullPath))
        {
            return Normalize(paths);
        }

        var result = Normalize(paths);
        result.RemoveAll(path => string.Equals(path, fullPath, StringComparison.OrdinalIgnoreCase));
        return result;
    }

    private static bool TryNormalizePath(string? path, out string fullPath)
    {
        fullPath = string.Empty;
        if (string.IsNullOrWhiteSpace(path))
        {
            return false;
        }

        try
        {
            fullPath = Path.GetFullPath(path);
            return true;
        }
        catch (Exception ex) when (ex is ArgumentException or NotSupportedException or PathTooLongException)
        {
            return false;
        }
    }
}
