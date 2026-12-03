using FlareQuotes.Core.Models;
using FlareQuotes.Infrastructure.Excel;
using Xunit;

namespace FlareQuotes.Tests.RegressionTests;

public sealed class LargeOptionsPricingTests
{
    private static string Path2027 => Path.Combine(AppContext.BaseDirectory, "LocalData", "pricing-2027.xlsx");

    [Theory]
    [InlineData("120", 1157, "SKLRG2", 3730)]
    [InlineData("140", 1157, "SKLRG2", 3730)]
    [InlineData("160", 1157, "SKLRG2", 3730)]
    [InlineData("180", 1157, "SKLRG3", 5585)]
    [InlineData("200", 1415, "SKLRG2", 3730)]
    [InlineData("210", 1415, "SKLRG3", 5585)]
    [InlineData("240", 1415, "SKLRG3", 5585)]
    [InlineData("280", 1415, "SKLRG4", 7460)]
    [InlineData("300", 1928, "SKLRG3", 5585)]
    [InlineData("320", 1928, "SKLRG4", 7460)]
    [InlineData("340", 1928, "SKLRG5", 9324)]
    [InlineData("400", 2572, "SKLRG4", 7460)]
    public async Task OptionsMatchPublishedLargeStyleWidthAndHeight(string width, int rgbMsrp, string kitSku, int kitMsrp)
    {
        var request = new QuoteRequest();
        foreach (var model in new[] { "FF", "LC", "RC", "DC" })
        {
            foreach (var height in new[] { "16", "24" })
            {
                request.Fireplaces.Add(new FireplaceQuote
                {
                    Type = FireplaceType.Large,
                    Model = model,
                    Size = width,
                    GlassHeight = height,
                    Quantity = 2,
                    Features = [new() { DisplayName = "RGB LEDs" }, new() { DisplayName = "Reflective Side Panels" },
                                new() { DisplayName = "Summer Kit" }]
                });
            }
        }

        var priced = await new ClosedXmlPriceBookService().BuildPricedQuoteAsync(request, Path2027, TestContext.Current.CancellationToken);
        Assert.True(priced.Success, priced.Message);
        Assert.Equal(8, priced.Fireplaces.Count);
        foreach (var fireplace in priced.Fireplaces)
        {
            var regular = fireplace.GlassHeight == "16";
            Assert.Equal($"LDV{fireplace.Model}{width}{(regular ? string.Empty : "H")}", fireplace.BaseLine.Sku);
            var lines = fireplace.OptionalFeatures;
            Assert.Equal(fireplace.Model == "DC" ? 2 : 3, lines.Count);
            Assert.Equal(rgbMsrp * 2m, Assert.Single(lines, item => item.Sku == "RGB" + width).Price);
            Assert.Equal(kitMsrp * 2m, Assert.Single(lines, item => item.Sku == kitSku).Price);
            if (fireplace.Model != "DC")
            {
                var sku = $"RBS{fireplace.Model}L{(regular ? "R" : "H")}";
                Assert.Equal(regular ? 438m : 570m, Assert.Single(lines, item => item.Sku == sku).Price);
            }
            Assert.All(lines, item => Assert.Equal("Large Price Book", item.SourceSheet));
        }
    }

    [Fact]
    public async Task MissingLargeRowsNeverBorrowAnotherHeightWidthStyleOrKitVariant()
    {
        var service = new ClosedXmlPriceBookService();
        var workbook = await service.LoadAsync(Path2027, TestContext.Current.CancellationToken);
        workbook.Rows.RemoveAll(row => row.SheetName == "Large Price Book" &&
                                      row.Sku is "LDVRC120" or "RBSRCLR" or "RGB120" or "SKLRG2");
        var input = new FireplaceQuote
        {
            Type = FireplaceType.Large,
            Model = "RC",
            Size = "120",
            GlassHeight = "16",
            Features = [new() { DisplayName = "RGB LEDs" }, new() { DisplayName = "Reflective Side Panels" },
                        new() { DisplayName = "Summer Kit" }]
        };
        var result = await service.BuildPricedQuoteAsync(new QuoteRequest { Fireplaces = [input] },
                                                         Path2027, TestContext.Current.CancellationToken);
        Assert.False(result.Success);
        var fireplace = Assert.Single(result.Fireplaces);
        Assert.Null(fireplace.BaseLine.Price);
        Assert.Equal(3, fireplace.OptionalFeatures.Count);
        Assert.All(fireplace.OptionalFeatures, line => Assert.Null(line.Price));
    }
}
