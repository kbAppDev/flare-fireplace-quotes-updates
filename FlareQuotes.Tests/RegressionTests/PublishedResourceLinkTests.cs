using FlareQuotes.Core.Models;
using FlareQuotes.Infrastructure.Excel;
using Xunit;

namespace FlareQuotes.Tests.RegressionTests;

public sealed class PublishedResourceLinkTests
{
    private const string Root = "https://flarefireplaces.com/wp-content/uploads/Data/";

    [Theory]
    [InlineData("pricing-2027.xlsx")]
    [InlineData("pricing.xlsx")]
    public async Task CatalogUsesDirectFileForModelAndHeightAndDoesNotMislabelTheDownloadCenter(string catalog)
    {
        var request = new QuoteRequest
        {
            Fireplaces =
            [
                new() { Model = "Right Corner", Size = "70", GlassHeight = "24" },
                new() { Model = "Left Corner", Size = "70", GlassHeight = "24" },
                new() { Model = "Double Corner", Size = "30", GlassHeight = "24" },
                new() { Model = "FFPASS", Size = "30", GlassHeight = "60" },
                new() { Model = "Front Facing", Size = "25", GlassHeight = "30" },
                new() { Model = "STOD", Type = FireplaceType.IndoorOutdoorSeeThrough, Size = "30", GlassHeight = "16" }
            ]
        };
        var path = Path.Join(AppContext.BaseDirectory, "LocalData", catalog);
        var sets = (await new ClosedXmlPriceBookService().ResolveResourceLinksAsync(
            request, path, TestContext.Current.CancellationToken)).ToArray();
        Assert.Equal(6, sets.Length);
        Assert.Equal(Root + "RC/CAD-RC70H.DWG", sets[0].Links["CAD"]);
        Assert.Equal(Root + "LC/CAD-LC70H.DWG", sets[1].Links["CAD"]);
        Assert.Equal(Root + "DC/RVT/FLARE-DC-30H.rfa", sets[2].Links["Revit"]);
        Assert.Equal(Root + "Passage/SKP/Pass-FF.skp", sets[3].Links["SketchUp"]);
        Assert.Equal(Root + "FF/ThreePartSpecFF25EH.docx", sets[4].Links["3-Part Spec"]);
        Assert.Equal("specific", sets[4].Sources["3-Part Spec"]);
        Assert.Equal(Root + "OD/dimensions-ST30ROD.PDF", sets[5].Links["Dimension File"]);
        Assert.Equal("fallback", sets[5].Sources["Download Center"]);
        Assert.DoesNotContain("Product Sheet", sets[5].Links.Keys);
        Assert.DoesNotContain("Revit", sets[5].Links.Keys);
        Assert.DoesNotContain("SketchUp", sets[5].Links.Keys);
    }

    [Fact]
    public void PreservesEditedTargetsAndOtherModels()
    {
        const string custom = "https://flarefireplaces.com/user-drawing.dwg";
        const string left = Root + "LC/CAD-LC70H.DWG";
        Assert.Equal(custom, PublishedResourceLinks.Correct("RC-70-H", "CAD", custom));
        Assert.Equal(left, PublishedResourceLinks.Correct("LC-70-H", "CAD", left));
    }
}
