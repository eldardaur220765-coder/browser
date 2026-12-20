using Microsoft.Web.WebView2.Core;
using System.IO;

namespace NEXORA.Services;

public sealed class TrackerProtection
{
    private static readonly string[] BlockedDomains =
    [
        "doubleclick.net",
        "googlesyndication.com",
        "googleadservices.com",
        "google-analytics.com",
        "connect.facebook.net",
        "pixel.facebook.com",
        "hotjar.com",
        "segment.io",
        "segment.com",
        "clarity.ms",
        "bat.bing.com",
        "analytics.tiktok.com",
        "scorecardresearch.com",
        "adnxs.com",
        "adsrvr.org",
        "criteo.com",
        "criteo.net",
        "taboola.com",
        "outbrain.com"
    ];

    private static readonly string[] RequestFilters =
    [
        "*://*.doubleclick.net/*",
        "*://*.googlesyndication.com/*",
        "*://*.googleadservices.com/*",
        "*://*.google-analytics.com/*",
        "*://connect.facebook.net/*",
        "*://pixel.facebook.com/*",
        "*://*.hotjar.com/*",
        "*://*.segment.io/*",
        "*://*.segment.com/*",
        "*://*.clarity.ms/*",
        "*://bat.bing.com/*",
        "*://analytics.tiktok.com/*",
        "*://*.scorecardresearch.com/*",
        "*://*.adnxs.com/*",
        "*://*.adsrvr.org/*",
        "*://*.criteo.com/*",
        "*://*.criteo.net/*",
        "*://*.taboola.com/*",
        "*://*.outbrain.com/*"
    ];

    private readonly HashSet<CoreWebView2> _attached = [];
    private long _blockedCount;

    public bool Enabled { get; set; } = true;
    public long BlockedCount => Interlocked.Read(ref _blockedCount);
    public event Action<long>? CountChanged;

    public void Attach(CoreWebView2 core)
    {
        if (!_attached.Add(core))
            return;

        foreach (var filter in RequestFilters)
        {
            core.AddWebResourceRequestedFilter(filter, CoreWebView2WebResourceContext.All);
        }

        core.WebResourceRequested += (sender, args) =>
        {
            if (!Enabled || !Uri.TryCreate(args.Request.Uri, UriKind.Absolute, out var uri))
                return;

            var host = uri.Host;
            if (!BlockedDomains.Any(domain =>
                    host.Equals(domain, StringComparison.OrdinalIgnoreCase) ||
                    host.EndsWith("." + domain, StringComparison.OrdinalIgnoreCase)))
                return;

            args.Response = core.Environment.CreateWebResourceResponse(
                new MemoryStream(),
                204,
                "Blocked by NEXORA",
                "Content-Type: text/plain\r\n");

            var count = Interlocked.Increment(ref _blockedCount);
            CountChanged?.Invoke(count);
        };
    }
}
