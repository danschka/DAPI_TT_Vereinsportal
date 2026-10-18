using System.Diagnostics;
using System.Net;
using System.Net.Sockets;
using System.Net.WebSockets;
using System.Text.Json;

internal static class BrowserChecks
{
    public static async Task RunAsync(string root, string baseUrl, int teamId, Action<bool, string> assert)
    {
        var executable = new[]
        {
            @"C:\Program Files\Google\Chrome\Application\chrome.exe",
            @"C:\Program Files (x86)\Microsoft\Edge\Application\msedge.exe"
        }.FirstOrDefault(File.Exists) ?? throw new InvalidOperationException("Chrome or Edge is required for --browser.");
        var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        var port = ((IPEndPoint)listener.LocalEndpoint).Port;
        listener.Stop();
        var start = new ProcessStartInfo(executable)
        {
            UseShellExecute = false, CreateNoWindow = true, WindowStyle = ProcessWindowStyle.Hidden
        };
        foreach (var argument in new[] { "--headless=new", "--disable-gpu", "--no-first-run", "--no-default-browser-check",
                     "--ignore-certificate-errors", $"--remote-debugging-port={port}", "--user-data-dir=" + Path.Combine(root, "browser-profile"), "about:blank" })
            start.ArgumentList.Add(argument);
        using var process = Process.Start(start)!;
        try
        {
            using var http = new HttpClient { Timeout = TimeSpan.FromSeconds(2) };
            string socketUrl = null;
            for (var attempt = 0; attempt < 100 && socketUrl is null; attempt++)
            {
                try
                {
                    using var targets = JsonDocument.Parse(await http.GetStringAsync($"http://127.0.0.1:{port}/json/list"));
                    socketUrl = targets.RootElement.EnumerateArray().First(item => item.GetProperty("type").GetString() == "page")
                        .GetProperty("webSocketDebuggerUrl").GetString();
                }
                catch (HttpRequestException) { await Task.Delay(100); }
            }
            if (socketUrl is null) throw new InvalidOperationException("Browser did not start.");
            using var socket = new ClientWebSocket();
            await socket.ConnectAsync(new Uri(socketUrl), CancellationToken.None);
            var sequence = 0;
            async Task<JsonElement> Command(string method, object parameters)
            {
                using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(30));
                var id = ++sequence;
                await socket.SendAsync(JsonSerializer.SerializeToUtf8Bytes(new { id, method, @params = parameters }), WebSocketMessageType.Text, true, timeout.Token);
                var buffer = new byte[65536];
                while (true)
                {
                    using var message = new MemoryStream();
                    WebSocketReceiveResult received;
                    do
                    {
                        received = await socket.ReceiveAsync(new ArraySegment<byte>(buffer), timeout.Token);
                        if (received.MessageType == WebSocketMessageType.Close) throw new IOException("Browser disconnected.");
                        message.Write(buffer, 0, received.Count);
                    } while (!received.EndOfMessage);
                    using var json = JsonDocument.Parse(message.ToArray());
                    if (json.RootElement.TryGetProperty("id", out var responseId) && responseId.GetInt32() == id)
                    {
                        if (json.RootElement.TryGetProperty("error", out var error)) throw new Exception(error.ToString());
                        return json.RootElement.GetProperty("result").Clone();
                    }
                }
            }
            async Task<JsonElement> Evaluate(string expression)
            {
                var result = await Command("Runtime.evaluate", new { expression, returnByValue = true, awaitPromise = true });
                if (result.TryGetProperty("exceptionDetails", out var error)) throw new Exception(error.ToString());
                return result.GetProperty("result").TryGetProperty("value", out var value) ? value.Clone() : default;
            }
            async Task Visit(string path, string ready)
            {
                await Command("Page.navigate", new { url = baseUrl + path });
                for (var attempt = 0; attempt < 100; attempt++)
                {
                    try
                    {
                        var value = await Evaluate($"location.pathname === {JsonSerializer.Serialize(path)} && document.readyState === 'complete' && ({ready})");
                        if (value.ValueKind == JsonValueKind.True) return;
                    }
                    catch (Exception) when (attempt < 99) { }
                    await Task.Delay(100);
                }
                throw new Exception("Browser page did not become ready: " + path);
            }
            await Command("Page.bringToFront", new { });
            await Command("Emulation.setFocusEmulationEnabled", new { enabled = true });
            foreach (var width in new[] { 360, 390, 768, 1440 })
            {
                await Command("Emulation.setDeviceMetricsOverride", new { width, height = 844, deviceScaleFactor = 1, mobile = width < 1000 });
                await Visit("/seite/mitgliedschaft", "document.querySelectorAll('.member-chart-point').length > 0");
                assert((await Evaluate("document.documentElement.scrollWidth <= innerWidth + 1")).GetBoolean(), $"Browser {width}px: membership fits viewport");
                var tooltips = await Evaluate("(async()=>{const results=[];for(const p of document.querySelectorAll('.member-chart-point')){p.focus();await new Promise(r=>setTimeout(r,180));const t=p.querySelector('.member-chart-tooltip');const r=t.getBoundingClientRect();results.push({opacity:getComputedStyle(t).opacity,font:parseFloat(getComputedStyle(t).fontSize),left:r.left,right:r.right,width:innerWidth});}return results;})()");
                var tooltipsValid = tooltips.EnumerateArray().All(item => item.GetProperty("opacity").GetString() == "1" && item.GetProperty("font").GetDouble() >= 13 && item.GetProperty("left").GetDouble() >= 0 && item.GetProperty("right").GetDouble() <= width);
                if (!tooltipsValid) Console.WriteLine("Tooltip measurements: " + tooltips);
                assert(tooltipsValid, $"Browser {width}px: all chart tooltips readable and within viewport");
                assert((await Evaluate("[...document.querySelectorAll('.member-chart-date')].every(e=>{const s=getComputedStyle(e);const m=new DOMMatrix(s.transform);return parseFloat(s.fontSize)>=10 && m.a===1 && m.d===1;})")).GetBoolean(), $"Browser {width}px: chart dates use readable unscaled text");
                if (width < 1000)
                {
                    assert((await Evaluate("(()=>{const b=document.querySelector('.site-nav-button');b.click();return b.getAttribute('aria-expanded')==='true' && getComputedStyle(document.querySelector('.club-nav')).display!=='none';})()")).GetBoolean(), $"Browser {width}px: mobile menu opens");
                    assert((await Evaluate("(()=>{const n=document.querySelector('.club-nav');return n.getBoundingClientRect().bottom<=innerHeight+1 && getComputedStyle(n).overflowY==='auto';})()")).GetBoolean(), $"Browser {width}px: mobile menu remains scrollable inside viewport");
                    await Evaluate("document.querySelector('.site-nav-button').click()");
                }
                await Visit("/teams/" + teamId, "document.querySelector('.data-table-card table') !== null");
                assert((await Evaluate("[...document.querySelectorAll('.data-table-card table')].every(t=>getComputedStyle(t).display==='table' && getComputedStyle(t.querySelector('thead')).display==='table-header-group' && [...t.querySelectorAll('td')].every(c=>getComputedStyle(c).display==='table-cell'))")).GetBoolean(), $"Browser {width}px: team tables retain rows and columns");
                assert((await Evaluate("document.documentElement.scrollWidth <= innerWidth + 1")).GetBoolean(), $"Browser {width}px: team tables do not overflow page");
                await Visit("/seite/bildlayout-test", "document.querySelectorAll('.cms-flow__image img').length===4 && [...document.querySelectorAll('.cms-flow__image img')].every(i=>i.complete && i.naturalWidth>0)");
                assert((await Evaluate("document.documentElement.scrollWidth <= innerWidth+1 && document.querySelectorAll('.cms-flow p').length===4 && [...document.querySelectorAll('.cms-flow p')].every(p=>p.textContent.includes('Dieser Text bleibt unverändert lesbar.') && p.textContent.includes('Auch weitere Absätze bleiben erhalten.'))")).GetBoolean(), $"Browser {width}px: CMS images preserve text and fit viewport");
                assert((await Evaluate(width <= 640
                    ? "[...document.querySelectorAll('.cms-flow__image')].every(i=>getComputedStyle(i).cssFloat==='none')"
                    : "getComputedStyle(document.querySelector('.cms-flow--left .cms-flow__image')).cssFloat==='left' && getComputedStyle(document.querySelector('.cms-flow--right .cms-flow__image')).cssFloat==='right'" )).GetBoolean(), $"Browser {width}px: CMS images follow responsive placement");
            }
            await Visit("/news", "document.querySelectorAll('.news-column:first-child .mytt-news-card').length > 0");
            assert((await Evaluate("document.querySelectorAll('.news-column:first-child .mytt-news-card').length===5 && document.querySelectorAll('.news-column--external .mytt-news-card').length<=5")).GetBoolean(), "Browser: news columns limited to five articles");
            var searchLoaded = false;
            for (var attempt = 0; attempt < 30 && !searchLoaded; attempt++)
            {
                await Evaluate("(()=>{const d=document.querySelector('.club-search');d.open=true;const i=d.querySelector('input');i.value='Browser test news';i.dispatchEvent(new Event('input',{bubbles:true}));})()");
                await Task.Delay(400);
                searchLoaded = (await Evaluate("document.querySelectorAll('.club-search__results a').length===6")).GetBoolean();
            }
            assert(searchLoaded, "Browser: news search fetches six matching articles after input");
            await Visit("/news/alle", "document.querySelectorAll('.news-archive__row').length > 0");
            assert((await Evaluate("document.querySelectorAll('.news-archive__row').length<30")).GetBoolean(), "Browser: archive renders a limited window of articles");
            var before = await Evaluate("document.querySelector('.news-archive__article').getAttribute('href')");
            await Evaluate("document.querySelector('.news-archive').scrollTop=10000");
            var changed = false;
            for (var attempt = 0; attempt < 100 && !changed; attempt++)
            {
                await Task.Delay(100);
                changed = (await Evaluate("document.querySelector('.news-archive__article')?.getAttribute('href')")).ToString() != before.ToString();
            }
            assert(changed, "Browser: scrolling archive loads later articles");
        }
        finally
        {
            if (!process.HasExited) { process.Kill(entireProcessTree: true); await process.WaitForExitAsync(); }
        }
    }
}
