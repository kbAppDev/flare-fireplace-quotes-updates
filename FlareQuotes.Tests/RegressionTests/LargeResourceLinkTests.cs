using FlareQuotes.Core.Email;
using FlareQuotes.Core.Models;
using FlareQuotes.Infrastructure.Excel;
using FlareQuotes.Infrastructure.Pdf;
using UglyToad.PdfPig;
using Xunit;

namespace FlareQuotes.Tests.RegressionTests;

public sealed class LargeResourceLinkTests
{
    private const string Root = "https://flarefireplaces.com/wp-content/uploads/Data/";
    private static readonly string PricingPath = Path.Join(AppContext.BaseDirectory, "LocalData", "pricing-2027.xlsx");

    private static QuoteRequest LargeRequest(string model, string width = "", string height = "") => new()
    {
        Fireplaces =
        [
            new FireplaceQuote
            {
                Type = FireplaceType.Large,
                Model = model,
                Size = width,
                GlassHeight = height,
                FireplaceLocation = "Great Room"
            }
        ]
    };

    public static TheoryData<string, string, string, string> LargeModels()
    {
        var cases = new TheoryData<string, string, string, string>();
        var styles = new[]
        {
            ("FF", "Large Front Facing"), ("LC", "Large Left Corner"),
            ("RC", "Large Right Corner"), ("DC", "Large Double Corner")
        };
        string[] widths = ["120", "140", "160", "180", "200", "210", "240", "280", "300", "320", "340", "400"];
        foreach (var (style, model) in styles)
        {
            foreach (var width in widths)
            {
                cases.Add(style, model, width, "16");
                cases.Add(style, model, width, "24");
            }
        }
        return cases;
    }

    [Theory]
    [MemberData(nameof(LargeModels))]
    public async Task NamedStylesUsePublishedResourcesForTheExactSizeAndHeight(
        string style, string model, string width, string height)
    {
        var sets = await new ClosedXmlPriceBookService().ResolveResourceLinksAsync(
            LargeRequest(model, width, height), PricingPath, TestContext.Current.CancellationToken);
        var set = Assert.Single(sets);
        var folder = $"{Root}{style}/";
        var suffix = height == "24" ? "H" : "R";
        // R is printed on a regular-height quote and in the SketchUp filename only.
        var fileSuffix = height == "24" ? "H" : "";
        var fileModel = $"{style}{width}{fileSuffix}";
        Assert.Equal($"{style}{width}{suffix}", set.ModelNumber);
        Assert.Equal("Great Room", set.FireplaceLocation);
        Assert.Equal($"{folder}ThreePartSpec{fileModel}.docx", set.Links["3-Part Spec"]);
        Assert.Equal($"{folder}specs-{fileModel}.pdf", set.Links["Product Sheet"]);
        Assert.Equal($"{folder}dimensions-{fileModel}.pdf", set.Links["Dimensions"]);
        Assert.Equal($"{folder}CAD-{fileModel}.DWG", set.Links["CAD"]);
        Assert.Equal(Root + "Install/Install-Manual-Large.pdf", set.Links["Installation Manual"]);
        Assert.All(set.Links.Keys, label => Assert.Equal("specific", set.Sources[label]));

        var twoVents = width is "120" or "140" or "160" or "200";
        if (twoVents)
        {
            Assert.Equal($"{folder}framing-{style}{fileSuffix}-Large-2-wood.pdf", set.Links["Wood Framing"]);
            Assert.Equal($"{folder}framing-{style}{fileSuffix}-Large-2-metal.pdf", set.Links["Metal Framing"]);
        }
        else
        {
            Assert.DoesNotContain("Wood Framing", set.Links.Keys);
            Assert.DoesNotContain("Metal Framing", set.Links.Keys);
        }

        if (style == "FF" && twoVents)
            Assert.Equal($"{folder}FF-{width}-{suffix}.skp", set.Links["SketchUp"]);
        else
            Assert.DoesNotContain("SketchUp", set.Links.Keys);
    }

    [Theory]
    [InlineData("RC120R", "RC120R", "RC120")]
    [InlineData("LDVRC120", "RC120R", "RC120")]
    [InlineData("RC120H", "RC120H", "RC120H")]
    [InlineData("LDVRC120H", "RC120H", "RC120H")]
    public async Task RightCornerCodesResolveWithoutSeparateDimensionFields(
        string code, string quoteModel, string fileModel)
    {
        var sets = await new ClosedXmlPriceBookService().ResolveResourceLinksAsync(
            LargeRequest(code), PricingPath, TestContext.Current.CancellationToken);
        var set = Assert.Single(sets);
        Assert.Equal(quoteModel, set.ModelNumber);
        Assert.Equal($"{Root}RC/specs-{fileModel}.pdf", set.Links["Product Sheet"]);
        Assert.Equal($"{Root}RC/CAD-{fileModel}.DWG", set.Links["CAD"]);
        Assert.DoesNotContain(set.Links.Values, url => url.Contains("/FF/", StringComparison.Ordinal));
    }

    [Fact]
    public async Task RightCornerRegularEmailAndRenderedPdfUseTheSamePublishedProductSheet()
    {
        const string productSheet = Root + "RC/specs-RC120.pdf";
        var request = LargeRequest("Large Right Corner", "120", "16");
        var token = TestContext.Current.CancellationToken;
        var priced = await new ClosedXmlPriceBookService().BuildPricedQuoteAsync(request, PricingPath, token);
        Assert.True(priced.Success, priced.Message);
        var set = Assert.Single(priced.ResourceLinks);
        Assert.Equal("RC120R", set.ModelNumber);
        Assert.Equal(productSheet, set.Links["Product Sheet"]);
        var html = new EmailTemplateService().BuildHtml(request, priced, priced.ResourceLinks, new(), string.Empty);
        Assert.Contains("RC120R Spec Files", html);
        Assert.DoesNotContain("specs-RC120R.pdf", html);
        foreach (var (label, url) in set.Links)
            Assert.Contains($"href=\"{url}\">{label}</a>", html);

        var path = Path.Join(Path.GetTempPath(), $"large-rc120-{Guid.NewGuid():N}.pdf");
        try
        {
            request.Tag = priced;
            await new QuestPdfQuotePdfService().BuildQuotePdfAsync(request, path, token);
            using var pdf = PdfDocument.Open(path);
            var urls = pdf.GetPage(1).GetHyperlinks().Select(link => link.Uri).ToList();
            Assert.Contains(productSheet, urls);
            Assert.DoesNotContain(Root + "RC/specs-RC120R.pdf", urls);
        }
        finally
        {
            File.Delete(path);
        }
    }
}
