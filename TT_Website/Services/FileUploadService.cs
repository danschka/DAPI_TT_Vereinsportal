using Microsoft.AspNetCore.Components.Forms;

namespace TT_Website.Services;

public enum UploadFileKind
{
    Image,
    Document
}

public class FileUploadService
{
    private static readonly HashSet<string> AllowedImageExtensions = new(StringComparer.OrdinalIgnoreCase)
    {
        ".jpg",
        ".jpeg",
        ".png",
        ".webp",
        ".gif"
    };

    private static readonly HashSet<string> AllowedImageContentTypes = new(StringComparer.OrdinalIgnoreCase)
    {
        "image/jpeg",
        "image/png",
        "image/webp",
        "image/gif"
    };

    private static readonly HashSet<string> AllowedDocumentExtensions = new(StringComparer.OrdinalIgnoreCase)
    {
        ".pdf",
        ".doc",
        ".docx",
        ".xls",
        ".xlsx",
        ".txt"
    };

    private static readonly HashSet<string> AllowedDocumentContentTypes = new(StringComparer.OrdinalIgnoreCase)
    {
        "application/pdf",
        "application/msword",
        "application/vnd.openxmlformats-officedocument.wordprocessingml.document",
        "application/vnd.ms-excel",
        "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet",
        "text/plain"
    };

    private readonly string uploadsRoot;

    public FileUploadService(IWebHostEnvironment environment, IConfiguration? configuration = null)
    {
        uploadsRoot = UploadStorage.GetRoot(environment, configuration);
    }

    public async Task<string> SaveAsync(
        IBrowserFile file,
        string uploadSubfolder,
        UploadFileKind kind,
        long maxAllowedSize)
    {
        ValidateFile(file, kind, maxAllowedSize);

        await using var source = file.OpenReadStream(maxAllowedSize);
        return await SaveStreamAsync(source, file.Name, uploadSubfolder, maxAllowedSize, kind == UploadFileKind.Image);
    }

    public async Task<string> SaveImageStreamAsync(
        Stream source,
        string originalFileName,
        string uploadSubfolder,
        long length,
        long maxAllowedSize)
    {
        if (length <= 0)
            throw new InvalidOperationException("Die Datei ist leer.");

        if (length > maxAllowedSize)
            throw new InvalidOperationException($"Die Datei ist zu groß. Maximal erlaubt sind {maxAllowedSize / 1024 / 1024} MB.");

        if (!IsAllowedImageFileName(originalFileName))
            throw new InvalidOperationException("Dieser Dateityp ist nicht erlaubt. Erlaubt sind: JPG, PNG, WEBP oder GIF.");

        return await SaveStreamAsync(source, originalFileName, uploadSubfolder, maxAllowedSize, true);
    }

    private async Task<string> SaveStreamAsync(Stream source, string originalFileName, string uploadSubfolder, long maxAllowedSize, bool isImage)
    {
        var safeFileName = CreateSafeFileName(originalFileName);
        // All callers use a single folder name. Reject paths rather than silently normalizing them.
        if (string.IsNullOrWhiteSpace(uploadSubfolder) || uploadSubfolder.Any(c => !char.IsAsciiLetterOrDigit(c) && c != '-' && c != '_'))
            throw new InvalidOperationException("Ungültiger Uploadordner.");
        var folderPath = Path.Combine(uploadsRoot, uploadSubfolder);
        Directory.CreateDirectory(folderPath);
        var uploadPath = Path.Combine(folderPath, safeFileName);

        var created = false;
        try
        {
            await using var output = new FileStream(uploadPath, FileMode.CreateNew);
            created = true;
            var buffer = new byte[81920];
            long total = 0;
            var read = await source.ReadAtLeastAsync(buffer, 12, throwOnEndOfStream: false);
            if (isImage && !HasImageSignature(buffer.AsSpan(0, read), Path.GetExtension(originalFileName).ToLowerInvariant()))
                throw new InvalidOperationException("Die Datei enthält kein Bild des angegebenen Formats.");
            while (read > 0)
            {
                total += read;
                if (total > maxAllowedSize)
                    throw new InvalidOperationException("Die Datei überschreitet das Größenlimit.");
                await output.WriteAsync(buffer.AsMemory(0, read));
                read = await source.ReadAsync(buffer);
            }
            if (total == 0) throw new InvalidOperationException("Die Datei ist leer.");
        }
        catch
        {
            if (created) File.Delete(uploadPath);
            throw;
        }

        return $"/uploads/{uploadSubfolder}/{safeFileName}";
    }

