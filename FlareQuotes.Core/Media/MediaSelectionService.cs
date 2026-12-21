using System.Text.RegularExpressions;
using FlareQuotes.Core.Models;
using FlareQuotes.Core.Parsing;
using FlareQuotes.Core.Services;

namespace FlareQuotes.Core.Media;

public sealed class MediaSelectionService : IMediaSelectionService
{
    public IReadOnlyList<MediaOption> GetClassicMedia(FireplaceType type)
    {
        // Outdoor quotes use glass-style classic media, including the diamond media options.
        if (type is FireplaceType.Outdoor or FireplaceType.OutdoorSeeThrough)
        {
            return MediaCatalog.Classic
                .Where(x => x.Key.StartsWith("fg_", StringComparison.OrdinalIgnoreCase) ||
                            x.Key.Equals("pd_black", StringComparison.OrdinalIgnoreCase) ||
                            x.Key.Equals("pd_rain", StringComparison.OrdinalIgnoreCase))
                .OrderBy(x => x.Label)
                .ToList();
        }

        return MediaCatalog.Classic.OrderBy(x => x.Label).ToList();
    }

    public IReadOnlyList<MediaOption> GetPremiumMedia(FireplaceType type)
    {
        // Outdoor fireplace quotes should only offer premium glass media options.
        if (type is FireplaceType.Outdoor or FireplaceType.OutdoorSeeThrough)
        {
            return MediaCatalog.Premium
                .Where(x => x.CalculationGroup.Equals("fireglass", StringComparison.OrdinalIgnoreCase) ||
                            x.Key.Contains("glass", StringComparison.OrdinalIgnoreCase))
                .OrderBy(x => x.Label)
                .ToList();
        }

        return MediaCatalog.Premium
            .Where(x => !x.Key.Equals("small_driftwood", StringComparison.OrdinalIgnoreCase) &&
                        !x.Key.Equals("large_driftwood", StringComparison.OrdinalIgnoreCase))
            .Where(x => type is FireplaceType.Traditional or FireplaceType.Unknown ||
                        !x.CalculationGroup.StartsWith("traditional_", StringComparison.Ordinal))
            .OrderBy(x => x.Label)
            .ToList();
    }

    public IReadOnlyList<MediaOption> GetPremiumMedia(FireplaceType type, string? model) =>
        GetPremiumMedia(FireplaceModelClassifier.IsFourSided(model) ? FireplaceType.Indoor : type);

    public IReadOnlyList<MediaOption> DetectFromText(string rawText, FireplaceType type) =>
        DetectFromText(rawText, type, null);

    public IReadOnlyList<MediaOption> DetectFromText(string rawText, FireplaceType type, string? model) =>
        DetectOptions(RequestOptions.Parse(rawText), type, model);

    internal IReadOnlyList<MediaOption> DetectOptions(RequestOptions options, FireplaceType type, string? model,
        List<string>? warnings = null) =>
        options.Select(text => MatchMedia(text, type, model), media => media.Key, warnings, media => media.Label);

    private IReadOnlyList<MediaOption> MatchMedia(string rawText, FireplaceType type, string? model)
    {
        var haystack = Normalize(rawText);
        if (string.IsNullOrWhiteSpace(haystack))
            return [];

        if (FireplaceModelClassifier.IsFourSided(model))
        {
            // Summit includes its own Driftwood burner logs. An extra log set must be requested separately.
            haystack = Regex.Replace(haystack,
                @"\b(?:summit(?: burner)?(?: with)?(?: elevated)? driftwood|driftwood summit|driftwood in log)\b", " ");
        }

        return GetClassicMedia(type)
            .Concat(GetPremiumMedia(type, model))
            .Where(option =>
                       option.Aliases.Any(alias => Regex.IsMatch(haystack, $@"\b{Regex.Escape(Normalize(alias))}\b",
                                                                 RegexOptions.IgnoreCase)))
            .DistinctBy(x => x.Key)
            .ToList();
    }

    private static string Normalize(string value) =>
        Regex.Replace(value ?? string.Empty, @"[^a-zA-Z0-9]+", " ").Trim().ToLowerInvariant();
}
