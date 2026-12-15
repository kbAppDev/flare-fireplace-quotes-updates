using System.Net.Http;
using FlareQuotes.App.Services;
using FlareQuotes.Core.Models;
using FlareQuotes.Infrastructure.Excel;
using Xunit;

namespace FlareQuotes.Tests.RegressionTests;

public sealed class FourSidedPricingTests
{
    private static string Path2027 => Path.Join(AppContext.BaseDirectory, "LocalData", "pricing-2027.xlsx");

    // Indoor MSRP, January 2027, pp. 27–29. Amounts here are independent of the runtime workbook lookup.
    [Theory]
    [InlineData("50", "16", "R", 19797, 4607, 4773)]
    [InlineData("60", "16", "R", 23190, 5015, 5724)]
    [InlineData("70", "16", "R", 30545, 5447, 6798)]
    [InlineData("80", "16", "R", 31959, 5854, 7460)]
    [InlineData("100", "16", "R", 42422, 9417, 9560)]
    [InlineData("50", "24", "H", 23289, 5119, 4773)]
    [InlineData("60", "24", "H", 27283, 5569, 5724)]
    [InlineData("70", "24", "H", 35931, 6050, 6798)]
    [InlineData("80", "24", "H", 37597, 6503, 7460)]
    [InlineData("100", "24", "H", 50907, 12472, 9560)]
    [InlineData("50", "30", "EH", 25618, 5631, 4773)]
    [InlineData("60", "30", "EH", 30010, 6126, 5724)]
    [InlineData("70", "30", "EH", 39525, 6655, 6798)]
    [InlineData("80", "30", "EH", 41357, 7154, 7460)]
    [InlineData("100", "30", "EH", 55998, 12703, 9560)]
    public async Task MatchesIndoorMsrpForEveryCombination(string size, string height, string suffix,
                                                            int fireplace, int glass, int summit)
    {
        var request = new QuoteRequest
        {
            Model = "Four-Sided",
            Size = size,
            GlassHeight = height,
            FireplaceLocation = "Atrium",
            SelectedFeatures = [new() { DisplayName = "Passive Double Glass" }, new() { DisplayName = "Summit Burner" },
                                new() { DisplayName = "RGB LEDs" }]
        };
        var result = await new ClosedXmlPriceBookService().BuildPricedQuoteAsync(
            request, Path2027, TestContext.Current.CancellationToken);

        Assert.True(result.Success, result.Message);
        var priced = Assert.Single(result.Fireplaces);
        Assert.Equal(FireplaceType.Indoor, priced.Type);
        Assert.Equal($"FS-{size}-{suffix}", priced.ModelNumber);
        Assert.Equal($"DVFS{size}{suffix}", priced.BaseLine.Sku);
        Assert.Equal((decimal)fireplace, priced.BaseLine.Price);
        Assert.Contains("RGB LEDs included", priced.Description);
        Assert.Equal(2, priced.OptionalFeatures.Count);
        var barrier = Assert.Single(priced.OptionalFeatures, f => f.Sku == $"DGFS{size}{suffix}");
        Assert.Equal("Passive Double Glass", barrier.Feature);
        Assert.Equal((decimal)glass, barrier.Price);
        Assert.Equal((decimal)summit, Assert.Single(priced.OptionalFeatures, f => f.Sku == $"SUM{size}").Price);
        Assert.Equal((decimal)(fireplace + glass + summit), result.TotalMsrp);
        var set = Assert.Single(result.ResourceLinks);
        Assert.Equal(priced.ModelNumber, set.ModelNumber);
        Assert.Equal("Atrium", set.FireplaceLocation);
        const string root = "https://flarefireplaces.com/wp-content/uploads/Data/FS/";
        var extension = size == "100" && suffix == "H" ? "pdf" : "PDF";
        Assert.Equal(5, set.Links.Count);
        Assert.Equal($"{root}Dimensions/FS{size}{suffix}-Dimensions.{extension}", set.Links["Dimensions"]);
        Assert.Equal($"{root}CAD/FS{size}{suffix}.DWG", set.Links["CAD"]);
        Assert.Equal($"{root}SKP/FS-{size}-{suffix}.skp", set.Links["SketchUp"]);
        Assert.Equal($"{root}Framing/framing-FS{suffix}-wood.pdf", set.Links["Wood Framing"]);
        Assert.Equal($"{root}Framing/framing-FS{suffix}-metal.pdf", set.Links["Metal Framing"]);
        Assert.All(set.Links.Keys, key => Assert.Equal("specific", set.Sources[key]));
    }

