using Microsoft.AspNetCore.Components.Forms;
using Microsoft.EntityFrameworkCore;
using SkiaSharp;
using System.Security.Cryptography;
using TT_Website.Data;
using TT_Website.Models;

namespace TT_Website.Services;

public sealed class NewsMedia(DbContextOptions<AppDbContext> options)
{
    public const int Limit = 10 * 1024 * 1024;
    private static readonly SemaphoreSlim Decode = new(2);

    public async Task<string> Upload(IBrowserFile file)
    {
        if (!FileUploadService.IsAllowedImageFileName(file.Name) || file.Size > Limit)
            throw new InvalidOperationException("Bitte ein Bild bis 10 MB auswählen.");
        await using var stream = file.OpenReadStream(Limit);
        return await Store(stream, default);
    }

    public async Task<string> Store(Stream input, CancellationToken ct)
    {
        using var buffer = new MemoryStream();
        var chunk = new byte[65536];
        int n;
        while ((n = await input.ReadAsync(chunk, ct)) > 0)
        {
            if (buffer.Length + n > Limit) throw new InvalidDataException("Bild größer als 10 MB.");
            buffer.Write(chunk, 0, n);
        }
        var bytes = buffer.ToArray();
        var id = Convert.ToHexStringLower(SHA256.HashData(bytes));
        await using var db = new AppDbContext(options);
        // Keep a reused image alive while the editor or import is still building its gallery.
        if (await db.NewsAssets.Where(x => x.Id == id)
            .ExecuteUpdateAsync(set => set.SetProperty(x => x.Added, DateTime.UtcNow), ct) == 0)
        {
            await Decode.WaitAsync(ct);
            try
            {
                var (full, small) = Encode(bytes);
                var added = DateTime.UtcNow;
                await db.Database.ExecuteSqlInterpolatedAsync(
                    $"INSERT OR IGNORE INTO NewsAssets (Id,Full,Small,Added) VALUES ({id},{full},{small},{added})", ct);
            }
            finally { Decode.Release(); }
        }
        return "/news-media/" + id;
    }

    private static (byte[], byte[]) Encode(byte[] bytes)
    {
        if (bytes.Length == 0) throw new InvalidDataException("Leere Bilddatei.");
        using var stream = new SKMemoryStream(bytes);
        using var codec = SKCodec.Create(stream);
        if (codec is null || codec.EncodedFormat is not (SKEncodedImageFormat.Jpeg or SKEncodedImageFormat.Png or SKEncodedImageFormat.Webp or SKEncodedImageFormat.Gif)
            || codec.Info.Width is < 1 or > 10000 || codec.Info.Height is < 1 or > 10000 || (long)codec.Info.Width * codec.Info.Height > 32000000)
            throw new InvalidDataException("Ungültiges Bild oder zu hohe Auflösung.");
        using var bitmap = new SKBitmap(codec.Info.Width, codec.Info.Height);
        if (codec.GetPixels(bitmap.Info, bitmap.GetPixels()) != SKCodecResult.Success)
            throw new InvalidDataException("Das Bild ist beschädigt.");
        byte[] Variant(int max, int quality)
        {
            var scale = Math.Min(1d, (double)max / Math.Max(bitmap.Width, bitmap.Height));
            var w = Math.Max(1, (int)(bitmap.Width * scale));
            var h = Math.Max(1, (int)(bitmap.Height * scale));
            var vertical = (int)codec.EncodedOrigin >= 5;
            using var output = new SKBitmap(vertical ? h : w, vertical ? w : h);
            using var canvas = new SKCanvas(output);
            canvas.Clear(SKColors.White);
            canvas.Translate(output.Width / 2f, output.Height / 2f);
            var (rotation, mirror) = (int)codec.EncodedOrigin switch
            {
                2 => (0,true), 3 => (180,false), 4 => (180,true), 5 => (270,true),
                6 => (90,false), 7 => (90,true), 8 => (270,false), _ => (0,false)
            };
            canvas.RotateDegrees(rotation);
            if (mirror) canvas.Scale(-1,1);
            using var image = SKImage.FromBitmap(bitmap);
            canvas.DrawImage(image, new SKRect(-w/2f, -h/2f, w/2f, h/2f), new SKSamplingOptions(SKFilterMode.Linear));
            using var result = output.Encode(SKEncodedImageFormat.Jpeg, quality);
            return result.ToArray();
        }
        return (Variant(2400,90), Variant(560,80));
    }

    public static async Task<IResult> Serve(HttpContext http, AppDbContext db, string id, string? size)
    {
        http.Response.Headers.CacheControl = "private, no-store";
        if (id.Length != 64 || !id.All(char.IsAsciiHexDigit) || size is not (null or "small"))
            return Results.NotFound();
        var path = "/news-media/" + id;
        var query = db.NewsAssets.Where(a => a.Id == id);
        if (!PageRoutes.CanPreview(http.User))
            query = db.NewsAssets.FromSqlInterpolated($"""
                SELECT a.* FROM NewsAssets AS a WHERE a.Id = {id} AND EXISTS (
                    SELECT 1 FROM NewsPosts p, json_each(p.GalleryJson) photo
                    WHERE p.IsPublished = 1 AND json_extract(photo.value, '$.Path') = {path})
                """);
        var bytes = await query.Select(x => size == "small" ? x.Small : x.Full).FirstOrDefaultAsync(http.RequestAborted);
        return bytes == null ? Results.NotFound() : Results.Bytes(bytes, "image/jpeg");
    }

    public async Task Clean(CancellationToken ct)
    {
        await using var db = new AppDbContext(options);
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        var days = await db.InstagramConnections.Select(c => (int?)c.RetentionDays).FirstOrDefaultAsync(ct) ?? 90;
        var cutoff = DateTime.UtcNow.AddDays(-days);
        if (days > 0)
        {
            foreach (var old in await db.InstagramImports.Where(i => i.Status == ReviewState.Rejected && i.Decided < cutoff && i.Snapshot.Contains("/news-media/")).ToListAsync(ct))
            {
                var post = old.Draft;
                post.SetPhotos([]);
                old.Draft = post;
                old.Revision++;
            }
            await db.SaveChangesAsync(ct);
        }
        var stale = DateTime.UtcNow.AddDays(-2);
        await db.NewsAssets.Where(a => a.Added < stale &&
            !db.NewsPosts.Any(p => p.GalleryJson != null && p.GalleryJson.Contains(a.Id)) &&
            !db.InstagramImports.Any(d => d.Snapshot.Contains(a.Id)) &&
            !db.InstagramConnections.Any(c => c.Avatar != null && c.Avatar.Contains(a.Id)))
            .ExecuteDeleteAsync(ct);
        await tx.CommitAsync(ct);
    }
}
