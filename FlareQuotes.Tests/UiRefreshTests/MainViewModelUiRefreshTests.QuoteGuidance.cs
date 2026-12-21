using FlareQuotes.App.ViewModels;
using FlareQuotes.Core.Features;
using FlareQuotes.Core.Models;
using FlareQuotes.Core.Parsing;
using Xunit;

namespace FlareQuotes.Tests.UiRefreshTests;

public sealed partial class MainViewModelUiRefreshTests
{
    [Fact]
    public void GuidanceFollowsPickerAndDiscountWithoutBlockingAnOptionalCustomerField()
    {
        var vm = CreateViewModel();
        Assert.Equal(nameof(vm.Model), vm.NextQuoteField);
        vm.ChooseIndoorStyleCommand.Execute(vm.IndoorStyles.Single(choice => choice.Key == "FS"));
        Assert.Equal(nameof(vm.Size), vm.NextQuoteField);
        vm.ChooseWidthCommand.Execute("70");
        Assert.Equal(nameof(vm.GlassHeight), vm.NextQuoteField);
        vm.ChooseGlassCommand.Execute("24");
        Assert.Empty(vm.NextQuoteField);
        vm.DiscountPercentText = "120";
        Assert.Equal(nameof(vm.DiscountPercentText), vm.NextQuoteField);
        vm.DiscountPercentText = "";
        Assert.True(vm.CanGeneratePreview);

        vm.WorkflowStage = QuoteWorkflowStage.PdfPreview;
        Assert.Contains(vm.QuoteChecks, item => item.Field == nameof(vm.Email));
        Assert.Contains(vm.QuoteChecks, item => item.Field == nameof(vm.ProjectName));
        vm.WorkflowStage = QuoteWorkflowStage.Review;
        vm.Email = "sam@example.com";
        vm.ClientName = "Sam";
        vm.WorkflowStage = QuoteWorkflowStage.PdfPreview;
        Assert.Empty(vm.QuoteChecks);
        Assert.Empty(vm.QuoteCheckSummary);
    }

    [Fact]
    public void FinalChecksPointToTheCorrectSavedUnitAndDoNotChangeItsSelections()
    {
        var vm = CreateViewModel();
        vm.Fireplaces.Add(new FireplaceQuoteDraft { Model = "FF60H", Location = "Great Room" });
        var unit = new FireplaceQuoteDraft
        {
            Model = "ST70H",
            Location = "great room",
            Quantity = 3,
            DiscountPercent = 85,
            Features = [new FeatureSelection { Key = "active_heat_flex" }, new FeatureSelection { Key = "passive_heat_flex" }]
        };
        vm.Fireplaces.Add(unit);
        vm.WorkflowStage = QuoteWorkflowStage.PdfPreview;
        foreach (var field in new[] { nameof(vm.FireplaceLocation), nameof(vm.FireplaceQuantity),
                                     nameof(vm.DiscountPercentText), nameof(vm.SelectedFeatures) })
            Assert.Same(unit, Assert.Single(vm.QuoteChecks, item => item.Field == field).SavedUnit);
        Assert.Equal(2, unit.Features.Count);
        Assert.Equal(3, unit.Quantity);
        Assert.Equal(85m, unit.DiscountPercent);
    }

    [Fact]
    public async Task QuoteCheckOnlyFlagsAnUnreviewedRequestWhileChangesArePending()
    {
        var vm = CreateViewModel(new DefaultQuoteRequestParser(), new FeatureSelectionService());
        vm.RawRequest = "Model: DVFF60H\nNo Summit Burner. No Birchwood.";
        await vm.AutoFillNewPasteAsync();
        Assert.Empty(vm.SelectedFeatures);
        vm.RawRequest = "Model: DVFF60H\nSize: 70";
        await vm.AutoFillCommand.ExecuteAsync(null);
        Assert.NotEmpty(vm.ImportNotice);
        vm.WorkflowStage = QuoteWorkflowStage.PdfPreview;
        Assert.Contains(vm.QuoteChecks, check => check.Field == nameof(vm.RawRequest));
        vm.WorkflowStage = QuoteWorkflowStage.Review;
        vm.RawRequest = "Model: DVFF60H\nInclude Summit Burner.";
        await vm.AutoFillCommand.ExecuteAsync(null);
        vm.WorkflowStage = QuoteWorkflowStage.PdfPreview;
        Assert.DoesNotContain(vm.QuoteChecks, check => check.Field == nameof(vm.RawRequest));
        Assert.Equal("summit_burner", Assert.Single(vm.SelectedFeatures).Key);
    }
}
