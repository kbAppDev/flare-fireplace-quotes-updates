using System.Reflection;
using FlareQuotes.App.ViewModels;
using FlareQuotes.Core.Features;
using FlareQuotes.Core.Media;
using FlareQuotes.Core.Parsing;
using Xunit;

namespace FlareQuotes.Tests.UiRefreshTests;

public sealed partial class MainViewModelUiRefreshTests
{
    [Fact]
    public void UndoClearRestoresQuoteAndPendingLinkEditWithoutReusingTheOldPreview()
    {
        var vm = CreateViewModel(new DefaultQuoteRequestParser(), new FeatureSelectionService(),
            mediaService: new MediaSelectionService());
        var photo = Path.GetTempFileName();
        try
        {
            vm.RawRequest = "Model: DVFF60H";
            vm.ProjectName = "North House";
            vm.Email = "north@example.com";
            vm.Model = "Front Facing";
            vm.Size = "60";
            vm.GlassHeight = "24";
            vm.FireplaceQuantity = 2;
            vm.DiscountPercentText = "10";
            vm.AllFeatureOptions.Single(option => option.Key == "power_vent").IsSelected = true;
            vm.AllPremiumMediaOptions.Single(option => option.Key == "birchwood").IsSelected = true;
            vm.IsRequestSideBySide = true;
            vm.SpecLinks.Add(new SpecLinkDraft
            {
                FireplaceGroupId = "one",
                FireplaceCode = "FF60H",
                Label = "Guide",
                Url = "https://flarefireplaces.com/guide.pdf"
            });
            var row = Assert.Single(vm.SelectedUrlVerificationRows);
            vm.EditSpecLinkCommand.Execute(row);
            row.EditingLabel = "New guide";
            row.EditingUrl = "https://flarefireplaces.com/new.pdf";
            vm.FireplacePhotoPaths.Add(photo);

            vm.ClearCommand.Execute(null);
            Assert.Empty(vm.FireplacePhotoPaths);
            Assert.Empty(vm.SpecLinks);
            Assert.Empty(vm.Email);
            Assert.Equal("Undo clear", vm.UndoQuoteLabel);
            Assert.True(vm.UndoQuoteCommand.CanExecute(null));
            vm.UndoQuoteCommand.Execute(null);

            Assert.False(vm.CanUndoQuote);
            Assert.Empty(vm.UndoQuoteLabel);
            Assert.Empty(vm.GeneratedPdfPath);
            Assert.Equal("North House", vm.ProjectName);
            Assert.Equal("north@example.com", vm.Email);
            Assert.Equal("Model: DVFF60H", vm.RawRequest);
            Assert.True(vm.IsRequestSideBySide);
            Assert.Equal(2, vm.FireplaceQuantity);
            Assert.Equal("10", vm.DiscountPercentText);
            Assert.Contains(vm.SelectedFeatures, feature => feature.Key == "power_vent");
            Assert.Contains(vm.SelectedPremiumMedia, media => media.Key == "birchwood");
            Assert.Equal(photo, Assert.Single(vm.FireplacePhotoPaths));
            var restored = Assert.Single(vm.SelectedUrlVerificationRows);
            Assert.True(restored.IsEditing);
            Assert.Equal("Guide", restored.SourceLink?.Label);
            Assert.Equal("New guide", restored.EditingLabel);
            Assert.Equal("https://flarefireplaces.com/new.pdf", restored.EditingUrl);
        }
        finally
        {
            File.Delete(photo);
        }
    }

