using FlareQuotes.App.ViewModels;
using FlareQuotes.Core.Features;
using FlareQuotes.Core.Media;
using FlareQuotes.Core.Models;
using Xunit;

namespace FlareQuotes.Tests.UiRefreshTests;

public sealed class QuotePickerTests
{
    [Theory]
    [InlineData(FireplaceType.Indoor, "Front Facing")]
    [InlineData(FireplaceType.Indoor, "Four-Sided")]
    [InlineData(FireplaceType.IndoorSeeThrough, "See Through")]
    [InlineData(FireplaceType.IndoorOutdoorSeeThrough, "ST-OD")]
    [InlineData(FireplaceType.Large, "Double Corner")]
    public void LinearMediaOmitsTraditionalSetsFromThePickerAndAutoFill(FireplaceType type, string model)
    {
        var service = new MediaSelectionService();
        var options = service.GetPremiumMedia(type, model);
        Assert.DoesNotContain(options, option => option.CalculationGroup.StartsWith("traditional_", StringComparison.Ordinal));
        Assert.Contains(options, option => option.Key == "birchwood");
        Assert.Contains(options, option => option.Key == "driftwood");
        var detected = service.DetectFromText("TR42BCH LOAK46 PMDFGC", type, model);
        Assert.Equal("chestnut_glass", Assert.Single(detected).Key);
    }

    [Fact]
    public void FeatureGroupsAreSearchableWithoutChangingQuoteDescriptions()
    {
        var option = Assert.Single(FeatureCatalog.All, option => option.Key == "offset_red_brick_traditional");
        var item = new SelectableFeatureOption(option);
        Assert.Equal("Offset brick", item.Category);
        Assert.Equal("Offset Red Brick", item.PickerLabel);
        Assert.Contains(item.Category, item.SearchText, StringComparison.Ordinal);
        Assert.Contains("rdtra", item.SearchText, StringComparison.Ordinal);
        Assert.Equal(option.DisplayName, item.DisplayName);
        Assert.Equal(option.PdfDescription, item.PdfDescription);
    }

    [Fact]
    public void MediaGroupsRetainFullLabelsAndSearchableAliases()
    {
        var item = new SelectableMediaOption(Assert.Single(MediaCatalog.Premium, option => option.Key == "grey_balls_mixed"));
        Assert.Equal("Stone balls", item.Category);
        Assert.Equal("Cape Grey Mixed Stone Balls", item.PickerLabel);
        Assert.Contains("psb-grey-m", item.SearchText, StringComparison.Ordinal);
        Assert.Equal("Grey Mixed Balls", item.DisplayName);
    }
}
