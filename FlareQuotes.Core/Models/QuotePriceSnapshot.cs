using System.Globalization;

namespace FlareQuotes.Core.Models;

public sealed class QuotePriceSnapshot
{
    private static readonly CultureInfo Us = CultureInfo.GetCultureInfo("en-US");

    public string QuoteNumber { get; init; } = string.Empty;
    public string QuoteDate { get; init; } = string.Empty;
    public string Catalog { get; init; } = string.Empty;
    public decimal TotalMsrp { get; init; }
    public decimal TotalAfterDiscount { get; init; }
    // An older recall entry contains a date but no historic price evidence.
    public List<QuotedLine>? Lines { get; init; }

    public sealed record QuotedLine(string Model, string Room, string Kind, string Sku, string Description,
                                    int Quantity, decimal Amount);

    public static QuotePriceSnapshot Capture(QuoteRequest request, PricedQuoteResult quote)
    {
        var lines = new List<QuotedLine>();
        foreach (var fireplace in quote.Fireplaces)
        {
            var model = string.IsNullOrWhiteSpace(fireplace.ModelNumber) ? fireplace.FireplaceLabel : fireplace.ModelNumber;
            var room = fireplace.FireplaceLocation.Trim();
            AddLine(fireplace.BaseLine, "Fireplace");
            foreach (var option in fireplace.OptionalFeatures)
                AddLine(option, "Option");
            if (!string.IsNullOrWhiteSpace(fireplace.ClassicMediaDisplay))
                lines.Add(new(model, room, "Included media", string.Empty, fireplace.ClassicMediaDisplay,
                    fireplace.Quantity, 0m));
            if (fireplace.HasDiscount)
                lines.Add(new(model, room, "Discount", string.Empty,
                    $"{fireplace.DiscountPercent.ToString("0.##", Us)}% fireplace discount", fireplace.Quantity,
                    -fireplace.DiscountAmount));

            void AddLine(PriceLine line, string kind)
            {
                if (line.Price is not { } amount)
                    return;
                var name = string.IsNullOrWhiteSpace(line.Feature) ? kind : line.Feature;
                lines.Add(new(model, room, kind, line.Sku, name, line.Quantity, Money(amount)));
            }
        }

        return new()
        {
            QuoteNumber = request.QuoteNumber,
            QuoteDate = request.QuoteDate,
            Catalog = quote.PriceBookLabel,
            TotalMsrp = Money(quote.TotalMsrp),
            TotalAfterDiscount = Money(quote.TotalAfterDiscount),
            Lines = lines
        };
    }

    public (string Summary, IReadOnlyList<string> Details) Compare(QuotePriceSnapshot current)
    {
        if (Lines is null)
            return ($"Recalled quote from {QuoteDate}. Original prices were not recorded.",
                [$"Current {current.QuoteNumber} · {current.QuoteDate} · {current.Catalog} · {Currency(current.TotalAfterDiscount)}"]);

        var difference = current.TotalAfterDiscount - TotalAfterDiscount;
        var change = difference == 0 ? "same total" : difference > 0 ? $"up {Currency(difference)}" : $"down {Currency(-difference)}";
        var details = new List<string>
        {
            $"Original {QuoteNumber} · {QuoteDate} · {Catalog}",
            $"Current {current.QuoteNumber} · {current.QuoteDate} · {current.Catalog}",
            $"MSRP before discounts  {Currency(TotalMsrp)} → {Currency(current.TotalMsrp)}"
        };
        var previousLines = GroupLines(Lines);
        var currentLines = GroupLines(current.Lines ?? []);
        var initialCount = details.Count;
        foreach (var key in previousLines.Keys.Union(currentLines.Keys))
        {
            previousLines.TryGetValue(key, out var before);
            currentLines.TryGetValue(key, out var after);
            if (before == after)
                continue;
            var row = (after ?? before)!;
            var place = string.IsNullOrWhiteSpace(row.Room) ? row.Model : $"{row.Room} · {row.Model}";
            var sku = string.IsNullOrWhiteSpace(row.Sku) ? string.Empty : $" ({row.Sku})";
            var description = before is not null && after is not null && before.Description != after.Description
                ? $"{before.Description} → {after.Description}" : row.Description;
            var label = $"{place} · {description}{sku}";
            details.Add(before is null ? $"Added {label} · {Describe(row)}" :
                        after is null ? $"Removed {label} · {Describe(row)}" :
                        $"{label} · {Describe(before)} → {Describe(after)}");
        }
        var changedCount = details.Count - initialCount;
        var summary = $"Quote {QuoteNumber} · {Currency(TotalAfterDiscount)} → {Currency(current.TotalAfterDiscount)} ({change})";
        if (changedCount == 0)
            details.Add("All priced items and quantities match.");
        else
            summary += changedCount == 1 ? " · 1 changed line" : $" · {changedCount} changed lines";
        return (summary, details);
    }

    private static Dictionary<(string, string, string, string), QuotedLine> GroupLines(IEnumerable<QuotedLine> lines) =>
        lines.GroupBy(line => (line.Model, line.Room, line.Kind, string.IsNullOrWhiteSpace(line.Sku) ? line.Description : line.Sku))
             .ToDictionary(group => group.Key, group => group.First() with
             {
                 Quantity = group.Sum(line => line.Quantity),
                 Amount = group.Sum(line => line.Amount)
             });

    private static string Describe(QuotedLine line) => line.Kind == "Included media"
        ? $"qty {line.Quantity}, included" : $"qty {line.Quantity}, {Currency(line.Amount)}";
    private static decimal Money(decimal value) => decimal.Round(value, 2, MidpointRounding.AwayFromZero);
    private static string Currency(decimal value) => value.ToString(value == decimal.Truncate(value) ? "C0" : "C2", Us);
}
