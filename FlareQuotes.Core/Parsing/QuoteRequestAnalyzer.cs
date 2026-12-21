using System.Text.RegularExpressions;
using FlareQuotes.Core.Features;
using FlareQuotes.Core.Media;
using FlareQuotes.Core.Models;
using FlareQuotes.Core.Services;

namespace FlareQuotes.Core.Parsing;

public sealed record QuoteRequestAnalysis(QuoteRequest Request, IReadOnlyList<QuoteRequestUnit> Units,
    IReadOnlyList<string> Warnings);

public sealed record QuoteRequestUnit(QuoteRequest Request, string RawText, int? Quantity,
    IReadOnlyList<string> Warnings, bool HasExclusions);

public static class QuoteRequestAnalyzer
{
    private const RegexOptions IgnoreCase = RegexOptions.IgnoreCase | RegexOptions.CultureInvariant;
    private static readonly Regex ModelLabel = new(@"^\s*(?:(?:fireplace\s+)?(?:model|style)|sku)\s*:", IgnoreCase);
    private static readonly Regex LocationLabel = new(@"^\s*(?:fireplace\s+location|location|room)\s*:\s*(?<room>.+)$", IgnoreCase);
    private static readonly Regex RoomHeading = new(
        @"^\s*(?:(?:unit|fireplace|room)\s*#?\d+\s*[:\p{Pd}]\s*)?(?<room>[\p{L}][\p{L}0-9 &'’]{0,48}?)\s*(?::|[\p{Pd}])\s*$", IgnoreCase);
    private static readonly Regex PlainRoom = new(
        @"^(?:(?:[\p{L}]+ )*(?:room|bedroom|kitchen|patio|office|suite|den|basement|lobby|atrium|deck|terrace|bathroom|lounge|porch|library|foyer))$", IgnoreCase);
    private static readonly Regex Style = new(
        @"\b(?:(?:outdoor(?: vent[\p{Pd} ]free)?|large|indoor|vent[\p{Pd} ]free) )?(?:front[\p{Pd} ]facing|see[\p{Pd} ]through|(?:left|right|double) corner|room definer|four[\p{Pd} ]sided|traditional (?:summit|bonfire))\b", IgnoreCase);
    internal static bool IsRequestDescription(string text) =>
        PlainRoom.IsMatch(text) || Style.IsMatch(text) || QuantityField.IsMatch(text);
    private static readonly Regex Dimension = new(
        """\b(?:(?<width>size|width|length)|(?:glass\s+)?height)[ \t]*[:=]?[ \t]*(?<value>\d+|extra[ -]?high|standard|regular|high|eh|e|h|r)\b|\b(?<value>\d{2,3})[ \t]*(?:["”″]|[- ]?inch(?:es)?|in)?[ \t]*(?:(?<width>wide|width)|glass(?: height)?|high)\b""", IgnoreCase);
    private static readonly Regex WidthByHeight = new(
        """\b(?<width>\d{2,3})\s*(?:["”″]|inches|inch|in)?\s*[x×]\s*(?<height>\d{2})\b""", IgnoreCase);
    private static readonly string[] NumberWords = ["zero", "one", "two", "three", "four", "five", "six", "seven", "eight", "nine", "ten"];
    private static readonly Regex QuantityField = new(
        @"\b(?:qty|quantity|number of (?:fireplaces|units))\b\.?[ \t]*(?:of|[:=#])?[ \t]*(?<qty>[-+]?\d+(?:\.\d+)?|\w+)\b" +
        @"|\b(?<qty>\d+|" + string.Join('|', NumberWords) + @")\s+(?:fireplaces|units)\b", IgnoreCase);

    public static QuoteRequestAnalysis Analyze(string? rawText, IQuoteRequestParser parser)
    {
        var text = rawText ?? string.Empty;
        var request = parser.Parse(text);
        var units = SplitUnits(text).Select(block => AnalyzeUnit(block, parser)).ToList();
        var warnings = units.SelectMany(unit => unit.Warnings).ToList();
        if (units.Count > 1 && Regex.IsMatch(text, @"\b(?:or|versus|vs|either|alternatively)\b", IgnoreCase))
            warnings.Add("These may be alternative fireplaces. Confirm which models to include.");
        return new(request, units, warnings);
    }

    private sealed record Block(string Raw, string Location);

