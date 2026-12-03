using FlareQuotes.Core.Media;
using FlareQuotes.Core.Models;
using FlareQuotes.Infrastructure.Excel;
using Xunit;

namespace FlareQuotes.Tests.RegressionTests;

public sealed class Catalog2027PricingTests
{
    private static string Path2027 => Path.Combine(AppContext.BaseDirectory, "LocalData", "pricing-2027.xlsx");

    [Theory]
    [InlineData("25", 176, 227, 244)]
    [InlineData("30", 176, 227, 244)]
    [InlineData("45", 220, 283, 271)]
    [InlineData("50", 246, 412, 339)]
    [InlineData("60", 307, 497, 373)]
    [InlineData("70", 351, 514, 472)]
    [InlineData("80", 395, 638, 509)]
    [InlineData("100", 492, 823, 675)]
    [InlineData("120", 220, 203, 244)]
    public async Task StoneBallSetsUseExactSkuAndPublishedPackPrice(string size, int uniform2, int uniform4, int mixed)
    {
        var fireplace = new FireplaceQuote
        {
            Model = "FF",
            Size = size,
            GlassHeight = size == "25" ? "30" : "16",
            Type = size == "120" ? FireplaceType.Large : FireplaceType.Indoor,
            Quantity = 2
        };
        foreach (var media in MediaCatalog.Premium.Where(m => m.Key.Contains("_balls_")))
            fireplace.PremiumMedia.Add(new MediaSelection { Key = media.Key, DisplayName = media.DisplayName, IsPremium = true });
        var result = await new ClosedXmlPriceBookService().BuildPricedQuoteAsync(
            new QuoteRequest { Fireplaces = [fireplace] }, Path2027, TestContext.Current.CancellationToken);
        Assert.True(result.Success, result.Message);
        var lines = Assert.Single(result.Fireplaces).OptionalFeatures;
        Assert.Equal(9, lines.Count);
        var suffix = size == "120" ? string.Empty : "-" + size;
        foreach (var color in new[] { "G", "W", "B" })
        {
            foreach (var (variant, price) in new[] { ("U2", uniform2), ("U4", uniform4), ("M", mixed) })
            {
                var line = Assert.Single(lines, item => item.Sku == $"PSB{color}{variant}{suffix}");
                Assert.Equal(2, line.Quantity);
                Assert.Equal(price * 2m, line.Price);
            }
        }
    }

    [Theory]
    [InlineData("FF", "60", FireplaceType.Indoor, "LUV70", 350)]
    [InlineData("TRBON46", "46", FireplaceType.Traditional, "LUV70", 350)]
    [InlineData("FFPASS", "30", FireplaceType.Indoor, "LUV70", 350)]
    [InlineData("STPASS", "30", FireplaceType.IndoorSeeThrough, "STRDLUV140", 700)]
    [InlineData("STOD", "60", FireplaceType.IndoorOutdoorSeeThrough, "STRDLUV140", 700)]
    [InlineData("ST", "45", FireplaceType.IndoorSeeThrough, "STRDLUV100", 561)]
    [InlineData("RD", "80", FireplaceType.Indoor, "STRDLUV200", 840)]
    public async Task IntakeKitMatchesWidthAndStyle(string model, string size, FireplaceType type, string sku, int price)
    {
        var input = new FireplaceQuote
        {
            Type = type,
            Model = model,
            Size = size,
            GlassHeight = "24",
            Features = [new FeatureSelection { DisplayName = "Air Intake Louver" }]
        };
        var result = await new ClosedXmlPriceBookService().BuildPricedQuoteAsync(
            new QuoteRequest { Fireplaces = [input] }, Path2027, TestContext.Current.CancellationToken);
        Assert.True(result.Success, result.Message);
        var line = Assert.Single(Assert.Single(result.Fireplaces).OptionalFeatures);
        Assert.Equal(sku, line.Sku);
        Assert.Equal((decimal)price, line.Price);
    }

    [Fact]
    public async Task MissingModernPackAndIntakePricesPreventOutput()
    {
        var service = new ClosedXmlPriceBookService();
        var workbook = await service.LoadAsync(Path2027, TestContext.Current.CancellationToken);
        workbook.Rows.RemoveAll(row => row.Sku is "PSBBU4-60" or "STRDLUV140");
        var input = new FireplaceQuote
        {
            Type = FireplaceType.IndoorSeeThrough,
            Model = "ST",
            Size = "60",
            GlassHeight = "24",
            Features = [new FeatureSelection { DisplayName = "Air Intake Louver" }],
            PremiumMedia = [new MediaSelection { Key = "black_balls_4", DisplayName = "Matte Black 4 inch Stone Balls", IsPremium = true }]
        };
        var result = await service.BuildPricedQuoteAsync(
            new QuoteRequest { Fireplaces = [input] }, Path2027, TestContext.Current.CancellationToken);
        Assert.False(result.Success);
        Assert.All(Assert.Single(result.Fireplaces).OptionalFeatures, line => Assert.Null(line.Price));
    }
}
