using System.Text.RegularExpressions;
using FlareQuotes.Core.Email;
using FlareQuotes.Core.Models;
using FlareQuotes.Infrastructure.Pdf;
using UglyToad.PdfPig;
using UglyToad.PdfPig.DocumentLayoutAnalysis.TextExtractor;
using Xunit;

namespace FlareQuotes.Tests.RegressionTests;

public sealed class FourSidedDocumentTests
{
    private const string FrontFacingUrl = "https://flarefireplaces.com/front-facing-fireplace/";
    private const string StaleUrl = "https://flarefireplaces.com/incorrect-resource/";
    private const string FsRoot = "https://flarefireplaces.com/wp-content/uploads/Data/FS/";
    private const string Dimensions = FsRoot + "Dimensions/FS70EH-Dimensions.PDF";
    private const string EditedDimensions = Dimensions + "?revision=2";

    private static ResourceLinkSet FourSidedLinks() => new()
    {
        ModelNumber = "FS-70-EH",
        Links =
        {
            ["CAD"] = FsRoot + "CAD/FS70EH.DWG",
            ["SketchUp"] = FsRoot + "SKP/FS-70-EH.skp",
            ["Dimensions"] = Dimensions,
            ["Wood Framing"] = FsRoot + "Framing/framing-FSEH-wood.pdf",
            ["Metal Framing"] = FsRoot + "Framing/framing-FSEH-metal.pdf"
        }
    };

