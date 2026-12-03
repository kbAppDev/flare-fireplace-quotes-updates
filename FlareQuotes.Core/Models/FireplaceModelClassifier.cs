using System.Text.RegularExpressions;

namespace FlareQuotes.Core.Models;

public static class FireplaceModelClassifier
{
    public const string FourSidedPricingMessage =
        "Four-Sided fireplaces require manual pricing. Verify the model and options in the Indoor MSRP book.";
    public const string CommercialSkuPattern =
        @"\b(?:DV[\p{Pd} ]*)?(?:FF|ST)[\p{Pd} ]*\d{2,3}[\p{Pd} ]*(?:EH|E|H|R)[\p{Pd} ]*C\b";
    public const string DiscontinuedCommercialMessage =
        "Commercial fireplace models are discontinued in the quote tool and require manual review.";
    public const string UnknownModelMessage =
        "Unrecognized base fireplace. Enter a model name such as Front Facing, or its full fireplace SKU.";

    // Printed model names omit the warehouse prefix and the regular-height suffix.
    public static string NormalizeCatalogModel(string? model)
    {
        var raw = model ?? string.Empty;
        var code = Compact(raw);
        if (code is "PASSFF30EH" or "DVPAFF")
            return "FFPASS";
        if (code is "PASSST30EH" or "DVPAST")
            return "STPASS";
        if (!code.StartsWith("FLARE", StringComparison.Ordinal))
            return raw;
        var match = Regex.Match(code, @"^FLARE(?<style>VFF|VST|VLC|VRC|VDC|FF|ST|LC|RC|DC|RD|TRA)(?<size>\d{2,3})(?<height>EH|E|H|R)?$");
        if (!match.Success)
            return raw;
        var style = match.Groups["style"].Value;
        var size = match.Groups["size"].Value;
        var height = match.Groups["height"].Value;
        if (style.StartsWith('V'))
            return style + size + height;
        if (style == "TRA")
            return "DVTRA" + size;
        if (int.Parse(size, System.Globalization.CultureInfo.InvariantCulture) >= 120)
            return "LDV" + style + size + (height == "R" ? string.Empty : height);
        return "DV" + style + size + (height.Length == 0 ? "R" : height);
    }

    public static string PricingIssue(string? model)
    {
        if (FindFourSidedModel(model).Length > 0)
            return FourSidedPricingMessage;
        if (IsDiscontinuedCommercialModel(model))
            return DiscontinuedCommercialMessage;

        var code = Compact(NormalizeCatalogModel(model));
        if (IsPassage(code) || code is "DVPAFF" or "DVPAST" ||
            Regex.IsMatch(code, @"^(?:DV)?ST(?:\d{2,3}(?:EH|E|H|R)?)?(?:OD|IO)$") ||
            Regex.IsMatch(code, @"^(?:(?:L?DV)?(?:FF|ST|LC|RC|DC|RD)|(?:VF|V)(?:FF|ST|LC|RC|DC)|VF)(?:\d{2,3}(?:EH|E|H|R)?)?$") ||
            Regex.IsMatch(code, @"^(?:(?:DV)?TRA|TR|TRAD|(?:FLARE)?(?:TRABON|TRBON|BONTRA|BONTR))(?:42|46)?$"))
            return string.Empty;

        // Match one actual style. Family labels and dimensions may accompany it on a pasted model line.
        var name = Normalize(model);
        name = Regex.Replace(name, @"\b(?:flare|residential|indoor|outdoor|direct vent|vent free|ventless|large|long|fireplaces?)\b", " ");
        name = Regex.Replace(name, @"\b\d{2,3}(?:\s*(?:inches|inch|in))?(?:\s*x\s*\d{2}(?:\s*(?:inches|inch|in))?)?\b", " ");
        return Regex.Replace(name, @"\s+", " ").Trim() switch
        {
            "front facing" or "front facing ff" or "see through" or "see through st"
                or "left corner" or "left corner lc" or "right corner" or "right corner rc"
                or "double corner" or "double corner dc" or "room definer" or "room definer rd"
                or "traditional" or "traditional summit" or "summit traditional" or "traditional bonfire"
                or "bonfire traditional" or "traditional bon" => string.Empty,
            _ => UnknownModelMessage
        };
    }

