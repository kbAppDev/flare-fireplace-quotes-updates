using FlareQuotes.Core.Features;
using FlareQuotes.Core.Media;
using FlareQuotes.Core.Parsing;
using Xunit;

namespace FlareQuotes.Tests.UiRefreshTests;

public sealed partial class MainViewModelUiRefreshTests
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ImportSeparatesNamedRoomsAndKeepsEachRoomsOwnOptions(bool automatic)
    {
        var vm = CreateViewModel(new DefaultQuoteRequestParser(), new FeatureSelectionService(),
            mediaService: new MediaSelectionService());
        vm.RawRequest = """
            Project: Lake House
            Client: Morgan Lee
            Email: morgan@example.com
            Great Room: DVFS70EH
            Qty: 2
            Features: Summit Burner
            Premium Media: Birchwood
            Patio: VFRC50H
            Features: Safety Screen
            """;

        if (automatic)
            await vm.AutoFillNewPasteAsync();
        else
            await vm.AutoFillCommand.ExecuteAsync(null);

        Assert.Equal(2, vm.Fireplaces.Count);
        var indoor = vm.Fireplaces[0];
        Assert.Equal("Great Room", indoor.Location);
        Assert.Equal(2, indoor.Quantity);
        Assert.Equal("70", indoor.Size);
        Assert.Equal("30", indoor.GlassHeight);
        Assert.Equal("summit_burner", Assert.Single(indoor.Features).Key);
        Assert.Equal("birchwood", Assert.Single(indoor.PremiumMedia).Key);
        var outdoor = vm.Fireplaces[1];
        Assert.Equal("Patio", outdoor.Location);
        Assert.Equal(1, outdoor.Quantity);
        Assert.Equal("VRC50H", outdoor.Model);
        Assert.Equal("safety_screen", Assert.Single(outdoor.Features).Key);
        Assert.Empty(outdoor.PremiumMedia);
        Assert.Empty(vm.Model);
        Assert.Equal("Lake House", vm.ProjectName);
        Assert.True(vm.CanGeneratePreview);
        Assert.Contains(nameof(vm.Fireplaces), vm.ImportedFields);

        vm.UndoQuoteCommand.Execute(null);
        Assert.Empty(vm.Fireplaces);
        Assert.Empty(vm.ImportedFields);
        Assert.Contains("DVFS70EH", vm.RawRequest);
    }

    [Theory]
    [InlineData("Living Room: DVFF60H\nPatio: VFRC45H")]
    [InlineData("Living Room: DVFF60H\nBedroom: Front Facing\nWidth: 70")]
    [InlineData("Living Room: DVFF60H\nPatio: VFRC50H\nQuantity: 0")]
    [InlineData("Model: DVFF60H\nModel: DVFS70EH")]
    [InlineData("Bedroom: DVFF60H\nBedroom: DVFS70EH")]
    [InlineData("Model: DVFF60H\nWidth: 70")]
    [InlineData("Model: DVFF60H\nGlass Height: 30")]
    public async Task AmbiguousImportsNeverCommitPartialUnitsEvenWithDeliberateAutoFill(string text)
    {
        var vm = CreateViewModel(new DefaultQuoteRequestParser());
        vm.RawRequest = text;
        await vm.AutoFillNewPasteAsync();
        Assert.False(vm.CanGeneratePreview);
        Assert.Empty(vm.Fireplaces);

        await vm.AutoFillCommand.ExecuteAsync(null);
        Assert.False(vm.IsRequestCollapsed);
        Assert.False(vm.CanGeneratePreview);
        Assert.Empty(vm.Fireplaces);
        Assert.NotEmpty(vm.RequestHint + vm.ImportNotice);
        Assert.Equal(text, vm.RawRequest);
    }

    [Fact]
    public async Task ReapplyingABatchCannotReplaceOrDuplicateExistingWork()
    {
        var vm = CreateViewModel(new DefaultQuoteRequestParser());
        vm.RawRequest = "Living Room: DVFF60H\nPatio: VFRC50H";
        await vm.AutoFillNewPasteAsync();
        Assert.Equal(2, vm.Fireplaces.Count);

        vm.ProjectName = "Revised name";
        await vm.AutoFillCommand.ExecuteAsync(null);
        Assert.Equal(2, vm.Fireplaces.Count);
        Assert.Equal("Revised name", vm.ProjectName);
        Assert.Contains("unchanged", vm.RequestHint);
    }

    [Fact]
    public async Task ExplicitAutoFillMergesOnlySuppliedFieldsAndUndoRestoresPriorDetails()
    {
        var vm = CreateViewModel(new DefaultQuoteRequestParser(), new FeatureSelectionService(),
            mediaService: new MediaSelectionService());
        vm.RawRequest = """
            Project: Lake House
            Client: Morgan Lee
            Email: morgan@example.com
            Location: Great Room
            Model: DVFS70EH
            Features: Summit Burner
            Premium Media: Birchwood
            """;
        await vm.AutoFillNewPasteAsync();
        Assert.Contains(nameof(vm.ProjectName), vm.ImportedFields);
        vm.ProjectName = "Lake House East";
        Assert.DoesNotContain(nameof(vm.ProjectName), vm.ImportedFields);
        Assert.Contains(nameof(vm.Model), vm.ImportedFields);
        vm.FireplaceQuantity = 4;
        vm.DiscountPercentText = "7.5";
        vm.LeadTime = "45-60 Business Days";
        vm.RawRequest = "Location: Den\nFeatures: Passive Double Glass";
        await vm.AutoFillCommand.ExecuteAsync(null);

        Assert.Equal("Lake House East", vm.ProjectName);
        Assert.Equal("Morgan Lee", vm.ClientName);
        Assert.Equal("morgan@example.com", vm.Email);
        Assert.Equal("Four-Sided", vm.Model);
        Assert.Equal("70", vm.Size);
        Assert.Equal("30", vm.GlassHeight);
        Assert.Equal("Den", vm.FireplaceLocation);
        Assert.Equal(4, vm.FireplaceQuantity);
        Assert.Equal("7.5", vm.DiscountPercentText);
        Assert.Equal("45-60 Business Days", vm.LeadTime);
        Assert.Equal("birchwood", Assert.Single(vm.SelectedPremiumMedia).Key);
        Assert.Equal(new[] { "double_glass", "summit_burner" }, vm.SelectedFeatures.Select(feature => feature.Key).Order());
        Assert.DoesNotContain(nameof(vm.FireplaceQuantity), vm.ImportedFields);
        Assert.Contains(nameof(vm.FireplaceLocation), vm.ImportedFields);

        vm.UndoQuoteCommand.Execute(null);
        Assert.Equal("Great Room", vm.FireplaceLocation);
        Assert.Equal("summit_burner", Assert.Single(vm.SelectedFeatures).Key);
        Assert.Empty(vm.ImportedFields);
    }

    [Fact]
    public async Task ImportConflictNoticeSurvivesContactEditsUntilTheRequestIsCorrected()
    {
        var vm = CreateViewModel(new DefaultQuoteRequestParser());
        vm.RawRequest = "Model: DVFF60H\nWidth: 70";
        await vm.AutoFillNewPasteAsync();
        var warning = vm.ImportNotice;
        Assert.NotEmpty(warning);
        Assert.Empty(vm.RequestHint);
        vm.Phone = "555-555-0100";
        vm.Email = "review@example.com";
        Assert.Equal(warning, vm.ImportNotice);
        await vm.AutoFillCommand.ExecuteAsync(null);
        Assert.Equal(warning, vm.ImportNotice);
        Assert.Empty(vm.Model);
        vm.RawRequest = "Model: DVFF60H\nWidth: 60";
        Assert.Empty(vm.ImportNotice);
        await vm.AutoFillCommand.ExecuteAsync(null);
        Assert.True(vm.CanGeneratePreview);
        Assert.Equal("60", vm.Size);
        Assert.Equal("review@example.com", vm.Email);
    }

    [Fact]
    public async Task SecondRoomWithTheSameStyleCannotInheritFirstRoomExtrasOrQuantity()
    {
        var vm = CreateViewModel(new DefaultQuoteRequestParser(), new FeatureSelectionService(),
            mediaService: new MediaSelectionService());
        vm.RawRequest = """
            Living Room: DVFS70EH
            Qty: 3
            Features: Summit Burner
            Included Media: White Ceramic Pebbles
            Premium Media: Birchwood
            Office: DVFS80H
            """;
        await vm.AutoFillNewPasteAsync();

        Assert.Equal(2, vm.Fireplaces.Count);
        Assert.Equal(3, vm.Fireplaces[0].Quantity);
        Assert.NotEmpty(vm.Fireplaces[0].Features);
        Assert.NotEmpty(vm.Fireplaces[0].PremiumMedia);
        Assert.NotEmpty(vm.Fireplaces[0].ClassicMediaKey);
        Assert.Equal(1, vm.Fireplaces[1].Quantity);
        Assert.Empty(vm.Fireplaces[1].Features);
        Assert.Empty(vm.Fireplaces[1].PremiumMedia);
        Assert.Empty(vm.Fireplaces[1].ClassicMediaKey);
    }
}
