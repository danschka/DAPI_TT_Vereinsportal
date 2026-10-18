using Microsoft.Extensions.Caching.Memory;

namespace TT_Website.Services;

// Shared by both importers: bounded cache and one outbound fetch at a time.
public sealed class RemoteDocumentCache : IDisposable
{
    private readonly MemoryCache cache = new(new MemoryCacheOptions { SizeLimit = 32 * 1024 * 1024 });
    private readonly SemaphoreSlim gate = new(1, 1);

    public async Task<string> GetAsync(Uri uri, Func<Task<string>> fetch)
    {
        var key = uri.AbsoluteUri;
        if (cache.TryGetValue<string>(key, out var hit)) return hit!;
        if (!await gate.WaitAsync(TimeSpan.FromSeconds(20))) throw new TimeoutException("Externer Import ist ausgelastet.");
        try
        {
            if (cache.TryGetValue<string>(key, out hit)) return hit!;
            var html = await fetch();
            cache.Set(key, html, new MemoryCacheEntryOptions().SetAbsoluteExpiration(TimeSpan.FromMinutes(5)).SetSize(Math.Max(1, (long)html.Length * 2)));
            return html;
        }
        finally { gate.Release(); }
    }

    public void Dispose() { cache.Dispose(); gate.Dispose(); }
}
