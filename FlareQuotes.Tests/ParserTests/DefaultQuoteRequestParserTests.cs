using FlareQuotes.Core.Models;
using FlareQuotes.Core.Parsing;
using Xunit;

namespace FlareQuotes.Tests.ParserTests;

public sealed class DefaultQuoteRequestParserTests
{
    [Theory]
    [InlineData("Address: 70 Four Sided Drive\nContact: FS\nEmail: rep@fs.com\nModel: Front Facing")]
    [InlineData("Please quote DVFF70H.\nFS Construction\n70 Four Sided Drive\nrep@fs.com")]
    public void FourSidedTextInContactDetailsDoesNotChangeTheRequestedModel(string rawRequest)
    {
        var result = new DefaultQuoteRequestParser().Parse(rawRequest);
        Assert.Equal("Front Facing", result.Model);
    }

    [Theory]
    [InlineData("Model: Four-Sided\nSize: 70\nGlass Height: 24", "70", "24")]
    [InlineData("Style: Four Sided (FS)\nSize: 70\nHeight: EH", "70", "30")]
    [InlineData("Model: Indoor Four-Sided 70 x 24", "70", "24")]
    [InlineData("Please quote the DVFS70H.", "70", "24")]
    [InlineData("Please quote: DVFS70H.", "70", "24")]
    [InlineData("FS Construction\n70 Four Sided Drive\nPlease quote DVFS70EH.", "70", "30")]
    [InlineData("Flare-FS-50-R", "50", "16")]
    [InlineData("DV-FS-100-EH", "100", "30")]
    [InlineData("Model: dvfs60e", "60", "30")]
    [InlineData("fs-80-h", "80", "24")]
    [InlineData("4S70H", "70", "24")]
    [InlineData("DV4S70H", "70", "24")]
    [InlineData("Model: FS\nFeatures: DGFS50R, SUM50", "", "")]
    public void DecodesIndoorFourSidedModels(string raw, string width, string height)
    {
        var request = new DefaultQuoteRequestParser().Parse(raw);

        Assert.Equal("Four-Sided", request.Model);
        Assert.Equal(width, request.Size);
        Assert.Equal(height, request.GlassHeight);
        Assert.Empty(FireplaceModelClassifier.PricingIssue(request.Model));
        Assert.Equal(FireplaceType.Indoor, FireplaceModelClassifier.DetectType(request.Model, width));
    }

    [Theory]
    [InlineData("FS Construction\nEmail: client@fs.com")]
    [InlineData("Please quote DG-FS-60-R.")]
    [InlineData("DGFS70H")]
    public void ContactNamesAndUpgradeSkusAloneDoNotRequestAFireplace(string text)
    {
        Assert.Empty(new DefaultQuoteRequestParser().Parse(text).Model);
    }

    [Theory]
    [InlineData("Outdoor Four-Sided")]
    [InlineData("Commercial Four-Sided")]
    [InlineData("DVFS70HC")]
    [InlineData("DVFS70H-OD")]
    [InlineData("VFS70H")]
    [InlineData("LDVFS120H")]
    [InlineData("DVFS45R")]
    [InlineData("Four-Sided 80 x 28")]
    public void PreservesUnsupportedFourSidedModelsForValidation(string input)
    {
        var request = new DefaultQuoteRequestParser().Parse($"Please quote {input}.");

        Assert.Equal(input, request.Model);
        Assert.NotEmpty(FireplaceModelClassifier.PricingIssue(request.Model));
        Assert.Equal(FireplaceType.Unknown, FireplaceModelClassifier.DetectType(request.Model));
    }

    [Fact]
    public void PreservesContradictoryFourSidedDimensionsForValidation()
    {
        var result = new DefaultQuoteRequestParser().Parse("Model: DVFS70H\nSize: 60\nGlass Height: 30");
        Assert.Equal("DVFS70H", result.Model);
        Assert.Equal("60", result.Size);
        Assert.Equal("30", result.GlassHeight);
        Assert.Equal(FireplaceType.Unknown, FireplaceModelClassifier.DetectType(result.Model, result.Size));
    }

    [Theory]
    [InlineData("VFST70H")]
    [InlineData("VST70H")]
    public void VentFreeSeeThroughIsNotFourSided(string model)
    {
        Assert.False(FireplaceModelClassifier.IsFourSided(model));
        Assert.Empty(FireplaceModelClassifier.FindFourSidedModel(model));
        var request = new DefaultQuoteRequestParser().Parse(model);
        Assert.Equal("Outdoor Vent Free See Through", request.Model);
        Assert.Equal(FireplaceType.OutdoorSeeThrough, FireplaceModelClassifier.DetectType(model));
    }

