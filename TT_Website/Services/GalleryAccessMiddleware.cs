using Microsoft.EntityFrameworkCore;
using TT_Website.Data;

namespace TT_Website.Services;

// Runs before either static-file delivery mechanism, including files known at publish time.
public sealed class GalleryAccessMiddleware(AppDbContext database, IWebHostEnvironment environment) : IMiddleware
{
    public async Task InvokeAsync(HttpContext context, RequestDelegate next)
    {
        var path = context.Request.Path.Value ?? "";
        if (path.Trim('/').Length == 0)
        {
            await next(context);
            return;
        }
        var fullPath = WebFilePathValidator.ResolveWithin(environment.WebRootPath, path.TrimStart('/'));
        if (fullPath is null)
        {
            context.Response.StatusCode = StatusCodes.Status404NotFound;
            return;
        }
        var canonical = "/" + Path.GetRelativePath(environment.WebRootPath, fullPath).Replace('\\', '/');
        if (canonical.StartsWith("/uploads/", StringComparison.OrdinalIgnoreCase))
        {
            // Also protects legacy gallery files stored outside uploads/gallery.
            var normalized = canonical.ToLowerInvariant();
            var imageAccess = await database.GalleryImages.AsNoTracking()
                .Where(image => image.ImagePath.ToLower() == normalized)
                .Select(image => new { IsPublic = database.GalleryGroupImages.Any(assignment =>
                    assignment.GalleryImageId == image.Id && assignment.GalleryGroup!.IsPublic) })
                .FirstOrDefaultAsync(context.RequestAborted);
            if (imageAccess is not null || canonical.StartsWith("/uploads/gallery/", StringComparison.OrdinalIgnoreCase))
            {
                context.Response.Headers.CacheControl = "private, no-store";
                if (imageAccess?.IsPublic != true && !context.User.IsInRole("Admin") && !context.User.IsInRole("Member"))
                {
                    context.Response.StatusCode = StatusCodes.Status404NotFound;
                    return;
                }
            }
        }
        await next(context);
    }
}
