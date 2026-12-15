using System.IO;
using System.Net.Http;
using FlareQuotes.Core.Models;

namespace FlareQuotes.App.Services;

// Check only fixed public filenames. No customer, address or quote data leaves the app.
public sealed class FourSidedFramingGuides
{
    private static readonly HttpClient Shared = new(new HttpClientHandler { AllowAutoRedirect = false })
    {
        Timeout = TimeSpan.FromSeconds(4)
    };
    private readonly HttpClient _client;

    public FourSidedFramingGuides() : this(Shared) { }
    public FourSidedFramingGuides(HttpClient client) => _client = client;

    public async Task<int> RemoveUnavailableAsync(IReadOnlyList<ResourceLinkSet> sets)
    {
        var pending = new Dictionary<string, Task<bool>>(StringComparer.Ordinal);
        var candidates = new List<(ResourceLinkSet Set, string Label, string Url)>();
        foreach (var set in sets)
        {
            if (!FireplaceModelClassifier.TryDecodeFourSided(set.ModelNumber, out _, out var glass))
                continue;
            var suffix = glass switch { "16" => "R", "24" => "H", "30" => "EH", _ => "" };
            if (suffix.Length == 0)
                continue;
            foreach (var material in new[] { "Wood", "Metal" })
            {
                var label = material + " Framing";
                var url = $"https://flarefireplaces.com/wp-content/uploads/Data/FS/Framing/framing-FS{suffix}-{material.ToLowerInvariant()}.pdf";
                if (!set.Links.TryGetValue(label, out var assigned) || assigned != url)
                    continue;
                if (!pending.ContainsKey(url))
                    pending.Add(url, IsPublishedAsync(url));
                candidates.Add((set, label, url));
            }
        }

        var removed = 0;
        foreach (var (set, label, url) in candidates)
        {
            if (await pending[url].ConfigureAwait(false))
                continue;
            set.Links.Remove(label);
            set.Sources.Remove(label);
            removed++;
        }
        return removed;
    }

    private async Task<bool> IsPublishedAsync(string url)
    {
        try
        {
            using var request = new HttpRequestMessage(HttpMethod.Get, url);
            request.Headers.Range = new System.Net.Http.Headers.RangeHeaderValue(0, 4);
            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(4));
            using var response = await _client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead,
                timeout.Token).ConfigureAwait(false);
            if (!response.IsSuccessStatusCode)
                return false;
            await using var stream = await response.Content.ReadAsStreamAsync(timeout.Token).ConfigureAwait(false);
            var header = new byte[5];
            await stream.ReadExactlyAsync(header, timeout.Token).ConfigureAwait(false);
            return header.AsSpan().SequenceEqual("%PDF-"u8);
        }
        catch (Exception ex) when (ex is HttpRequestException or IOException or OperationCanceledException)
        {
            return false;
        }
    }
}
