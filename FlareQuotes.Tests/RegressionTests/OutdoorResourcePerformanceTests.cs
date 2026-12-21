using FlareQuotes.Core.Models;
using FlareQuotes.Infrastructure.Excel;
using Xunit;

namespace FlareQuotes.Tests.RegressionTests;

public sealed class OutdoorResourcePerformanceTests
{
    private static readonly string PricingPath = Path.Combine(AppContext.BaseDirectory, "LocalData", "pricing.xlsx");

    [Fact]
    public async Task VentFreeUnitsShareOneValidatedWorkbookWithinEachQuote()
    {
        var snapshots = 0;
        var service = new ClosedXmlPriceBookService(() => Interlocked.Increment(ref snapshots));
        var request = new QuoteRequest
        {
            Fireplaces =
            [
                new() { Type = FireplaceType.OutdoorSeeThrough, Model = "VST70", Size = "70", GlassHeight = "16" },
                new() { Type = FireplaceType.Outdoor, Model = "VFF50H", Size = "50", GlassHeight = "24" },
                new() { Type = FireplaceType.OutdoorSeeThrough, Model = "VFST70H", Size = "70", GlassHeight = "24" },
                new() { Type = FireplaceType.OutdoorSeeThrough, Model = "VFST70", Size = "70", GlassHeight = "16" }
            ]
        };

        var links = await service.ResolveResourceLinksAsync(request, PricingPath);

        Assert.Equal(1, snapshots);
        Assert.Equal(["VST-70", "VFF-50-H", "VST-70-H", "VST-70"], links.Select(link => link.ModelNumber));
        Assert.All(links, link => Assert.Contains("/Data/Ventless/", link.Links["Product Sheet"]));
        Assert.Equal(links[0].Links["Product Sheet"], links[3].Links["Product Sheet"]);
        Assert.NotEqual(links[0].Links["Product Sheet"], links[2].Links["Product Sheet"]);

        await service.ResolveResourceLinksAsync(request, PricingPath);
        Assert.Equal(2, snapshots);
    }

    [Fact]
    public async Task CancellationAfterOutdoorValidationDoesNotFallThroughToOtherWorkbooks()
    {
        using var cancellation = new CancellationTokenSource();
        var service = new ClosedXmlPriceBookService(() => cancellation.Cancel());
        var request = new QuoteRequest
        {
            Fireplaces = [new() { Type = FireplaceType.Outdoor, Model = "VFF50", Size = "50", GlassHeight = "16" }]
        };

        await Assert.ThrowsAnyAsync<OperationCanceledException>(
            () => service.ResolveResourceLinksAsync(request, PricingPath, cancellation.Token));
    }
}
