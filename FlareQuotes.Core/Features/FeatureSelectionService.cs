using System.Text.RegularExpressions;
using FlareQuotes.Core.Models;
using FlareQuotes.Core.Parsing;
using FlareQuotes.Core.Services;

namespace FlareQuotes.Core.Features;

public sealed class FeatureSelectionService : IFeatureSelectionService
{
    public IReadOnlyList<FeatureOption> GetAvailableOptions(FireplaceType type)
    {
        return FeatureCatalog.All.Where(option => option.AppliesTo.Contains(type) || type == FireplaceType.Unknown)
            .Select(option => type == FireplaceType.Large && option.Key == "reflective_black_sides"
                ? option with { DisplayName = "Reflective Side Panels" }
                : option)
            .ToList();
    }

    public IReadOnlyList<FeatureOption> GetAvailableOptions(FireplaceType type, string? model) =>
        FireplaceModelClassifier.IsFourSided(model) ? FeatureCatalog.FourSided : GetAvailableOptions(type);

    public IReadOnlyList<FeatureOption> DetectFromText(string rawText, FireplaceType type) =>
        DetectFromText(rawText, type, null);

    public IReadOnlyList<FeatureOption> DetectFromText(string rawText, FireplaceType type, string? model) =>
        DetectOptions(RequestOptions.Parse(rawText), type, model);

    internal IReadOnlyList<FeatureOption> DetectOptions(RequestOptions options, FireplaceType type, string? model,
        List<string>? warnings = null) =>
        options.Select(text => MatchFeatures(text, type, model, options.Included), feature => feature.Key,
            warnings, feature => feature.DisplayName);

    private IReadOnlyList<FeatureOption> MatchFeatures(string rawText, FireplaceType type, string? model, string context)
    {
        var haystack = Normalize(rawText);
        if (string.IsNullOrWhiteSpace(haystack))
            return [];

        if (FireplaceModelClassifier.TryDecodeFourSided(model, out var size, out var height))
        {
            // Never convert an explicit request for the active system into a passive upgrade.
            haystack = Regex.Replace(haystack, @"\b(?:active double glass|double glass active(?! heat| flex))\b", " ");

            // Auto-fill may have already reduced DVFS70EH to the style label. Only accept
            // upgrade SKUs paired with matching dimensions, including E as an EH alias.
            if (size.Length == 0)
                FireplaceModelClassifier.TryDecodeFourSided(FireplaceModelClassifier.FindFourSidedModel(context),
                    out size, out height);
            if (size.Length > 0)
            {
                haystack = Regex.Replace(haystack, $@"\bsum ?{size}\b", "summit burner");
                var suffix = height switch { "16" => "r", "24" => "h", "30" => "eh?", _ => string.Empty };
                if (suffix.Length > 0)
                    haystack = Regex.Replace(haystack, $@"\bdg ?fs ?{size} ?{suffix}\b", "passive double glass");
            }
        }

        var options = GetAvailableOptions(type, model);
        var matches = new List<FeatureAliasMatch>();
        foreach (var option in options)
        {
            foreach (var alias in option.Aliases.Prepend(option.DisplayName).Select(Normalize)
                         .Where(alias => alias.Length > 0).Distinct(StringComparer.Ordinal))
            {
                // Traditional interior aliases may be followed by their model size, including
                // compact workbook SKUs such as RDTRA46 and HBLSTRA42.
                var compactAlias = alias.Replace(" ", string.Empty);
                var sizeSuffix = Regex.IsMatch(compactAlias, @"^(?:hb)?(?:rb|rd|nt|bl|ls)tra$")
                                     ? @"(?: ?(?:42|46))?"
                                     : string.Empty;
                var pattern = $@"\b{Regex.Escape(alias)}{sizeSuffix}\b";
                foreach (Match match in Regex.Matches(haystack, pattern))
                    matches.Add(new FeatureAliasMatch(option.Key, match.Index, match.Length));
            }
        }

        // A generic alias such as "red brick" must not also select Offset Red Brick
        // inside "herringbone red brick". Keep separate occurrences elsewhere in the request.
        var matchedKeys = matches
            .Where(match => !matches.Any(other => other.Length > match.Length &&
                                                 other.Start <= match.Start &&
                                                 other.End >= match.End))
            .Select(match => match.Key)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);

        return options.Where(option => matchedKeys.Contains(option.Key))
            .DistinctBy(x => x.Key)
            .ToList();
    }

    private sealed record FeatureAliasMatch(string Key, int Start, int Length)
    {
        public int End => Start + Length;
    }

    private static string Normalize(string value) =>
        Regex.Replace(value ?? string.Empty, @"[^a-zA-Z0-9]+", " ").Trim().ToLowerInvariant();
}
