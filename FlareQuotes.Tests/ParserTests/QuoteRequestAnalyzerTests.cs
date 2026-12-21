using FlareQuotes.Core.Features;
using FlareQuotes.Core.Media;
using FlareQuotes.Core.Models;
using FlareQuotes.Core.Parsing;
using Xunit;

namespace FlareQuotes.Tests.ParserTests;

public sealed class QuoteRequestAnalyzerTests
{
    private static QuoteRequestAnalysis Analyze(string? text) =>
        QuoteRequestAnalyzer.Analyze(text, new DefaultQuoteRequestParser());

    [Theory]
    [InlineData("No Summit Burner. No Birchwood.")]
    [InlineData("Without passive double glass or Birchwood")]
    [InlineData("Please don't include Summit Burner and Birchwood")]
    [InlineData("Summit Burner: No\nBirchwood: No")]
    [InlineData("Remove SUM70, DG-FS-70-H and PMDBIRCH")]
    public void ExclusionsNeverAddPaidExtras(string options)
    {
        var unit = Assert.Single(Analyze("DVFS70H\n" + options).Units);
        Assert.True(unit.HasExclusions);
        Assert.Empty(unit.Warnings);
        Assert.Empty(new FeatureSelectionService().DetectFromText(unit.RawText, FireplaceType.Indoor, "Four-Sided"));
        Assert.Empty(new MediaSelectionService().DetectFromText(unit.RawText, FireplaceType.Indoor, "Four-Sided"));
    }

    [Theory]
    [InlineData("Sean O’Connor")]
    [InlineData("D’Arcy O’Neill")]
    [InlineData("Sean O'Connor")]
    public void PreservesApostrophesInUnlabeledCustomerNames(string name)
    {
        Assert.Equal(name, Analyze($"{name}\nModel: DVFF60H").Request.ClientName);
    }

    [Theory]
    [InlineData("Model: DVFF60H\nFireplace Style: Front Facing\nWidth: 60\nGlass Height: 24", "Front Facing", "60", "24")]
    [InlineData("Style: Front Facing\nSKU: VFF60H", "Outdoor Vent Free Front Facing", "60", "24")]
    [InlineData("SKU: ST60HOD\nStyle: See Through", "STOD", "60", "24")]
    [InlineData("Style: Left Corner\nModel: LDVLC140H", "Large Left Corner", "140", "24")]
    [InlineData("Style: See Through\nSKU: DVPAST", "STPASS", "30", "60")]
    [InlineData("Model: DVTRA42\nStyle: Traditional Summit", "Traditional", "42", "")]
    public void SkuAndStyleIdentifyOneFireplaceInEitherOrder(string fields, string model, string width, string height)
    {
        var unit = Assert.Single(Analyze(fields).Units);
        Assert.Empty(unit.Warnings);
        Assert.Equal(model, unit.Request.Model);
        Assert.Equal(width, unit.Request.Size);
        Assert.Equal(height, unit.Request.GlassHeight);
    }

    [Theory]
    [InlineData("Model: DVFF60H\nStyle: See Through")]
    [InlineData("Style: Outdoor Vent Free Front Facing\nSKU: DVFF60H")]
    [InlineData("Model: VFF60H\nFireplace Style: Indoor Front Facing")]
    [InlineData("Style: Front Facing\nSKU: DVFF60H\nWidth: 70")]
    public void InconsistentFieldsStillNeedReview(string fields)
    {
        Assert.NotEmpty(Assert.Single(Analyze(fields).Units).Warnings);
    }

    [Fact]
    public void StyleAndSkuPairsStayInTheirOwnRooms()
    {
        var analysis = Analyze("Kitchen: DVFF60H\nStyle: Front Facing\nSummit Burner\nOffice: DVFF60H\nStyle: Front Facing\nBirchwood");
        Assert.Empty(analysis.Warnings);
        Assert.Collection(analysis.Units, first =>
        {
            Assert.Equal("Kitchen", first.Request.FireplaceLocation);
            Assert.DoesNotContain("Birchwood", first.RawText, StringComparison.Ordinal);
        }, second =>
        {
            Assert.Equal("Office", second.Request.FireplaceLocation);
            Assert.DoesNotContain("Summit", second.RawText, StringComparison.Ordinal);
        });
    }

