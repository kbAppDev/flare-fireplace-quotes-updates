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