    [Theory]
    [InlineData(false, "FS-70-EH", Dimensions, Dimensions)]
    [InlineData(true, "DVFS70E", EditedDimensions, EditedDimensions)]
    [InlineData(true, "FS-70-EH", null, null)]
    [InlineData(false, "FS-70-H", StaleUrl, null)]
    [InlineData(true, "FS-70-EH", "https://untrusted.example.test/file.pdf", null)]
    public async Task FourSidedPdfUsesOnlyMatchingDimensionsAndKeepsOtherModelsLinks(
        bool upgrade, string code, string? link, string? expected)
    {
        var fourSided = new PricedFireplaceQuote
        {
            Type = FireplaceType.Indoor,
            ModelNumber = "FS-70-EH",
            ClassicMediaDisplay = "Black Fire Glass",
            BaseLine = new() { Sku = "DVFS70EH", Price = 39525m, Url = StaleUrl },
            OptionalFeatures =
            [
                new() { Feature = "Summit Burner", Sku = "SUM70", Price = 6798m },
                new() { Feature = "Premium Media", Url = StaleUrl }
            ]
        };
        if (upgrade)
        {
            fourSided.OptionalFeatures.Add(new() { Feature = "Double Glass", Sku = "DGFS70EH", Price = 6655m });
            fourSided.OptionalFeatures.Add(new() { Feature = "Power Vent", Sku = "100IPV", Price = 3215m });
        }
        var front = new PricedFireplaceQuote
        {
            ModelNumber = "FF-60-H",
            Type = FireplaceType.Indoor,
            BaseLine = new() { Sku = "DVFF60H" },
            OptionalFeatures = [new() { Feature = "Summit Burner" }]
        };
        var fsLinks = FourSidedLinks();
        fsLinks.ModelNumber = code;
        fsLinks.Links["Product Sheet"] = StaleUrl;
        if (link is null)
            fsLinks.Links.Remove("Dimensions");
        else
            fsLinks.Links["Dimensions"] = link;
        var ffLinks = new ResourceLinkSet { ModelNumber = "FF-60-H", Links = { ["Product Sheet"] = FrontFacingUrl } };
        var priced = new PricedQuoteResult
        {
            Success = true,
            Fireplaces = [fourSided, front],
            ResourceLinks = upgrade ? [ffLinks, fsLinks] : [fsLinks, ffLinks]
        };
        var path = Path.Join(Path.GetTempPath(), $"flare-four-sided-{Guid.NewGuid():N}.pdf");
        try
        {
            await new QuestPdfQuotePdfService().BuildQuotePdfAsync(
                new QuoteRequest { Tag = priced }, path, TestContext.Current.CancellationToken);
            using var pdf = PdfDocument.Open(path);
            Assert.Equal(2, pdf.NumberOfPages);
            var page = pdf.GetPage(1);
            var fsUrls = page.GetHyperlinks().Select(item => item.Uri).ToList();
            if (expected is null)
                Assert.Empty(fsUrls);
            else
            {
                Assert.NotEmpty(fsUrls);
                Assert.All(fsUrls, url => Assert.Equal(expected, url));
            }
            var text = Regex.Replace(ContentOrderTextExtractor.GetText(page), @"\s+", " ");
            Assert.Contains("Four-Sided", text);
            Assert.Contains("RGB LEDs", text);
            Assert.Contains("Black Fire Glass", text);
            Assert.Contains(upgrade ? "5 x 8 Vent Adapter" : "8 x 11 Vent Adapter", text);
            if (upgrade)
            {
                Assert.Contains("Passive Double Glass", text);
                Assert.DoesNotContain("Safety Screens", text);
            }
            else
            {
                Assert.Contains("Invisible Mesh Safety Screens", text);
            }
            var urls = pdf.GetPage(2).GetHyperlinks().Select(link => link.Uri).ToList();
            Assert.Contains(FrontFacingUrl, urls);
            Assert.Contains("https://flarefireplaces.com/summit-burner/", urls);
            Assert.DoesNotContain(StaleUrl, urls);
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Fact]
    public void FourSidedEmailOmitsSpecFileSectionAndKeepsConsultationAndSignature()
    {
        var priced = new PricedQuoteResult
        {
            Fireplaces =
            [
                new() { Type = FireplaceType.Indoor, Model = "Four-Sided" },
                new() { Type = FireplaceType.Indoor, BaseLine = new() { Sku = "DVFS100R" } }
            ]
        };
        var html = new EmailTemplateService().BuildHtml(new(), priced,
            [new() { ModelNumber = "FS-70-EH" }, new() { ModelNumber = "FS-100-R" }], new(), "Signature");
        Assert.Contains("attached your Four-Sided fireplace quote", html);
        Assert.DoesNotContain("Below are links", html);
        Assert.DoesNotContain("Spec Files", html);
        Assert.Contains("https://meetings.hubspot.com/kyle533/jobsite-consultation", html);
        Assert.EndsWith("Signature", html);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void FourSidedEmailIncludesReviewedResourcesInSingleAndMixedQuotes(bool mixed)
    {
        var priced = new PricedQuoteResult();
        priced.Fireplaces.Add(new() { Type = FireplaceType.Indoor, ModelNumber = "FS-70-EH" });
        var fsLinks = FourSidedLinks();
        fsLinks.FireplaceLocation = "Kitchen & Dining";
        var sets = new List<ResourceLinkSet> { fsLinks };
        if (mixed)
        {
            priced.Fireplaces.Add(new() { Type = FireplaceType.Indoor, ModelNumber = "FF-60-H" });
            sets.Add(new() { ModelNumber = "FF-60-H", Links = { ["Product Sheet"] = FrontFacingUrl } });
            fsLinks.Links["Dimensions"] = EditedDimensions;
            fsLinks.Links.Remove("Wood Framing");
        }
        var html = new EmailTemplateService().BuildHtml(new(), priced, sets, new(), string.Empty);
        Assert.Contains("Below are links", html);
        Assert.Contains("Kitchen &amp; Dining \u2014 FS-70-EH Spec Files", html);
        foreach (var (label, url) in fsLinks.Links)
            Assert.Contains($"href=\"{url}\">{label}</a>", html);
        if (mixed)
        {
            Assert.DoesNotContain("Wood Framing", html);
            Assert.Contains("FF-60-H Spec Files", html);
            Assert.Contains(FrontFacingUrl, html);
        }
    }
}