    [Fact]
    public void ParsesBasicStructuredRequest()
    {
        var parser = new DefaultQuoteRequestParser();
        var result = parser.Parse("""
            Project Name: Test Project
            Jane Smith
            jane@example.com
            512-555-1212
            Postal: 75001
            Model: Front Facing
            Size: 80"
            Glass Height: 30"
            Features: Power Vent, Summer Kit, RGB LEDs
            """);

        Assert.Equal("Test Project", result.ProjectName);
        Assert.Equal("jane@example.com", result.Email);
        Assert.Equal("(512) 555-1212", result.Phone);
        Assert.Equal("75001", result.Postal);
        Assert.Equal("Front Facing", result.Model);
        Assert.Equal("80", result.Size);
        Assert.Equal("30", result.GlassHeight);
    }

    [Fact]
    public void NormalizesCopiedEmailCharactersDuringAutoFillParsing()
    {
        var parser = new DefaultQuoteRequestParser();
        var result = parser.Parse("""
            Project Name: Hidden Character Test
            Name: Test Customer
            Email: cus​tomer＠example．com 
            Model: FF
            Size: 60
            Glass Height: 24
            """);

        Assert.Equal("customer@example.com", result.Email);
    }

    [Theory]
    [InlineData("Fireplace Location: Living Room")]
    [InlineData("Location: Living Room")]
    public void ParsesFireplaceLocationLabels(string input)
    {
        var result = new DefaultQuoteRequestParser().Parse(input);

        Assert.Equal("Living Room", result.FireplaceLocation);
    }

    [Theory]
    [InlineData("VFDC50H", "Outdoor Vent Free Double Corner", "50", "24")]
    [InlineData("VFLC100", "Outdoor Vent Free Left Corner", "100", "16")]
    [InlineData("VFFF80H", "Outdoor Vent Free Front Facing", "80", "24")]
    [InlineData("LDVFF140H", "Large Front Facing", "140", "24")]
    [InlineData("Flare-LC-60-H", "Left Corner", "60", "24")]
    [InlineData("FLARE-VLC-60", "Outdoor Vent Free Left Corner", "60", "16")]
    [InlineData("FLARE-FF-140-H", "Large Front Facing", "140", "24")]
    [InlineData("FLARE-TRA-46", "Traditional", "46", "")]
    [InlineData("PASS-ST-30-EH", "STPASS", "30", "60")]
    public void DecodesStandaloneCompleteFireplaceCodes(
        string rawCode,
        string expectedModel,
        string expectedSize,
        string expectedGlassHeight)
    {
        var parser = new DefaultQuoteRequestParser();

        var result = parser.Parse(rawCode);

        Assert.Equal(expectedModel, result.Model);
        Assert.Equal(expectedSize, result.Size);
        Assert.Equal(expectedGlassHeight, result.GlassHeight);
    }

    [Theory]
    [InlineData("DVFF50HC")]
    [InlineData("DVST80EC")]
    public void PreservesDiscontinuedCommercialCodeForValidationWithoutDecodingItAsResidential(string commercialCode)
    {
        var parser = new DefaultQuoteRequestParser();

        var standalone = parser.Parse(commercialCode);
        var labeled = parser.Parse($"Model: {commercialCode}");

        Assert.Equal(commercialCode, standalone.Model);
        Assert.True(string.IsNullOrWhiteSpace(standalone.Size));
        Assert.True(string.IsNullOrWhiteSpace(standalone.GlassHeight));
        Assert.Equal(commercialCode, labeled.Model);
        Assert.True(string.IsNullOrWhiteSpace(labeled.Size));
        Assert.True(string.IsNullOrWhiteSpace(labeled.GlassHeight));
    }

    [Fact]
    public void EmptyProjectNameDoesNotConsumeCustomerNameFromNextLine()
    {
        var parser = new DefaultQuoteRequestParser();

        var result = parser.Parse("""
            Project Name:
            Meg
            meg@example.com
            8186405359
            Postal: 91344
            Estimated Install Date:

            Model: Double Corner (DC)
            Size: Traditional 45
            Glass Height: 16&quot;
            """);

        Assert.Equal(string.Empty, result.ProjectName);
        Assert.Equal("Meg", result.ClientName);
        Assert.Equal("meg@example.com", result.Email);
        Assert.Equal("(818) 640-5359", result.Phone);
        Assert.Equal("91344", result.Postal);
        Assert.Equal(string.Empty, result.InstallDate);
        Assert.Equal("Double Corner (DC)", result.Model);
        Assert.Equal("45", result.Size);
        Assert.Equal("16", result.GlassHeight);
    }

}