    public static bool IsAllowedImageFileName(string fileName) =>
        AllowedImageExtensions.Contains(Path.GetExtension(fileName));

    private static bool HasImageSignature(ReadOnlySpan<byte> header, string extension) => extension switch
    {
        ".jpg" or ".jpeg" => header.StartsWith(new byte[] { 0xff, 0xd8, 0xff }),
        ".png" => header.StartsWith(new byte[] { 137, 80, 78, 71, 13, 10, 26, 10 }),
        ".gif" => header.StartsWith("GIF87a"u8) || header.StartsWith("GIF89a"u8),
        ".webp" => header.Length >= 12 && header[..4].SequenceEqual("RIFF"u8) && header[8..12].SequenceEqual("WEBP"u8),
        _ => false
    };

    public void DeleteIfExists(string? relativePath)
    {
        if (string.IsNullOrWhiteSpace(relativePath))
            return;

        var normalizedPath = relativePath.TrimStart('/').Replace('\\', '/');
        if (!normalizedPath.StartsWith("uploads/", StringComparison.OrdinalIgnoreCase))
            return;

        var filePath = WebFilePathValidator.ResolveWithin(uploadsRoot, normalizedPath["uploads/".Length..]);

        if (File.Exists(filePath))
        {
            File.Delete(filePath);
        }
    }

    private static void ValidateFile(IBrowserFile file, UploadFileKind kind, long maxAllowedSize)
    {
        if (file.Size <= 0)
            throw new InvalidOperationException("Die Datei ist leer.");

        if (file.Size > maxAllowedSize)
            throw new InvalidOperationException($"Die Datei ist zu groß. Maximal erlaubt sind {maxAllowedSize / 1024 / 1024} MB.");

        var extension = Path.GetExtension(file.Name);

        var validExtension = kind == UploadFileKind.Image
            ? AllowedImageExtensions.Contains(extension)
            : AllowedDocumentExtensions.Contains(extension);

        var validContentType = string.IsNullOrWhiteSpace(file.ContentType) ||
            file.ContentType.Equals("application/octet-stream", StringComparison.OrdinalIgnoreCase) ||
            (kind == UploadFileKind.Image
            ? AllowedImageContentTypes.Contains(file.ContentType)
            : AllowedDocumentContentTypes.Contains(file.ContentType));

        if (!validExtension || !validContentType)
        {
            var allowed = kind == UploadFileKind.Image
                ? "JPG, PNG, WEBP oder GIF"
                : "PDF, Word, Excel oder TXT";

            throw new InvalidOperationException($"Dieser Dateityp ist nicht erlaubt. Erlaubt sind: {allowed}.");
        }
    }

    private static string CreateSafeFileName(string originalFileName)
    {
        var extension = Path.GetExtension(originalFileName).ToLowerInvariant();
        var baseName = Path.GetFileNameWithoutExtension(originalFileName);
        var safeBaseName = new string(baseName
            .Where(c => char.IsLetterOrDigit(c) || c == '-' || c == '_')
            .Take(40)
            .ToArray());

        if (string.IsNullOrWhiteSpace(safeBaseName))
        {
            safeBaseName = "datei";
        }

        return $"{Guid.NewGuid():N}_{safeBaseName}{extension}";
    }
}
