namespace TT_Website.Services;

public static class WebFilePathValidator
{
    public static bool IsWithin(string root, string path)
    {
        var normalizedRoot = Path.GetFullPath(root).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        var normalizedPath = Path.GetFullPath(path).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        var comparison = OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;
        return normalizedPath.Equals(normalizedRoot, comparison)
            || normalizedPath.StartsWith(normalizedRoot + Path.DirectorySeparatorChar, comparison);
    }

    public static string? ResolveWithin(string root, string relativePath)
    {
        if (string.IsNullOrWhiteSpace(relativePath) || Path.IsPathRooted(relativePath)
            || relativePath.Contains(':') || relativePath.Contains('\0')) return null;
        try
        {
            var fullRoot = Path.GetFullPath(root).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar)
                + Path.DirectorySeparatorChar;
            var fullPath = Path.GetFullPath(Path.Combine(fullRoot, relativePath.Replace('\\', '/')));
            var comparison = OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;
            return fullPath.StartsWith(fullRoot, comparison) ? fullPath : null;
        }
        catch (ArgumentException) { return null; }
        catch (NotSupportedException) { return null; }
    }

    public static string? GetExistingPath(IWebHostEnvironment environment, string? webPath)
    {
        if (string.IsNullOrWhiteSpace(webPath) || !webPath.StartsWith('/'))
            return null;

        var fullPath = ResolveWithin(environment.WebRootPath, webPath.TrimStart('/'));
        if (fullPath is null) return null;
        var canonical = Path.GetRelativePath(environment.WebRootPath, fullPath).Replace('\\', '/');
        // Physical fallback keeps simple test environments and local development compatible.
        return environment.WebRootFileProvider.GetFileInfo(canonical).Exists
            || (!canonical.StartsWith("uploads/", StringComparison.OrdinalIgnoreCase) && File.Exists(fullPath))
            || (environment.WebRootFileProvider is Microsoft.Extensions.FileProviders.NullFileProvider && File.Exists(fullPath))
                ? webPath : null;
    }

    public static bool Exists(IWebHostEnvironment environment, string? webPath)
    {
        return GetExistingPath(environment, webPath) is not null;
    }
}