    [Theory]
    [InlineData("DVFS70E")]
    [InlineData("DVFS70EH")]
    [InlineData("FS-70-EH")]
    [InlineData("FLARE-FS-70-EH")]
    public async Task FullCodeSuppliesDimensionsForPricingMediaAndDiscounts(string model)
    {
        var request = new QuoteRequest
        {
            Fireplaces =
            [
                new()
                {
                    Model = model, Quantity = 2, DiscountPercent = 10m, ClassicMediaDisplay = "Black Fire Glass",
                    PremiumMedia = [new() { Key = "gold_glass", DisplayName = "Gold Crushed Glass", IsPremium = true }]
                }
            ]
        };
        var result = await new ClosedXmlPriceBookService().BuildPricedQuoteAsync(
            request, Path2027, TestContext.Current.CancellationToken);
        Assert.True(result.Success, result.Message);
        var item = Assert.Single(result.Fireplaces);
        Assert.Equal("DVFS70EH", item.BaseLine.Sku);
        Assert.Equal("FS-70-EH", item.ModelNumber);
        Assert.Equal("Black Fire Glass", item.ClassicMediaDisplay);
        Assert.EndsWith("/FS/SKP/FS-70-EH.skp", Assert.Single(result.ResourceLinks).Links["SketchUp"]);
        Assert.Equal(79050m, item.BaseLine.Price);
        Assert.Equal(7905m, item.DiscountAmount);
        var media = Assert.Single(item.OptionalFeatures);
        Assert.Equal("PMDFGG", media.Sku);
        Assert.Equal(6, media.Quantity);
        Assert.Equal(504m, media.Price);
        Assert.Equal(71649m, result.TotalAfterDiscount);
    }

    [Fact]
    public async Task UsesWorkbookPricesButNeverItsFourSidedLinksOrGenericFallbacks()
    {
        var service = new ClosedXmlPriceBookService();
        var book = await service.LoadAsync(Path2027, TestContext.Current.CancellationToken);
        Assert.Single(book.Rows, row => row.Sku == "DVFS80R").Price = 12345m;
        foreach (var row in book.Rows)
            row.RawValues["URL"] = "https://flarefireplaces.com/unused";
        var request = new QuoteRequest
        {
            Model = "FS80R",
            SelectedFeatures = [new() { DisplayName = "Passive Heat Flex" }, new() { DisplayName = "Power Vent" },
                                new() { DisplayName = "Summer Kit" }],
            PremiumMedia = [new() { Key = "gold_glass", DisplayName = "Gold Crushed Glass", IsPremium = true }]
        };

        var result = await service.BuildPricedQuoteAsync(request, Path2027, TestContext.Current.CancellationToken);
        Assert.True(result.Success, result.Message);
        var priced = Assert.Single(result.Fireplaces);
        Assert.Equal(12345m, priced.BaseLine.Price);
        Assert.Empty(priced.BaseLine.Url);
        Assert.Equal(1547m, Assert.Single(priced.OptionalFeatures, f => f.Sku == "HFPK180").Price);
        Assert.Equal(3215m, Assert.Single(priced.OptionalFeatures, f => f.Sku == "100IPV").Price);
        Assert.Equal(1865m, Assert.Single(priced.OptionalFeatures, f => f.Sku == "100SK").Price);
        Assert.All(priced.OptionalFeatures, feature => Assert.Empty(feature.Url));
        Assert.All(Assert.Single(result.ResourceLinks).Links.Values, url => Assert.Contains("/Data/FS/", url));
    }

    [Theory]
    [InlineData("50", "LUV100", "HFPK100", "HFAK2570I")]
    [InlineData("60", "LUV140", "HFPK120", "HFAK2570I")]
    [InlineData("70", "LUV140", "HFPK120", "HFAK2570I")]
    [InlineData("80", "LUV200", "HFPK180", "HFAK8010I")]
    [InlineData("100", "LUV200", "HFPK180", "HFAK8010I")]
    public async Task PricesEachHeatReleaseChoiceByWidth(string size, string louver, string passive, string active)
    {
        var service = new ClosedXmlPriceBookService();
        foreach (var (feature, sku) in new[] { ("Free Flow Heat Release Louver", louver),
                                               ("Passive Heat Flex", passive), ("Active Heat Flex", active) })
        {
            var request = new QuoteRequest
            {
                Model = "FS",
                Size = size,
                GlassHeight = "R",
                SelectedFeatures = [new() { DisplayName = feature }]
            };
            var result = await service.BuildPricedQuoteAsync(request, Path2027, TestContext.Current.CancellationToken);
            Assert.True(result.Success, result.Message);
            Assert.Equal(sku, Assert.Single(Assert.Single(result.Fireplaces).OptionalFeatures).Sku);
            Assert.All(Assert.Single(result.ResourceLinks).Links.Values, url => Assert.Contains("/Data/FS/", url));
        }
    }