    private static IEnumerable<Block> SplitUnits(string text)
    {
        // A room header can precede the model or a form can put Location after it.
        // Never run the option detectors against the entire multi-fireplace email.
        var lines = new List<string>();
        var room = string.Empty;
        var hasModel = false;
        var hasCode = false;
        var hasStyleField = false;
        foreach (var line in LogicalLines(text))
        {
            var code = DefaultQuoteRequestParser.BaseCode.Match(line);
            var modelLabel = ModelLabel.IsMatch(line);
            var anchor = code.Success ? code : Style.Match(line);
            var model = modelLabel || anchor.Success;
            var prefix = anchor.Success ? line[..anchor.Index].Trim() : line.Trim();
            if (!modelLabel && anchor.Success)
                prefix = Regex.Replace(prefix, @"\s*(?:(?:fireplace )?(?:model|style)\s*:|(?:qty|quantity)\s*:?\s*\d+,?|\d+\s*[x×])\s*$", "", IgnoreCase);
            var location = LocationLabel.Match(prefix);
            var heading = RoomHeading.Match(prefix);
            var nextRoom = string.Empty;
            if (location.Success)
                nextRoom = location.Groups["room"].Value.TrimEnd(' ', '-', '–', '—', ':');
            else if (!modelLabel && !Regex.IsMatch(prefix, @"^(?:please\s+)?(?:quote|features|media|options|notes|qty|quantity|size|height|width)\b", IgnoreCase))
            {
                if (heading.Success && (anchor.Success || PlainRoom.IsMatch(heading.Groups["room"].Value)))
                    nextRoom = heading.Groups["room"].Value.Trim();
                else if (PlainRoom.IsMatch(prefix))
                    nextRoom = prefix;
            }
            // A form can describe one unit with both a SKU and a readable style,
            // in either order. Repeated codes and new rooms still start new units.
            var styleField = modelLabel && !code.Success && anchor.Success;
            var addingStyle = styleField && hasCode && !hasStyleField;
            var addingCode = code.Success && hasStyleField && !hasCode;
            var newModel = model && hasModel && !addingStyle && !addingCode;
            var roomAfterModel = hasModel && (!location.Success || model);
            var newRoom = nextRoom.Length > 0 && (room.Length > 0 || roomAfterModel);
            if (newModel || newRoom)
            {
                yield return new(string.Join('\n', lines), room);
                lines.Clear();
                hasModel = false;
                hasCode = false;
                hasStyleField = false;
                room = string.Empty;
            }
            lines.Add(line);
            hasModel |= model;
            hasCode |= code.Success;
            hasStyleField |= styleField;
            if (nextRoom.Length > 0)
                room = nextRoom;
        }
        yield return new(string.Join('\n', lines), room);
    }

    private static IEnumerable<string> LogicalLines(string text)
    {
        static bool IsContactLine(string line) => RequestOptions.ContactField.IsMatch(line) ||
            Regex.IsMatch(line, @"^\s*\d+\s+.+\s+(?:street|st|drive|dr|lane|ln|road|rd|avenue|ave|blvd)\b", IgnoreCase);

        foreach (var line in Regex.Split(text, @"\r\n?|\n|(?<!&quot);").Where(line => !IsContactLine(line)))
        {
            if (Regex.IsMatch(line, @"^\s*(?:notes?|comments?|previous quote)\s*:", IgnoreCase))
            {
                // A note may refer to a previous SKU while also saying which
                // add-ons to include or remove from the current fireplace.
                yield return Style.Replace(DefaultQuoteRequestParser.BaseCode.Replace(line, " "), " ");
                continue;
            }
            var start = 0;
            foreach (Match code in DefaultQuoteRequestParser.BaseCode.Matches(line).Skip(1))
            {
                var separator = Regex.Match(line[start..code.Index], @"(?:,|\band\b|\bthen\b)\s*([^,;:]+:\s*)?$", IgnoreCase);
                var split = separator.Success ? start + separator.Index + separator.Length - separator.Groups[1].Length : code.Index;
                yield return line[start..split].Trim();
                start = split;
            }
            yield return line[start..].Trim();
        }
    }

    private static QuoteRequestUnit AnalyzeUnit(Block block, IQuoteRequestParser parser)
    {
        var text = block.Raw;
        var parsed = parser.Parse(text);
        if (block.Location.Length > 0)
            parsed.FireplaceLocation = block.Location;
        var warnings = new List<string>();
        var code = DefaultQuoteRequestParser.BaseCode.Match(text);
        if (!code.Success && parsed.Model.Length == 0 && Style.Match(text) is { Success: true } style)
            parsed.Model = style.Value;
        var quantities = QuantityField.Matches(text).Select(m => m.Groups["qty"].Value).ToList();
        if (code.Success)
        {
            var prefix = Regex.Match(text[..code.Index], @"\b(?<qty>\d+)[ \t]*[x×][ \t]*$", IgnoreCase);
            var suffix = Regex.Match(text[(code.Index + code.Length)..], @"^[ \t]*[x×][ \t]*(?<qty>\d+)\b", IgnoreCase);
            foreach (var match in new[] { prefix, suffix }.Where(m => m.Success))
                quantities.Add(match.Groups["qty"].Value);
        }
        int? quantity = null;
        foreach (var value in quantities)
        {
            if (!int.TryParse(value, out var count))
                count = Array.IndexOf(NumberWords, value.ToLowerInvariant());
            if (count is < 1 or > 100 || (quantity.HasValue && quantity != count))
            {
                warnings.Add("Confirm a single quantity between 1 and 100 for this fireplace.");
                quantity = null;
                break;
            }
            quantity = count;
        }
        CheckDimensions(text, parsed, code, parser, warnings);
        var options = RequestOptions.Parse(text);
        if (options.Uncertain)
            warnings.Add("The request says both with and without. Confirm which options to include.");
        if (DefaultQuoteRequestParser.BaseCode.IsMatch(options.Excluded))
            warnings.Add("A fireplace model appears in an exclusion. Confirm which fireplace to quote.");
        if (options.Excluded.Length > 0 || FireplaceModelClassifier.IsFourSided(parsed.Model))
        {
            var type = FireplaceModelClassifier.DetectType(parsed.Model, parsed.Size);
            var features = new FeatureSelectionService().DetectOptions(options, type, parsed.Model, warnings);
            if (FireplaceModelClassifier.IsFourSided(parsed.Model) &&
                features.Count(feature => feature.Key is "active_heat_flex" or "passive_heat_flex" or "heat_release_louver") > 1)
                warnings.Add("Choose one heat release option for this Four-Sided fireplace.");
            if (options.Excluded.Length > 0)
                new MediaSelectionService().DetectOptions(options, type, parsed.Model, warnings);
        }
        return new(parsed, text, quantity, warnings, options.Excluded.Length > 0);
    }

