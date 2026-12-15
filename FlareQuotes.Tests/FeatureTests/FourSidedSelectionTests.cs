using FlareQuotes.Core.Features;
using FlareQuotes.Core.Media;
using FlareQuotes.Core.Models;
using FlareQuotes.Core.Services;
using Xunit;

namespace FlareQuotes.Tests.FeatureTests;

public sealed class FourSidedSelectionTests
{
    private readonly IFeatureSelectionService _features = new FeatureSelectionService();
    private readonly IMediaSelectionService _media = new MediaSelectionService();

    [Theory]
    [InlineData("Four-Sided")]
    [InlineData("FS")]
    [InlineData("DVFS70E")]
    [InlineData("Flare-FS-100-EH")]
    public void OffersOnlySupportedUpgradesWithoutChangingOtherIndoorModels(string model)
    {
        var options = _features.GetAvailableOptions(FireplaceType.Indoor, model);
        Assert.Equal(new[]
        {
            "summit_burner", "double_glass", "summer_kit", "active_heat_flex", "passive_heat_flex",
            "heat_release_louver", "power_vent"
        }, options.Select(option => option.Key));
        Assert.Equal("Passive Double Glass", Assert.Single(options, option => option.Key == "double_glass").DisplayName);
        Assert.Equal(_features.GetAvailableOptions(FireplaceType.Indoor),
            _features.GetAvailableOptions(FireplaceType.Indoor, "Front Facing"));
    }

    [Theory]
    [InlineData("Safety Barrier: Invisible Mesh Screen. RGB LEDs. Free Flow Heat Release.")]
    [InlineData("Active Double Glass, Reflective Sides, Reflective Back, Free Flow Air Intake Louver")]
    [InlineData("DVFS70EH + DGFS70H + SUM80")]
    public void DoesNotChargeForInclusionsOrSubstituteUnsupportedUpgrades(string text)
    {
        Assert.Empty(_features.DetectFromText(text, FireplaceType.Indoor, "Four-Sided"));
    }

    [Theory]
    [InlineData("DVFS70EH + DGFS70E + SUM70")]
    [InlineData("FS-60-R, DG-FS-60-R, SUM-60")]
    [InlineData("Summit Burner + Passive Double Glass")]
    public void PastedUpgradesUseTheSameOptionsAsThePicker(string text)
    {
        var features = _features.DetectFromText(text, FireplaceType.Indoor, "Four-Sided");
        Assert.Equal(new[] { "summit_burner", "double_glass" }, features.Select(option => option.Key));
    }

    [Fact]
    public void ExplicitLouverIsOptionalAndActiveHeatFlexIsDistinctFromActiveGlass()
    {
        var louver = _features.DetectFromText("Free Flow Heat Release Louver", FireplaceType.Indoor, "FS");
        Assert.Equal("heat_release_louver", Assert.Single(louver).Key);
        var features = _features.DetectFromText("Double Glass, Active Heat Flex", FireplaceType.Indoor, "FS");
        Assert.Equal(new[] { "double_glass", "active_heat_flex" }, features.Select(option => option.Key));
    }

    [Fact]
    public void IndoorMediaExcludesTraditionalSetsAndSummitLogsAreNotChargedTwice()
    {
        var media = _media.GetPremiumMedia(FireplaceType.Indoor, "FS");
        Assert.Contains(media, option => option.Key == "gold_glass");
        Assert.DoesNotContain(media, option => option.CalculationGroup.StartsWith("traditional_", StringComparison.Ordinal));
        var selections = _media.DetectFromText("Summit Burner with elevated Driftwood in-log burners, White Ceramic Pebbles",
            FireplaceType.Indoor, "DVFS70H");
        Assert.Equal("cp_white", Assert.Single(selections).Key);
        var extra = _media.DetectFromText("Summit Burner + extra premium Driftwood", FireplaceType.Indoor, "DVFS70H");
        Assert.Equal("driftwood", Assert.Single(extra).Key);
    }
}