    [Fact]
    public void UndoRemoveRestoresSavedUnitAndActiveUnsavedEdit()
    {
        var vm = CreateViewModel();
        vm.Model = "Front Facing";
        vm.Size = "60";
        vm.GlassHeight = "16";
        vm.FireplaceLocation = "Kitchen";
        vm.AddFireplaceCommand.Execute(null);
        var saved = Assert.Single(vm.Fireplaces);
        vm.EditFireplaceCommand.Execute(saved);
        vm.FireplaceLocation = "Dining room";
        vm.RemoveFireplaceCommand.Execute(saved);

        Assert.Empty(vm.Fireplaces);
        Assert.Equal("Undo remove", vm.UndoQuoteLabel);
        vm.UndoQuoteCommand.Execute(null);
        Assert.Equal("Kitchen", Assert.Single(vm.Fireplaces).Location);
        Assert.Equal("Dining room", vm.FireplaceLocation);
        Assert.True(vm.IsEditingFireplace);
        vm.AddFireplaceCommand.Execute(null);
        Assert.Equal("Dining room", Assert.Single(vm.Fireplaces).Location);
        Assert.False(vm.CanUndoQuote);
    }

    [Fact]
    public void RecallDoesNotCarryCustomerAttachmentsIntoAnOlderQuoteAndCanBeUndone()
    {
        var vm = CreateViewModel();
        var photo = Path.GetTempFileName();
        try
        {
            vm.BuilderView = QuoteBuilderView.Request;
            vm.Email = "before@example.com";
            vm.ManualUrlValue = "https://flarefireplaces.com/guide.pdf";
            vm.FireplacePhotoPaths.Add(photo);
            vm.RecallQuoteCommand.Execute(new MainViewModel.LastQuoteSnapshot { Email = "other@example.com" });

            Assert.Equal(QuoteBuilderView.Selector, vm.BuilderView);
            Assert.Equal("other@example.com", vm.Email);
            Assert.Empty(vm.FireplacePhotoPaths);
            Assert.Empty(vm.ManualUrlValue);
            Assert.Equal("Undo recall", vm.UndoQuoteLabel);
            vm.WorkflowStage = QuoteWorkflowStage.PdfPreview;
            Assert.False(vm.CanUndoQuote);
            vm.WorkflowStage = QuoteWorkflowStage.Review;
            Assert.True(vm.CanUndoQuote);
            vm.UndoQuoteCommand.Execute(null);
            Assert.Equal(QuoteBuilderView.Request, vm.BuilderView);
            Assert.Equal("before@example.com", vm.Email);
            Assert.Equal("https://flarefireplaces.com/guide.pdf", vm.ManualUrlValue);
            Assert.Equal(photo, Assert.Single(vm.FireplacePhotoPaths));
        }
        finally
        {
            File.Delete(photo);
        }
    }

    [Fact]
    public async Task UndoAutoFillRestoresHandEnteredDetailsAndOriginalRequest()
    {
        var vm = CreateViewModel(new DefaultQuoteRequestParser());
        vm.BuilderView = QuoteBuilderView.Request;
        vm.ProjectName = "Original";
        vm.Model = "Front Facing";
        vm.Size = "60";
        vm.GlassHeight = "16";
        vm.RawRequest = "Model: DVFS70EH\nLocation: Great Room";

        await vm.AutoFillCommand.ExecuteAsync(null);
        Assert.True(vm.IsFourSided);
        Assert.Equal("Undo auto-fill", vm.UndoQuoteLabel);
        vm.UndoQuoteCommand.Execute(null);

        Assert.Equal("Original", vm.ProjectName);
        Assert.Equal("Front Facing", vm.Model);
        Assert.Equal("60", vm.Size);
        Assert.Equal("16", vm.GlassHeight);
        Assert.Equal("Model: DVFS70EH\nLocation: Great Room", vm.RawRequest);
        Assert.False(vm.IsRequestCollapsed);
        Assert.Empty(vm.ImportedFields);
        Assert.False(vm.CanUndoQuote);
    }

