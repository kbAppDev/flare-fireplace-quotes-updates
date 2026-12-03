using System.Text.Json;
using FlareQuotes.Core.Models;
using Xunit;

namespace FlareQuotes.Tests.PricingTests;

public sealed class QuotePriceSnapshotTests
{
    [Fact]
    public void CapturesActualAmountsAndComparesQuantitiesDiscountsAndChangedOptions()
    {
        var before = Capture("Q-1", "2026 MSRP", 1, 1000m, 10m, "OLD", 75m);
        var after = Capture("Q-2", "2027 MSRP", 2, 2100m, 5m, "NEW", 150m);
        var stored = JsonSerializer.Deserialize<QuotePriceSnapshot>(JsonSerializer.Serialize(before))!;
        var (summary, detail) = stored.Compare(after);

        Assert.Contains("Q-1", summary);
        Assert.Contains("$975 → $2,145 (up $1,170)", summary);
        Assert.Contains(detail, line => line.Contains("Q-1") && line.Contains("2026 MSRP"));
        Assert.Contains(detail, line => line.Contains("Q-2") && line.Contains("2027 MSRP"));
        Assert.Contains(detail, line => line.Contains("Great Room") && line.Contains("qty 1, $1,000 → qty 2, $2,100"));
        Assert.Contains(detail, line => line.StartsWith("Added") && line.Contains("NEW"));
        Assert.Contains(detail, line => line.StartsWith("Removed") && line.Contains("OLD"));
        Assert.Contains(detail, line => line.StartsWith("Removed") && line.Contains("10% fireplace discount"));
        Assert.Contains(detail, line => line.StartsWith("Added") && line.Contains("5% fireplace discount"));
        Assert.Contains(stored.Compare(before).Details, line => line == "All priced items and quantities match.");
    }

    [Fact]
    public void EqualTotalOptionSwapIsVisibleInTheSummaryAndDetails()
    {
        var before = Capture("Q-1", "2027 MSRP", 1, 1000m, 0, "FINISH-A", 90m);
        var after = Capture("Q-2", "2027 MSRP", 1, 1000m, 0, "FINISH-B", 90m);
        var (summary, details) = before.Compare(after);

        Assert.Contains("same total", summary);
        Assert.Contains("2 changed lines", summary);
        Assert.Contains(details, entry => entry.StartsWith("Removed") && entry.Contains("FINISH-A"));
        Assert.Contains(details, entry => entry.StartsWith("Added") && entry.Contains("FINISH-B"));
    }

    [Fact]
    public void IncludedMediaSwapsAppearEvenThoughThePriceIsUnchanged()
    {
        var before = Capture("Q-1", "2027 MSRP", 1, 1000m, 0, "OPTION", 90m, "Black glass");
        var after = Capture("Q-2", "2027 MSRP", 1, 1000m, 0, "OPTION", 90m, "Gray glass");
        var (summary, details) = before.Compare(after);

        Assert.Contains("same total", summary);
        Assert.Contains(details, line => line.Contains("Removed") && line.Contains("Black glass") && line.Contains("included"));
        Assert.Contains(details, line => line.Contains("Added") && line.Contains("Gray glass") && line.Contains("included"));
    }

    [Fact]
    public void OlderEntriesDisplayCurrentPricesAndNeverInferOriginalAmounts()
    {
        var before = new QuotePriceSnapshot { QuoteDate = "12/10/2026" };
        var after = Capture("Q-2", "2027 MSRP", 1, 1050m, 0, "NEW", 75m);
        var (summary, details) = before.Compare(after);

        Assert.Contains("12/10/2026", summary);
        Assert.Contains("Original prices were not recorded", summary);
        Assert.DoesNotContain("$", summary);
        Assert.Contains("$1,125", Assert.Single(details));
    }

    private static QuotePriceSnapshot Capture(string number, string catalog, int quantity, decimal baseMsrp,
                                             decimal discount, string optionSku, decimal optionMsrp,
                                             string classicMedia = "") =>
        QuotePriceSnapshot.Capture(new QuoteRequest { QuoteNumber = number }, new PricedQuoteResult
        {
            PriceBookLabel = catalog,
            Fireplaces =
            [
                new PricedFireplaceQuote
                {
                    ModelNumber = "DVFF60R", FireplaceLocation = "Great Room", Quantity = quantity, ClassicMediaDisplay = classicMedia,
                    BaseLine = new PriceLine { Sku = "DVFF60R", Price = baseMsrp, Quantity = quantity },
                    DiscountPercent = discount, DiscountEligibleMsrp = baseMsrp,
                    OptionalFeatures = [new PriceLine { Feature = "Accessory", Sku = optionSku, Price = optionMsrp }]
                }
            ]
        });
}
