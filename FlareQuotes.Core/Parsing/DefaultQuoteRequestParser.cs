using System.Text.RegularExpressions;
using FlareQuotes.Core.Email;
using FlareQuotes.Core.Features;
using FlareQuotes.Core.Media;
using FlareQuotes.Core.Models;
using FlareQuotes.Core.Services;

namespace FlareQuotes.Core.Parsing;

public sealed class DefaultQuoteRequestParser : IQuoteRequestParser
{
    public QuoteRequest Parse(string rawText)
    {
        rawText ??= string.Empty;
        var request = new QuoteRequest { RawRequestText = rawText };

        request.ProjectName = FindValue(rawText, "Project Name", "Project");
        request.ClientName =
            FindValue(rawText, "Name", "Client Name", "Customer Name", "Customer", "Client", "Contact Name");
        request.Email = EmailAddressNormalizer.ExtractFirstOrEmpty(rawText);
        request.Phone = NormalizePhone(FindValue(rawText, "Phone", "Telephone", "Tel", "Cell", "Mobile"));
        if (string.IsNullOrWhiteSpace(request.Phone))
            request.Phone = NormalizePhone(
                Regex.Match(rawText, @"(?:\+?1[\s\-.]?)?(?:\(?\d{3}\)?[\s\-.]?)\d{3}[\s\-.]?\d{4}").Value);
        request.Postal = FindValue(rawText, "Postal", "Postal Code", "Zip", "ZIP Code");
        request.ProjectAddress = FindValue(rawText, "Project Address", "Address");
        request.InstallDate = FindValue(rawText, "Estimated Install Date", "Install Date");
        request.FireplaceLocation = FindValue(rawText, "Fireplace Location", "Location");
        request.Model = FindValue(rawText, "Model", "Fireplace Model", "Fireplace Style", "Style");
        request.Size = CleanInches(FindValue(rawText, "Size", "Fireplace Size", "Fireplace Width", "Width", "Length"));
        var labeledHeight = NormalizeGlassHeight(FindValue(rawText, "Glass Height", "Height"));
        request.GlassHeight = FirstNonBlank(labeledHeight, ExtractGlassHeightFromModelCode(request.Model),
                                            ExtractGlassHeightFromModelCode(rawText));

        var modelInput = FirstNonBlank(request.Model, FindCompleteFireplaceCode(rawText));
        if (string.IsNullOrWhiteSpace(modelInput))
        {
            // A model code takes precedence over unlabeled prose and contact initials.
            var unlabeledText = string.Join("\n", rawText.Split('\n').Where(line =>
                !line.Contains(':') || Regex.IsMatch(line, @"(?i)^\s*(?:please\s+)?(?:quote|sku)\s*:")));
            modelInput = FirstNonBlank(FireplaceModelClassifier.FindFourSidedModel(unlabeledText), Regex.Match(
                unlabeledText, @"\bcommercial\s+(?:fireplace|front[\p{Pd} ]+facing|see[\p{Pd} ]+through)\b",
                RegexOptions.IgnoreCase | RegexOptions.CultureInvariant).Value);
        }
        if (FireplaceModelClassifier.FindFourSidedModel(modelInput).Length > 0 ||
            FireplaceModelClassifier.IsDiscontinuedCommercialModel(modelInput))
            request.Model = modelInput;

        if (FireplaceModelClassifier.TryDecodeFourSided(modelInput, out var width, out var height))
        {
            // Keep conflicting inputs together for validation. Do not silently
            // substitute the dimensions from a different SKU in the request.
            var conflict = (width.Length > 0 && request.Size.Length > 0 && width != request.Size) ||
                           (height.Length > 0 && labeledHeight.Length > 0 && height != labeledHeight);
            request.Model = conflict ? modelInput : "Four-Sided";
            request.Size = FirstNonBlank(request.Size, width);
            request.GlassHeight = FirstNonBlank(labeledHeight, height);
        }
        else if (TryDecodeCompleteFireplaceCode(modelInput) is { } decodedModel)
        {
            request.Model = decodedModel.Model;
            request.Size = FirstNonBlank(request.Size, decodedModel.Size);
            request.GlassHeight = decodedModel.Model is "FFPASS" or "STPASS"
                ? decodedModel.GlassHeight : FirstNonBlank(request.GlassHeight, decodedModel.GlassHeight);
        }

        request.RawFeaturesText = FindValue(rawText, "Features", "Additional Features", "Options");

        if (string.IsNullOrWhiteSpace(request.ClientName))
        {
            request.ClientName = GuessClientName(rawText, request.Email);
        }

        return request;
    }

