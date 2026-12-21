using FlareQuotes.Core.Paths;
using FlareQuotes.Core.Models;
using FlareQuotes.Infrastructure.Excel;
using Xunit;

namespace FlareQuotes.Tests.RegressionTests;

public sealed class PricingCatalogTests
{
    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("  ")]
    public void DefaultWorkbookIsThe2027Edition(string? configuredPath)
    {
        var path = PricingCatalog.Resolve(configuredPath);

        Assert.Equal(2027, PricingCatalog.BundledYear(path));
        Assert.Equal("2027 MSRP", PricingCatalog.Label(path));
        Assert.True(File.Exists(path));
    }

    [Fact]
    public async Task DefaultModelLookupUsesThePublished2027Msrp()
    {
        var request = new QuoteRequest { Model = "DVFF60R", Size = "60", GlassHeight = "16" };
        var result = await new ClosedXmlPriceBookService().FindBaseModelAsync(request, cancellationToken: TestContext.Current.CancellationToken);

        Assert.True(result.Found, result.Reason);
        Assert.Equal("DVFF60R", result.Row?.Sku);
        Assert.Equal(11827m, result.Row?.Price);
    }

    [Fact]
    public void ExplicitWorkbookAlwaysWinsEvenIfItsFilenameMatchesTheBundle()
    {
        var custom = Path.Combine(Path.GetTempPath(), "team-price-overrides", "pricing-2027.xlsx");

        Assert.Equal(custom, PricingCatalog.Resolve(custom));
        Assert.Null(PricingCatalog.BundledYear(custom));
    }

    [Fact]
    public async Task MissingCustomWorkbookStopsQuoteWithRecoveryInstructions()
    {
        var custom = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"), "custom.xlsx");
        var result = await new ClosedXmlPriceBookService().BuildPricedQuoteAsync(
            new QuoteRequest(), PricingCatalog.Resolve(custom), TestContext.Current.CancellationToken);

        Assert.False(result.Success);
        Assert.Contains("Settings", result.Message, StringComparison.Ordinal);
        Assert.DoesNotContain(custom, result.Message, StringComparison.OrdinalIgnoreCase);
    }
}