    private static void CheckDimensions(string text, QuoteRequest parsed, Match code, IQuoteRequestParser parser,
        List<string> warnings)
    {
        // Decode the SKU on its own. The form parser normally prefers labeled
        // dimensions, which could otherwise silently turn one SKU into another.
        var expected = code.Success ? parser.Parse("Model: " + code.Value) : parsed;
        var styles = Style.Matches(text).Select(m => m.Value).ToArray();
        if (styles.Select(StyleName).Distinct().Count() > 1 ||
            (code.Success && styles.Any(style => !MatchesModel(style, expected.Model))))
            warnings.Add("The request names different fireplace styles. Confirm one style for this room.");
        if (code.Success && expected.Model.Length > 0 && !FireplaceModelClassifier.IsDiscontinuedCommercialModel(expected.Model))
        {
            // A generic style must not erase the price family encoded in the SKU.
            parsed.Model = expected.Model;
            if (expected.Model.StartsWith("Large ", StringComparison.Ordinal) && expected.GlassHeight.Length == 0)
                expected.GlassHeight = "16";
        }
        var widths = new HashSet<string> { expected.Size, parsed.Size };
        var heights = new HashSet<string> { expected.GlassHeight, parsed.GlassHeight };
        foreach (Match field in Dimension.Matches(text))
        {
            var value = field.Groups["value"].Value;
            if (field.Groups["width"].Success)
                widths.Add(value);
            else
                heights.Add(DefaultQuoteRequestParser.NormalizeGlassHeight(value));
        }
        foreach (Match dimensions in WidthByHeight.Matches(text))
        {
            widths.Add(dimensions.Groups["width"].Value);
            heights.Add(dimensions.Groups["height"].Value);
        }
        widths.Remove(string.Empty);
        heights.Remove(string.Empty);
        var name = code.Success ? $"{expected.Model} ({code.Value})" : parsed.Model;
        if (widths.Count > 1)
            warnings.Add($"{name} has conflicting widths. Confirm the fireplace size.");
        else if (widths.Count == 1)
            parsed.Size = widths.Single();
        if (heights.Count > 1 || (expected.Model.StartsWith("Traditional", StringComparison.Ordinal) && heights.Count > 0))
            warnings.Add($"{name} has conflicting glass height information. Confirm the glass height.");
        else if (heights.Count == 1)
            parsed.GlassHeight = heights.Single();
    }

    private static bool MatchesModel(string style, string model)
    {
        if (StyleName(style) != StyleName(model))
            return false;
        var outdoor = model.StartsWith("Outdoor Vent Free ", StringComparison.Ordinal);
        var kit = model is "STOD" or "STIO" or "STPASSOD" or "STPASSIO";
        return style.ToLowerInvariant() switch
        {
            var s when s.StartsWith("large ", StringComparison.Ordinal) => model.StartsWith("Large ", StringComparison.Ordinal),
            var s when s.StartsWith("indoor ", StringComparison.Ordinal) => !outdoor && !kit,
            var s when s.StartsWith("outdoor ", StringComparison.Ordinal) && !s.Contains("vent", StringComparison.Ordinal) => outdoor || kit,
            var s when s.Contains("vent", StringComparison.Ordinal) => outdoor,
            _ => true
        };
    }

    private static string StyleName(string model)
    {
        var normalized = Regex.Replace(model.ToLowerInvariant(), @"\b(?:large|indoor|outdoor|vent[\p{Pd} ]free)\b|[^a-z]", "");
        return normalized switch
        {
            "stod" or "stio" or "stpass" or "stpassod" or "stpassio" => "seethrough",
            "ffpass" => "frontfacing",
            "traditionalsummit" => "traditional",
            _ => normalized
        };
    }
}