    [Fact]
    public void RemovalAndInclusionCanBeMixedInOneSentence()
    {
        const string text = "DVFF60H with Power Vent, remove Summit Burner and Birchwood but include White Ceramic Pebbles.";
        Assert.Empty(Analyze(text).Warnings);
        Assert.Equal("power_vent", Assert.Single(new FeatureSelectionService().DetectFromText(text, FireplaceType.Indoor)).Key);
        Assert.Equal("cp_white", Assert.Single(new MediaSelectionService().DetectFromText(text, FireplaceType.Indoor)).Key);
    }

    [Theory]
    [InlineData("with/without Summit Burner")]
    [InlineData("with or without Birchwood")]
    [InlineData("Include Summit Burner. Do not add SUM70.")]
    [InlineData("Add Birchwood. Remove PMDBIRCH.")]
    [InlineData("Passive Double Glass. Without DGFS70H.")]
    [InlineData("Features: Passive Double Glass\nNotes: Please remove passive double glass.")]
    public void UncertainOptionsAreFlaggedAndNotSelected(string text)
    {
        var analysis = Analyze($"DVFS70H {text}");
        Assert.NotEmpty(analysis.Warnings);
        var unit = Assert.Single(analysis.Units);
        Assert.Empty(new FeatureSelectionService().DetectFromText(unit.RawText, FireplaceType.Indoor, "Four-Sided"));
        Assert.Empty(new MediaSelectionService().DetectFromText(unit.RawText, FireplaceType.Indoor, "Four-Sided"));
    }

    [Theory]
    [InlineData("DVFF60H", "Glass Height: 30")]
    [InlineData("LC-70-EH", "Width: 50")]
    [InlineData("DVFS60H", "Size: 70")]
    [InlineData("ST60HOD", "Height: R")]
    [InlineData("VFF70", "Glass Height: 24")]
    [InlineData("LDVRC140H", "Width: 120")]
    [InlineData("LDVDC160", "Glass Height: 24")]
    [InlineData("PASS-ST-30-EH", "Glass Height: 30")]
    [InlineData("ST-PASS-OD", "Size: 45")]
    [InlineData("DVPAFF", "Width: 60")]
    [InlineData("DVTRA42", "Size: 46")]
    [InlineData("TRABON46", "Width: 42")]
    [InlineData("Front Facing", "Width: 50\nSize: 60")]
    [InlineData("Flare-RD-70-H", "70 x 16")]
    [InlineData("DVFF60H", "Please include 30\" glass")]
    [InlineData("DVFF60H", "70 inch wide and 24 inches high")]
    public void ContradictoryDimensionsAreHeldForReview(string model, string dimensions)
    {
        var analysis = Analyze($"Model: {model}\n{dimensions}");
        var unit = Assert.Single(analysis.Units);
        Assert.NotEmpty(unit.Warnings);
        Assert.Equal(unit.Warnings, analysis.Warnings);
    }

    [Theory]
    [InlineData("DVFF60H, qty: 2", 2)]
    [InlineData("Quantity: 3\nModel: DVFF60H", 3)]
    [InlineData("2x DVFF60H", 2)]
    [InlineData("DVFF60H x 4", 4)]
    [InlineData("Model: DVFF60H\nquantity 2", 2)]
    [InlineData("Model: DVFF60H\ntwo units", 2)]
    [InlineData("Model: DVFF60H\nThree fireplaces", 3)]
    [InlineData("Model: DVFF60H\nQuantity: four", 4)]
    [InlineData("DVFF60H", null)]
    [InlineData(null, null)]
    public void QuantitiesAreOptionalAndExplicit(string? input, int? expected)
    {
        var unit = Assert.Single(Analyze(input).Units);
        Assert.Empty(unit.Warnings);
        Assert.Equal(expected, unit.Quantity);
    }

    [Theory]
    [InlineData("Qty: 2\nQty: 4")]
    [InlineData("Quantity: 0")]
    [InlineData("Quantity: 101")]
    [InlineData("Qty: -2")]
    [InlineData("Qty:-2")]
    [InlineData("Quantity: 2.5")]
    public void InvalidQuantitiesAreNotSilentlyClamped(string text)
    {
        var unit = Assert.Single(Analyze("DVFF60H\n" + text).Units);
        Assert.NotEmpty(unit.Warnings);
        Assert.Null(unit.Quantity);
    }

