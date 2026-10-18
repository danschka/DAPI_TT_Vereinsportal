using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Primitives;

namespace TT_Website.Services;

public sealed class UploadStorage : IDisposable
{
    private readonly PhysicalFileProvider? external;

    public static string GetRoot(IWebHostEnvironment environment, IConfiguration? configuration = null) =>
        Path.GetFullPath(configuration?["Storage:UploadsPath"] ?? Path.Combine(environment.WebRootPath, "uploads"), environment.ContentRootPath);

    public UploadStorage(IWebHostEnvironment environment, IConfiguration configuration)
    {
        if (string.IsNullOrWhiteSpace(configuration["Storage:UploadsPath"])) return;
        var root = GetRoot(environment, configuration);
        if (!Directory.Exists(root)) throw new InvalidOperationException("Das persistente Uploadverzeichnis fehlt.");
        external = new PhysicalFileProvider(root);
        environment.WebRootFileProvider = new RoutedProvider(environment.WebRootFileProvider, external);
    }

    public void Dispose() => external?.Dispose();

    // No fallback to release files for missing external uploads.
    private sealed class RoutedProvider(IFileProvider web, IFileProvider uploads) : IFileProvider
    {
        private static bool IsUpload(string path) => path.TrimStart('/').Replace('\\', '/').StartsWith("uploads/", StringComparison.OrdinalIgnoreCase);
        private static string Relative(string path) => path.TrimStart('/').Replace('\\', '/')["uploads/".Length..];
        public IFileInfo GetFileInfo(string subpath) => IsUpload(subpath) ? uploads.GetFileInfo(Relative(subpath)) : web.GetFileInfo(subpath);
        public IDirectoryContents GetDirectoryContents(string subpath) => subpath.Trim('/') == "uploads"
            ? uploads.GetDirectoryContents("") : IsUpload(subpath) ? uploads.GetDirectoryContents(Relative(subpath)) : web.GetDirectoryContents(subpath);
        public IChangeToken Watch(string filter) => IsUpload(filter) ? uploads.Watch(Relative(filter)) : web.Watch(filter);
    }
}
