using TT_Website.Services;

namespace TT_Website.Tests;

public class FileSecurityTests : IDisposable
{
    private readonly string root = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"));
    private readonly FileUploadService uploads;

    public FileSecurityTests()
    {
        Directory.CreateDirectory(root);
        uploads = new FileUploadService(new TestWebHostEnvironment { WebRootPath = root });
    }

    [Theory]
    [InlineData("../outside.txt")]
    [InlineData("../uploads-backup/important.txt")]
    [InlineData("..\\outside.txt")]
    [InlineData("C:/outside.txt")]
    [InlineData("image.jpg:secret")]
    public void PathValidationRejectsEscapeAndAlternateStreams(string path)
    {
        Assert.Null(WebFilePathValidator.ResolveWithin(Path.Combine(root, "uploads"), path));
    }

    [Fact]
    public void DeleteCannotEscapeToSimilarlyNamedFolder()
    {
        var outside = Path.Combine(root, "uploads-backup");
        Directory.CreateDirectory(outside);
        var file = Path.Combine(outside, "keep.txt");
        File.WriteAllText(file, "keep");
        uploads.DeleteIfExists("/uploads/../uploads-backup/keep.txt");
        Assert.True(File.Exists(file));
    }

    [Theory]
    [InlineData("../outside")]
    [InlineData("/absolute")]
    [InlineData("gallery/../../outside")]
    public async Task UploadRejectsFolderPaths(string folder)
    {
        using var source = new MemoryStream([255, 216, 255, 0]);
        await Assert.ThrowsAsync<InvalidOperationException>(() => uploads.SaveImageStreamAsync(source, "test.jpg", folder, 4, 1024));
        Assert.Empty(Directory.GetFiles(root, "*", SearchOption.AllDirectories));
    }

    [Fact]
    public async Task UploadRejectsDisguisedImageAndCleansPartialFile()
    {
        using var source = new MemoryStream("<html>not an image</html>"u8.ToArray());
        await Assert.ThrowsAsync<InvalidOperationException>(() => uploads.SaveImageStreamAsync(source, "test.jpg", "gallery", source.Length, 1024));
        Assert.Empty(Directory.GetFiles(root, "*", SearchOption.AllDirectories));
    }

    [Fact]
    public async Task UploadEnforcesActualSizeEvenWhenDeclaredLengthIsFalse()
    {
        var bytes = new byte[200_000];
        bytes[0] = 255; bytes[1] = 216; bytes[2] = 255;
        using var source = new MemoryStream(bytes);
        await Assert.ThrowsAsync<InvalidOperationException>(() => uploads.SaveImageStreamAsync(source, "test.jpg", "gallery", 4, 1024));
        Assert.Empty(Directory.GetFiles(root, "*", SearchOption.AllDirectories));
        Assert.True(source.Position < source.Length);
    }

    [Fact]
    public async Task UploadPreservesSupportedImage()
    {
        var bytes = Convert.FromBase64String("iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAQAAAC1HAwCAAAAC0lEQVR42mP8/x8AAwMCAO+jMsUAAAAASUVORK5CYII=");
        using var source = new MemoryStream(bytes);
        var path = await uploads.SaveImageStreamAsync(source, "pixel.png", "gallery", bytes.Length, 1024);
        Assert.Equal(bytes, File.ReadAllBytes(Path.Combine(root, path.TrimStart('/'))));
    }

    public void Dispose() => Directory.Delete(root, true);
}
