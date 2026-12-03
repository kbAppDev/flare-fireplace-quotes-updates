using FlareQuotes.Core.Models;
using Xunit;

namespace FlareQuotes.Tests.RegressionTests;

public sealed class FireplaceModelClassifierTests
{
    [Theory]
    [InlineData("Indoor Front Facing 70 x 24")]
    [InlineData("Double Corner (DC)")]
    [InlineData("ST-70-H-OD")]
    [InlineData("STPASSIO")]
    [InlineData("DVPAST")]
    [InlineData("VF-LC-60-H")]
    [InlineData("Indoor / Outdoor See Through")]
    [InlineData("Outdoor Vent Free Double Corner")]
    [InlineData("Large Front Facing")]
    [InlineData("LDVRC140H")]
    [InlineData("Flare Traditional Bonfire 46")]
    [InlineData("Flare-TRA-BON-42")]
    public void PreservesSupportedInputsWhenCheckingModelIdentity(string model) =>
        Assert.Empty(FireplaceModelClassifier.PricingIssue(model));

    [Theory]
    [InlineData("FF", "60", FireplaceType.Indoor)]
    [InlineData("See Through", "70", FireplaceType.IndoorSeeThrough)]
    [InlineData("ST-OD", "70", FireplaceType.IndoorOutdoorSeeThrough)]
    [InlineData("VFF60H", "60", FireplaceType.Outdoor)]
    [InlineData("VST60H", "60", FireplaceType.OutdoorSeeThrough)]
    [InlineData("DVTRA42", "42", FireplaceType.Traditional)]
    [InlineData("LDVFF", "120", FireplaceType.Large)]
    [InlineData("LDVST120", "120", FireplaceType.Unknown)]
    [InlineData("FFPASS", "60", FireplaceType.Indoor)]
    [InlineData("STPASS", "60", FireplaceType.IndoorSeeThrough)]
    public void ClassifiesSharedBusinessRules(string model, string size, FireplaceType expected)
    {
        Assert.Equal(expected, FireplaceModelClassifier.DetectType(model, size));
    }
}
