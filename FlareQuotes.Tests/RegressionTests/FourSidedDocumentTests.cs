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

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task FourSidedPdfOmitsProductAndFeatureUrlsWithoutRemovingOtherModelsLinks(bool upgrade)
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
        var fsLinks = new ResourceLinkSet { ModelNumber = "FS-70-EH", Links = { ["Product Sheet"] = StaleUrl } };
        var ffLinks = new ResourceLinkSet { ModelNumber = "FF-60-H", Links = { ["Product Sheet"] = FrontFacingUrl } };
        var priced = new PricedQuoteResult
        {
            Success = true,
            Fireplaces = [fourSided, front],
            ResourceLinks = upgrade ? [ffLinks, fsLinks] : [fsLinks, ffLinks]
        };
        var path = Path.Combine(Path.GetTempPath(), $"flare-four-sided-{Guid.NewGuid():N}.pdf");
        try
        {
            await new QuestPdfQuotePdfService().BuildQuotePdfAsync(
                new QuoteRequest { Tag = priced }, path, TestContext.Current.CancellationToken);
            using var pdf = PdfDocument.Open(path);
            Assert.Equal(2, pdf.NumberOfPages);
            var page = pdf.GetPage(1);
            Assert.Empty(page.GetHyperlinks());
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

    [Fact]
    public void MixedEmailIncludesResourcesOnlyForTheOtherStyle()
    {
        var priced = new PricedQuoteResult
        {
            Fireplaces =
            [
                new() { Type = FireplaceType.Indoor, ModelNumber = "FS-70-EH" },
                new() { Type = FireplaceType.Indoor, ModelNumber = "FF-60-H" }
            ]
        };
        var html = new EmailTemplateService().BuildHtml(new(), priced,
            [
                new() { ModelNumber = "FS-70-EH", Links = { ["Product Sheet"] = StaleUrl } },
                new() { ModelNumber = "FF-60-H", Links = { ["Product Sheet"] = FrontFacingUrl } }
            ], new(), string.Empty);
        Assert.DoesNotContain(StaleUrl, html);
        Assert.DoesNotContain("FS-70-EH Spec Files", html);
        Assert.Contains("FF-60-H Spec Files", html);
        Assert.Contains(FrontFacingUrl, html);
    }
}