    [Fact]
    public void NewEditsOrSuccessfulDraftPreventUndoFromReplacingAnotherCustomersWork()
    {
        var vm = CreateViewModel();
        vm.Email = "old@example.com";
        vm.ClearCommand.Execute(null);
        vm.ProjectName = "Second project";
        Assert.False(vm.CanUndoQuote);
        vm.UndoQuoteCommand.Execute(null);
        Assert.Empty(vm.Email);
        Assert.Equal("Second project", vm.ProjectName);

        vm.RecallQuoteCommand.Execute(new MainViewModel.LastQuoteSnapshot { Email = "other@example.com" });
        Assert.True(vm.CanUndoQuote);
        vm.BuilderView = QuoteBuilderView.Compact;
        typeof(MainViewModel).GetMethod("ClearQuoteAfterSuccessfulEmail", BindingFlags.Instance | BindingFlags.NonPublic)!
            .Invoke(vm, null);
        Assert.Equal(QuoteBuilderView.Selector, vm.BuilderView);
        Assert.False(vm.UndoQuoteCommand.CanExecute(null));
        vm.UndoQuoteCommand.Execute(null);
        Assert.Empty(vm.ProjectName);
        Assert.Empty(vm.Email);
        Assert.Empty(vm.GetTextMessageContext().ClientName);
    }

    [Fact]
    public async Task RecoveryOfUnappliedRequestOpensAutoWithoutApplyingIt()
    {
        var folder = Directory.CreateTempSubdirectory("quote-pending-");
        var path = Path.Join(folder.FullName, "unfinished.json.dpapi");
        var initialize = typeof(MainViewModel).GetMethod("InitializeAutosaveForTesting",
            BindingFlags.Instance | BindingFlags.NonPublic)!;
        var original = CreateViewModel();
        var restored = CreateViewModel();
        try
        {
            initialize.Invoke(original, [path]);
            original.BuilderView = QuoteBuilderView.Request;
            original.ClientName = "Casey Smith";
            original.RawRequest = "Model: DVFF60H";
            await original.FlushAutosaveAsync();
            initialize.Invoke(restored, [path]);
            Assert.Equal(QuoteBuilderView.Request, restored.BuilderView);
            Assert.Equal(original.ClientName, restored.ClientName);
            Assert.Equal(original.RawRequest, restored.RawRequest);
            Assert.Empty(restored.Model);
            Assert.False(restored.CanGeneratePreview);
        }
        finally
        {
            original.ClearUnfinishedQuote();
            restored.ClearUnfinishedQuote();
            folder.Delete(recursive: true);
        }
    }

    [Fact]
    public async Task AutosaveShowsFailedWritesRecoversAndKeepsUndoOutOfTheRecoveryFile()
    {
        var folder = Directory.CreateTempSubdirectory("quote-undo-");
        var blocked = Path.Join(folder.FullName, "blocked");
        var path = Path.Join(blocked, "unfinished.json.dpapi");
        var vm = CreateViewModel();
        try
        {
            File.WriteAllText(blocked, "file blocks the autosave directory");
            typeof(MainViewModel).GetMethod("InitializeAutosaveForTesting", BindingFlags.Instance | BindingFlags.NonPublic)!
                .Invoke(vm, [path]);
            vm.Email = "local@example.com";
            await vm.FlushAutosaveAsync();
            Assert.True(vm.AutosaveFailed);
            Assert.Equal("Autosave failed", vm.AutosaveStatus);

            File.Delete(blocked);
            Directory.CreateDirectory(blocked);
            await vm.FlushAutosaveAsync();
            Assert.False(vm.AutosaveFailed);
            Assert.Equal("Saved locally", vm.AutosaveStatus);
            Assert.True(File.Exists(path));
            using (File.Open(path, FileMode.Open, FileAccess.Read, FileShare.None))
            {
                vm.ClearCommand.Execute(null);
                Assert.True(vm.AutosaveFailed);
                Assert.Equal("Saved copy remains", vm.AutosaveStatus);
            }
            await vm.FlushAutosaveAsync();
            Assert.False(vm.AutosaveFailed);
            Assert.False(File.Exists(path));
            Assert.Empty(vm.AutosaveStatus);
            Assert.True(vm.CanUndoQuote);
            vm.UndoQuoteCommand.Execute(null);
            await vm.FlushAutosaveAsync();
            Assert.True(File.Exists(path));
            Assert.Equal("local@example.com", vm.Email);
        }
        finally
        {
            vm.ClearUnfinishedQuote();
            folder.Delete(recursive: true);
        }
    }
}
