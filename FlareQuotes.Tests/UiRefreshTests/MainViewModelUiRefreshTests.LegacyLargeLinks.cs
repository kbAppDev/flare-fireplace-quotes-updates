using FlareQuotes.App.ViewModels;
using FlareQuotes.Core.Models;
using Xunit;

namespace FlareQuotes.Tests.UiRefreshTests;

public sealed partial class MainViewModelUiRefreshTests
{
    private static SpecLinkDraft SavedLink(string code, string label, string url, string status = "specific") => new()
    {
        FireplaceGroupId = "001:" + code,
        FireplaceCode = code,
        Label = label,
        Url = url,
        Status = status
    };

    private static MainViewModel RecallWithLinks(MainViewModel.UnfinishedQuoteState state)
    {
        var vm = CreateViewModel();
        vm.RecallQuoteCommand.Execute(new MainViewModel.LastQuoteSnapshot { WorkflowState = state });
        return vm;
    }

    [Theory]
    [InlineData("RC120R", "Large Right Corner")]
    [InlineData("RC120", "RC120")]
    [InlineData("FF120R", "LDVRC120")]
    public void RecalledLargeLinksRepairOnlyGeneratedRowsAndPreserveDeletions(string oldCode, string model)
    {
        var legacy = $"https://flarefireplaces.com/wp-content/uploads/Data/{oldCode[..2]}/dimensions-{oldCode}.pdf";
        const string custom = "https://flarefireplaces.com/custom.pdf";
        var state = new MainViewModel.UnfinishedQuoteState
        {
            Model = model,
            Size = "120",
            GlassHeight = "16",
            SpecLinksReviewed = true,
            SpecGroupMetadata = [SavedLink(oldCode, "", "")],
            SpecLinks = [
                SavedLink(oldCode, "Dimensions", legacy),
                SavedLink(oldCode, "Product Sheet", custom),
                SavedLink(oldCode, "Site notes", custom, "manual")
            ]
        };

        var vm = RecallWithLinks(state);

        Assert.True(LargeFireplaceResources.TryResolve("Large Right Corner", "120", "16", out var right));
        Assert.Equal(3, vm.SpecLinks.Count);
        Assert.Equal("RC120R", vm.SpecLinks[0].FireplaceCode);
        Assert.Equal(right.Links["Dimensions"], vm.SpecLinks[0].Url);
        Assert.Equal("https://flarefireplaces.com/wp-content/uploads/Data/RC/dimensions-RC120.pdf", vm.SpecLinks[0].Url);
        Assert.Equal(custom, vm.SpecLinks[1].Url);
        Assert.Equal(custom, vm.SpecLinks[2].Url);
        Assert.Equal("manual", vm.SpecLinks[2].Status);
        Assert.Equal(legacy, state.SpecLinks[0].Url);
        Assert.Equal(oldCode, state.SpecGroupMetadata[0].FireplaceCode);
    }

    [Fact]
    public void RecoveryKeepsManualLinksAndIgnoresAmbiguousModelMatches()
    {
        const string old = "https://flarefireplaces.com/wp-content/uploads/Data/RC/dimensions-RC120R.pdf";
        var vm = RecallWithLinks(new MainViewModel.UnfinishedQuoteState
        {
            Fireplaces = [new FireplaceQuoteDraft { Model = "Large Left Corner", Size = "120", GlassHeight = "16" }],
            SpecLinksReviewed = true,
            SpecGroupMetadata = [SavedLink("RC120R", "", "")],
            SpecLinks = [SavedLink("RC120R", "Dimensions", old)]
        });
        Assert.Equal(old, Assert.Single(vm.SpecLinks).Url);
    }

    [Fact]
    public void RecallRepairsPublishedLinksButHonorsManualOverrides()
    {
        const string old = "https://flarefireplaces.com/wp-content/uploads/Data/Passage/SKP/FLARE-Passage-FF.skp";
        const string center = "https://flarefireplaces.com/contact-flare/architect-design-download/";
        var vm = RecallWithLinks(new MainViewModel.UnfinishedQuoteState
        {
            Model = "FFPASS",
            SpecLinksReviewed = true,
            SpecGroupMetadata = [SavedLink("FFPASS", "", "")],
            SpecLinks = [
                SavedLink("FFPASS", "SketchUp", old),
                SavedLink("FFPASS", "SketchUp", old, "manual"),
                SavedLink("FFPASS", "Product Sheet", center, "fallback"),
                SavedLink("FFPASS", "Revit", center, "fallback")
            ]
        });

        Assert.Equal(3, vm.SpecLinks.Count);
        Assert.EndsWith("/Passage/SKP/Pass-FF.skp", vm.SpecLinks[0].Url);
        Assert.Equal(old, vm.SpecLinks[1].Url);
        Assert.Equal("Download Center", vm.SpecLinks[2].Label);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(2)]
    public void RetiredGuidesDoNotShiftOrDiscardPendingEdits(int editedIndex)
    {
        const string old = "https://flarefireplaces.com/wp-content/uploads/Data/DC/framing-DCH-Large-3-wood.pdf";
        const string custom = "https://flarefireplaces.com/framing-revision.pdf";
        var state = new MainViewModel.UnfinishedQuoteState
        {
            Fireplaces = [new FireplaceQuoteDraft { Model = "Large Double Corner", Size = "180", GlassHeight = "24" }],
            SpecLinksReviewed = true,
            SpecGroupMetadata = [SavedLink("DC180H", "", "")],
            SpecLinks = [
                SavedLink("DC180H", "Wood Framing", old),
                SavedLink("DC180H", "Metal Framing", old.Replace("wood", "metal"), "manual"),
                SavedLink("DC180H", "Dimensions", "https://flarefireplaces.com/wp-content/uploads/Data/DC/dimensions-DC180H.pdf")
            ],
            SelectedSpecGroupId = "001:DC180H",
            PendingSpecEdit = new MainViewModel.PendingSpecLinkEdit { LinkIndex = editedIndex, Label = "Draft", Url = custom }
        };

        var vm = RecallWithLinks(state);

        var editor = Assert.Single(vm.SelectedUrlVerificationRows, row => row.IsEditing);
        Assert.Equal(state.SpecLinks[editedIndex].Label, editor.SourceLink?.Label);
        Assert.Equal(custom, editor.EditingUrl);
        Assert.Equal("Draft", editor.EditingLabel);
        Assert.DoesNotContain(vm.SpecLinks, row => row.Url == old);
        vm.CancelSpecLinkEditCommand.Execute(editor);
        Assert.Equal(2, vm.SpecLinks.Count);
        Assert.Equal("manual", vm.SpecLinks[0].Status);
        Assert.Equal(old.Replace("wood", "metal"), vm.SpecLinks[0].Url);
        Assert.Equal("Dimensions", vm.SpecLinks[1].Label);
    }
}