    [Theory]
    [InlineData("Living Room: DVFF60H with Summit Burner\nQty: 2\nPatio: VFST70H with safety screen")]
    [InlineData("Living Room: 2x DVFF60H with Summit Burner\nPatio: Outdoor Vent Free See Through 70 x 24 with Safety Screen")]
    [InlineData("Location: Living Room\nModel: DVFF60H\nFeatures: Summit Burner\nQty: 2\nLocation: Patio\nModel: VFST70H\nFeatures: Safety Screen")]
    [InlineData("Model: DVFF60H\nFireplace Location: Living Room\nFeatures: Summit Burner\nQty: 2\nModel: VFST70H\nFireplace Location: Patio\nFeatures: Safety Screen")]
    public void RoomsKeepTheirOwnModelsQuantitiesAndOptions(string text)
    {
        var result = Analyze($"Project: Creek House\nClient: Jane Doe\n{text}");
        Assert.Empty(result.Warnings);
        Assert.Equal("Jane Doe", result.Request.ClientName);
        Assert.Collection(result.Units, first =>
        {
            Assert.Equal("Living Room", first.Request.FireplaceLocation);
            Assert.Equal("Front Facing", first.Request.Model);
            Assert.Equal(2, first.Quantity);
            Assert.DoesNotContain("screen", first.RawText, StringComparison.OrdinalIgnoreCase);
        }, second =>
        {
            Assert.Equal("Patio", second.Request.FireplaceLocation);
            Assert.Equal("Outdoor Vent Free See Through", second.Request.Model);
            Assert.Null(second.Quantity);
            Assert.DoesNotContain("Summit", second.RawText, StringComparison.OrdinalIgnoreCase);
        });
    }

    [Fact]
    public void OptionsAndContactDetailsDoNotCreateExtraUnits()
    {
        var analysis = Analyze("Project: Summer House\nModel: TRABON46\nFeatures: HB-RD-TRA-46\nMedia: TR46-Birch");
        var unit = Assert.Single(analysis.Units);
        Assert.Empty(analysis.Warnings);
        Assert.Equal("Traditional Bonfire", unit.Request.Model);
        Assert.Equal("herringbone_red_brick_traditional", Assert.Single(
            new FeatureSelectionService().DetectFromText(unit.RawText, FireplaceType.Traditional)).Key);
    }

    [Fact]
    public void NotesRetainSelectionsWithoutImportingThePreviousModel()
    {
        var analysis = Analyze("Model: DVFF60H\nNotes: Previous model was DVST70EH. No Summit Burner. Include Birchwood.");
        var unit = Assert.Single(analysis.Units);
        Assert.Empty(analysis.Warnings);
        Assert.Equal("Front Facing", unit.Request.Model);
        Assert.Empty(new FeatureSelectionService().DetectFromText(unit.RawText, FireplaceType.Indoor));
        Assert.Equal("birchwood", Assert.Single(new MediaSelectionService().DetectFromText(unit.RawText, FireplaceType.Indoor)).Key);
    }

    [Theory]
    [InlineData("Front Facing or Left Corner 60 x 24")]
    [InlineData("DVFF60H or Four-Sided")]
    [InlineData("Front Facing ST60H")]
    [InlineData("DVFS70H with Active Heat Flex and Passive Heat Flex")]
    public void AlternativeStylesAndMutuallyExclusiveHeatChoicesRequireReview(string text)
    {
        Assert.NotEmpty(Analyze(text).Warnings);
    }

    [Theory]
    [InlineData("Passive Double Glass")]
    [InlineData("Summit Burner")]
    [InlineData("No Birchwood.")]
    [InlineData("Living Room")]
    public void UnlabeledRoomsAndOptionsDoNotBecomeCustomerNames(string line)
    {
        Assert.Empty(Analyze($"{line}\nModel: DVFF60H").Request.ClientName);
    }

    [Fact]
    public void MultipleUnlabeledModelsStillHaveIndependentOptionText()
    {
        var units = Analyze("DVFF60H with Power Vent and DVST70R with Birchwood").Units;
        Assert.Collection(units,
            first => Assert.DoesNotContain("Birchwood", first.RawText, StringComparison.Ordinal),
            second => Assert.DoesNotContain("Power Vent", second.RawText, StringComparison.Ordinal));
    }
}