    private static string FindValue(string text, params string[] labels)
    {
        foreach (var label in labels)
        {
            var match = Regex.Match(text, $@"(?im)^[^\S\r\n]*{Regex.Escape(label)}[^\S\r\n]*:[^\S\r\n]*(.*?)[^\S\r\n]*$");
            if (match.Success)
                return match.Groups[1].Value.Trim();
        }
        return string.Empty;
    }

    private static string CleanInches(string value)
    {
        var m = Regex.Match(value ?? string.Empty, @"\d+");
        return m.Success ? m.Value : (value ?? string.Empty).Trim();
    }

    private static string ExtractGlassHeightFromModelCode(string? value)
    {
        var text = value ?? string.Empty;
        if (string.IsNullOrWhiteSpace(text))
            return string.Empty;

        // Examples: FF-80-H, FF80H, FF-80-EH, FF80EH.
        // EH is listed before E/H so the 30\" suffix wins correctly.
        var match = Regex.Match(text, @"(?i)\b[A-Z]{1,10}[-\s]*\d{2,3}[-\s]*(EH|E|H|R)\b");
        return match.Success ? NormalizeGlassHeight(match.Groups[1].Value) : string.Empty;
    }

    // Reuse the same ordered SKU grammar for both the single-unit parser and
    // multi-unit boundaries. Do not split a DG-FS or RD-TRA upgrade into a unit.
    internal static readonly Regex BaseCode = new(
        @"(?<![\w@.])(?<!\b(?:DG|RB|RD|NT|BL|LS)[\p{Pd} ]+)(?:" +
        FireplaceModelClassifier.CommercialSkuPattern +
        @"|FLARE[\p{Pd} ]+(?:VFF|VST|VLC|VRC|VDC|FF|ST|LC|RC|DC|RD|TRA)[\p{Pd} ]*\d{2,3}(?:[\p{Pd} ]*(?:EH|E|H|R))?" +
        @"|PASS[\p{Pd} ]*(?:FF|ST)[\p{Pd} ]*30[\p{Pd} ]*EH" +
        @"|(?:DV[\p{Pd} ]*)?ST[\p{Pd} ]*\d{2,3}[\p{Pd} ]*(?:EH|E|H|R)?[\p{Pd} ]*(?:OD|IO)" +
        @"|(?:DV[\p{Pd} ]*)?(?:FF|ST|LC|RC|DC|RD)[\p{Pd} ]*\d{2,3}[\p{Pd} ]*(?:EH|E|H|R)" +
        @"|(?:FLARE[\p{Pd} ]*|DV[\p{Pd} ]*)?(?:FS|4S)[\p{Pd} ]*\d{2,3}(?:[\p{Pd} ]*(?:EH|E|H|R|[X×] *\d{2}))?" +
        @"|(?:VFFF|VFST|VFLC|VFRC|VFDC|VFF|VST|VLC|VRC|VDC)[\p{Pd} ]*\d{2,3}(?:[\p{Pd} ]*(?:EH|H|R))?" +
        @"|LDV[\p{Pd} ]*(?:FF|LC|RC|DC)[\p{Pd} ]*\d{3}(?:[\p{Pd} ]*H)?" +
        @"|(?:FLARE[\p{Pd} ]*)?(?:TRA?[\p{Pd} ]*BON|BON[\p{Pd} ]*TRA?)[\p{Pd} ]*(?:42|46)" +
        @"|DVTRA[\p{Pd} ]*\d{2,3}|TRA?[\p{Pd} ]*(?:42|46)" +
        @"|DVPA(?:FF|ST)|(?:FF|ST)[\p{Pd} ]*PASS(?:[\p{Pd} ]*(?:OD|IO))?|PASS[\p{Pd} ]*(?:FF|ST)" +
        @")\b(?![\p{Pd}@]\w|\.\w)", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    private static string FindCompleteFireplaceCode(string? value)
    {
        var text = value ?? string.Empty;
        var commercial = Regex.Match(text, FireplaceModelClassifier.CommercialSkuPattern, RegexOptions.IgnoreCase);
        return commercial.Success ? commercial.Value : BaseCode.Match(text).Value;
    }

    private static DecodedFireplaceCode? TryDecodeCompleteFireplaceCode(string? value)
    {
        var compact = Regex.Replace(FireplaceModelClassifier.NormalizeCatalogModel(value), @"[^A-Za-z0-9]", string.Empty).ToUpperInvariant();

        if (compact is "FFPASS" or "PASSFF")
            return new DecodedFireplaceCode("FFPASS", "30", "60");

        if (compact is "STPASS" or "PASSST")
            return new DecodedFireplaceCode("STPASS", "30", "60");

        if (compact is "STPASSOD" or "STPASSIO")
            return new DecodedFireplaceCode(compact, "30", "60");

        var bonfire = Regex.Match(compact, @"^(?:FLARE)?(?:TRABON|TRBON|BONTR|BONTRA)(?<size>42|46)$");
        if (bonfire.Success)
            return new DecodedFireplaceCode("Traditional Bonfire", bonfire.Groups["size"].Value, string.Empty);

        var traditional = Regex.Match(compact, @"^(?:DVTRA(?<size>\d{2,3})|(?:TRA|TR)(?<size>42|46))$");
        if (traditional.Success)
            return new DecodedFireplaceCode("Traditional", traditional.Groups["size"].Value, string.Empty);

        var large = Regex.Match(compact, @"^LDV(?<style>FF|LC|RC|DC)(?<size>\d{3})(?<height>H)?$");
        if (large.Success)
        {
            return new DecodedFireplaceCode(
                $"Large {ReadableStyle(large.Groups["style"].Value)}",
                large.Groups["size"].Value,
                large.Groups["height"].Success ? "24" : string.Empty);
        }

        var indoorOutdoor = Regex.Match(compact, @"^(?:DV)?ST(?<size>\d{2,3})(?<height>EH|E|H|R)?(?<kit>OD|IO)$");
        if (indoorOutdoor.Success)
            return new DecodedFireplaceCode("ST" + indoorOutdoor.Groups["kit"].Value,
                indoorOutdoor.Groups["size"].Value, NormalizeGlassHeight(indoorOutdoor.Groups["height"].Value));

        var indoor = Regex.Match(
            compact,
            @"^(?:DV)?(?<style>FF|ST|LC|RC|DC|RD)(?<size>\d{2,3})(?<height>EH|E|H|R)$");

        if (indoor.Success)
        {
            return new DecodedFireplaceCode(
                ReadableStyle(indoor.Groups["style"].Value),
                indoor.Groups["size"].Value,
                NormalizeGlassHeight(indoor.Groups["height"].Value));
        }

        var outdoor = Regex.Match(
            compact,
            @"^(?<prefix>VFFF|VFST|VFLC|VFRC|VFDC|VFF|VST|VLC|VRC|VDC)(?<size>\d{2,3})(?<height>EH|H|R)?$");

        if (outdoor.Success)
        {
            var prefix = outdoor.Groups["prefix"].Value;
            var style = prefix switch
            {
                "VFST" or "VST" => "See Through",
                "VFLC" or "VLC" => "Left Corner",
                "VFRC" or "VRC" => "Right Corner",
                "VFDC" or "VDC" => "Double Corner",
                _ => "Front Facing"
            };
            var height = outdoor.Groups["height"].Success
                             ? NormalizeGlassHeight(outdoor.Groups["height"].Value)
                             : "16";

            return new DecodedFireplaceCode(
                $"Outdoor Vent Free {style}",
                outdoor.Groups["size"].Value,
                height);
        }

        return null;
    }

    private static string ReadableStyle(string style) => style switch
    {
        "ST" => "See Through",
        "LC" => "Left Corner",
        "RC" => "Right Corner",
        "DC" => "Double Corner",
        "RD" => "Room Definer",
        _ => "Front Facing"
    };

    private sealed record DecodedFireplaceCode(string Model, string Size, string GlassHeight);

    private static string FirstNonBlank(params string?[] values)
    {
        foreach (var value in values)
        {
            if (!string.IsNullOrWhiteSpace(value))
                return value.Trim();
        }

        return string.Empty;
    }

    internal static string NormalizeGlassHeight(string? value)
    {
        var text = (value ?? string.Empty).Trim();
        if (string.IsNullOrWhiteSpace(text))
            return string.Empty;

        var compact = Regex.Replace(text.ToUpperInvariant(), @"[^A-Z0-9]", string.Empty);

        // Order matters: EH contains H, so Extra High must be checked first.
        if (compact is "E" or "EH" || compact.Contains("EXTRAHIGH") || compact.Contains("30"))
            return "30";
        if (compact == "H" || compact.Contains("HIGH") || compact.Contains("24"))
            return "24";
        if (compact == "R" || compact.Contains("REGULAR") || compact.Contains("STANDARD") || compact.Contains("16"))
            return "16";

        var m = Regex.Match(text, @"\d+");
        return m.Success ? m.Value : text;
    }

    private static string NormalizePhone(string? value)
    {
        var digits = Regex.Replace(value ?? string.Empty, @"\D", "");
        if (digits.Length == 11 && digits.StartsWith("1"))
            digits = digits[1..];
        return digits.Length == 10 ? $"({digits[..3]}) {digits.Substring(3, 3)}-{digits[6..]}"
                                   : (value ?? string.Empty).Trim();
    }

    private static string GuessClientName(string text, string email)
    {
        var lines = text.Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries)
                        .Select(x => x.Trim())
                        .Where(x => x.Length > 1)
                        .ToList();

        foreach (var line in lines)
        {
            if (line.Contains(':') || line.Contains('@') || line.Any(char.IsDigit))
                continue;
            // Accept one-to-four-word human names, including names such as "Meg".
            // Reject punctuation-heavy text that is more likely to be model or request data.
            if (Regex.IsMatch(
                    line,
                    @"^[\p{L}][\p{L}'’.-]*(?:\s+[\p{L}][\p{L}'’.-]*){0,3}$") &&
                !QuoteRequestAnalyzer.IsRequestDescription(line) &&
                !Regex.IsMatch(line, @"(?i)^(?:no|without|with|please|include|remove|quote|exclude|add|omit|do not)\b") &&
                !OptionDescriptions.Contains(line.TrimEnd('.')))
            {
                return line;
            }
        }

        return string.Empty;
    }

    private static readonly HashSet<string> OptionDescriptions = FeatureCatalog.All.Concat(FeatureCatalog.FourSided)
        .SelectMany(option => option.Aliases.Append(option.DisplayName))
        .Concat(MediaCatalog.Classic.Concat(MediaCatalog.Premium).SelectMany(option => option.Aliases.Append(option.Label)))
        .ToHashSet(StringComparer.OrdinalIgnoreCase);
}