    [Fact]
    public async Task StaleUnsupportedOptionsCannotUseAnotherStylesPricing()
    {
        var request = new QuoteRequest
        {
            Model = "FS70H",
            SelectedFeatures = [new() { DisplayName = "Active Double Glass" }, new() { DisplayName = "Reflective Black Sides" },
                                new() { DisplayName = "Air Intake Louver" }, new() { DisplayName = "Reflective Black Back" }]
        };
        var result = await new ClosedXmlPriceBookService().BuildPricedQuoteAsync(
            request, Path2027, TestContext.Current.CancellationToken);
        Assert.False(result.Success);
        var lines = Assert.Single(result.Fireplaces).OptionalFeatures;
        Assert.Equal(4, lines.Count);
        Assert.All(lines, line => Assert.Null(line.Price));
    }

    [Fact]
    public async Task MissingRowsCannotBorrowAnotherModelHeightOrUpgrade()
    {
        var service = new ClosedXmlPriceBookService();
        var book = await service.LoadAsync(Path2027, TestContext.Current.CancellationToken);
        book.Rows.RemoveAll(row => row.Sku is "DVFS70H" or "DGFS70H" or "SUM70" or "100SK" or "100IPV");
        var request = new QuoteRequest
        {
            Model = "DVFS70H",
            SelectedFeatures = [new() { DisplayName = "Double Glass" }, new() { DisplayName = "Summit Burner" },
                                new() { DisplayName = "Summer Kit" }, new() { DisplayName = "Power Vent" }]
        };

        var result = await service.BuildPricedQuoteAsync(request, Path2027, TestContext.Current.CancellationToken);
        Assert.False(result.Success);
        var priced = Assert.Single(result.Fireplaces);
        Assert.Null(priced.BaseLine.Price);
        Assert.Equal(4, priced.OptionalFeatures.Count);
        Assert.All(priced.OptionalFeatures, feature => Assert.Null(feature.Price));
    }

    [Theory]
    [InlineData("Four-Sided", "45", "16")]
    [InlineData("Four-Sided", "70", "60")]
    [InlineData("FS", "", "24")]
    [InlineData("FS", "70", "")]
    [InlineData("DVFS70H", "60", "24")]
    [InlineData("DVFS70H", "70", "30")]
    public async Task InvalidOrConflictingDimensionsBlockPreview(string model, string size, string height)
    {
        var request = new QuoteRequest { Model = model, Size = size, GlassHeight = height };
        var result = await new ClosedXmlPriceBookService().BuildPricedQuoteAsync(
            request, Path2027, TestContext.Current.CancellationToken);
        Assert.False(result.Success);
        Assert.Empty(result.Fireplaces);
        Assert.Contains("Four-Sided", result.Message);
    }

    [Fact]
    public async Task OnlyLiveFourSidedFramingPdfsAreIncludedInReview()
    {
        var handler = new FramingHandler();
        using var client = new HttpClient(handler);
        var guides = new FourSidedFramingGuides(client);
        var request = new QuoteRequest
        {
            Fireplaces = [new() { Model = "FS70R" }, new() { Model = "FS60R" }, new() { Model = "FS80H" }]
        };
        var sets = await new ClosedXmlPriceBookService().ResolveResourceLinksAsync(
            request, Path2027, TestContext.Current.CancellationToken);
        Assert.Equal(4, await guides.RemoveUnavailableAsync(sets));
        Assert.Equal(4, handler.Requests);
        Assert.Contains("Wood Framing", sets[0].Links.Keys);
        Assert.Contains("Wood Framing", sets[1].Links.Keys);
        Assert.DoesNotContain("Wood Framing", sets[2].Links.Keys);
        Assert.All(sets, set =>
        {
            Assert.DoesNotContain("Metal Framing", set.Links.Keys);
            Assert.Contains("Dimensions", set.Links.Keys);
            Assert.Contains("CAD", set.Links.Keys);
            Assert.Contains("SketchUp", set.Links.Keys);
        });
    }

    private sealed class FramingHandler : HttpMessageHandler
    {
        public int Requests { get; private set; }

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Requests++;
            var path = request.RequestUri!.AbsolutePath;
            if (path.EndsWith("FSH-metal.pdf", StringComparison.Ordinal))
                throw new HttpRequestException();
            if (path.EndsWith("FSR-metal.pdf", StringComparison.Ordinal))
                return Task.FromResult(new HttpResponseMessage(System.Net.HttpStatusCode.NotFound));
            return Task.FromResult(new HttpResponseMessage(System.Net.HttpStatusCode.OK)
            {
                Content = new StringContent(path.EndsWith("FSR-wood.pdf", StringComparison.Ordinal) ? "%PDF-1.7" : "<html>")
            });
        }
    }
}