    public static bool IsDiscontinuedCommercialModel(string? model) =>
        Regex.IsMatch(model ?? string.Empty, @"\bcommercial\b|" + CommercialSkuPattern,
            RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    public static string FindFourSidedModel(string? value) =>
        Regex.Match(value ?? string.Empty,
            @"(?<![\w@.])(?:(?:four|4)[\p{Pd} ]*sided|(?:DV[\p{Pd} ]*)?(?:FS|4S)(?:[\p{Pd} ]*\d{2,3}(?:[\p{Pd} ]*(?:EH|E|H|R))?)?)(?![\w@]|\.\w)",
            RegexOptions.IgnoreCase | RegexOptions.CultureInvariant).Value;

    public static FireplaceType DetectType(string? model, string? size = null)
    {
        model = NormalizeCatalogModel(model);
        if (FindFourSidedModel(model).Length > 0 || IsDiscontinuedCommercialModel(model))
            return FireplaceType.Unknown;
        var compact = Compact(model);
        var normalized = Normalize(model);

        if (IsIndoorOutdoorSeeThroughCode(compact))
            return FireplaceType.IndoorOutdoorSeeThrough;
        if (IsInvalidLargeSeeThrough(compact, normalized, size))
            return FireplaceType.Unknown;
        if (IsPassage(compact))
            return IsSeeThroughPassage(compact) ? FireplaceType.IndoorSeeThrough : FireplaceType.Indoor;

        if (IsOutdoorVentFree(compact))
        {
            return compact.StartsWith("VST", StringComparison.Ordinal) ||
                   compact.StartsWith("VFST", StringComparison.Ordinal)
                       ? FireplaceType.OutdoorSeeThrough
                       : FireplaceType.Outdoor;
        }

        if (TraditionalFireplaceModel.IsBonfire(model) || IsTraditionalCode(compact) ||
            normalized.Contains("traditional") || normalized.Contains("dvtra") ||
            normalized.Contains("trabon") || normalized.Contains("tra bon") ||
            Regex.IsMatch(normalized, @"\btr\b|\btra\b|\btrad\b"))
        {
            return FireplaceType.Traditional;
        }

        if (TrySize(size, out var numericSize) && numericSize >= 120)
            return FireplaceType.Large;
        if (normalized.Contains("large") || normalized.Contains("long"))
            return FireplaceType.Large;

        var isSeeThrough = normalized.Contains("see through") || Regex.IsMatch(normalized, @"\bst\b") ||
                           normalized.Contains("st od");
        var isIndoorOutdoor = normalized.Contains("indoor outdoor") || normalized.Contains("indooroutdoor") ||
                              normalized.Contains("st od");
        var isVentFreeOutdoor = normalized.Contains("vent free") ||
                                Regex.IsMatch(normalized, @"\bvf\b|\bvff\b|\bvst\b");
        var isOutdoor = normalized.Contains("outdoor") || isVentFreeOutdoor;

        if (isSeeThrough && isIndoorOutdoor)
            return FireplaceType.IndoorOutdoorSeeThrough;
        if (isOutdoor)
            return isSeeThrough || normalized.Contains("vst")
                       ? FireplaceType.OutdoorSeeThrough
                       : FireplaceType.Outdoor;
        return isSeeThrough ? FireplaceType.IndoorSeeThrough : FireplaceType.Indoor;
    }

    private static bool IsIndoorOutdoorSeeThroughCode(string compact) =>
        Regex.IsMatch(compact, @"^ST(?:PASS)?(?:OD|IO)$", RegexOptions.IgnoreCase);

    private static bool IsPassage(string compact) =>
        compact is "FFPASS" or "PASSFF" or "STPASS" or "PASSST" ||
        Regex.IsMatch(compact, @"^STPASS(?:OD|IO)$", RegexOptions.IgnoreCase);

    private static bool IsSeeThroughPassage(string compact) =>
        compact is "STPASS" or "PASSST" || Regex.IsMatch(compact, @"^STPASS(?:OD|IO)$", RegexOptions.IgnoreCase);

    private static bool IsTraditionalCode(string compact) =>
        compact is "TR" or "TRA" || Regex.IsMatch(compact, @"^(?:TR|TRA)\d{2,3}$") ||
        compact.StartsWith("TRAD", StringComparison.Ordinal) || compact.Contains("TRADITIONAL", StringComparison.Ordinal);

    private static bool IsOutdoorVentFree(string compact) =>
        Regex.IsMatch(compact, @"^(?:VFF|VST|VLC|VRC|VDC|VFST|VFLC|VFRC|VFDC)", RegexOptions.IgnoreCase);

    private static bool IsInvalidLargeSeeThrough(string compact, string normalized, string? size)
    {
        var hasSize = TrySize(size, out var numericSize);
        if (!hasSize)
        {
            var match = Regex.Match(compact, @"(?:LDVST|ST)(\d{3})", RegexOptions.IgnoreCase);
            hasSize = match.Success && int.TryParse(match.Groups[1].Value, out numericSize);
        }

        if (!hasSize || numericSize < 120)
            return false;

        return compact.StartsWith("LDVST", StringComparison.Ordinal) ||
               Regex.IsMatch(compact, @"^ST\d{3}(?:R|H|EH)?$", RegexOptions.IgnoreCase) ||
               normalized.Contains("large see through") || normalized.Contains("large see-through");
    }

    private static bool TrySize(string? value, out int size)
    {
        var match = Regex.Match(value ?? string.Empty, @"\d+");
        return int.TryParse(match.Value, out size);
    }

    private static string Compact(string? value) =>
        Regex.Replace(value ?? string.Empty, @"[^A-Za-z0-9]+", string.Empty).ToUpperInvariant();

    private static string Normalize(string? value) =>
        Regex.Replace((value ?? string.Empty).ToLowerInvariant(), @"[^a-z0-9]+", " ").Trim();
}
