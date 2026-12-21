using CommunityToolkit.Mvvm.Input;

namespace FlareQuotes.App.ViewModels;

public sealed partial class MainViewModel
{
    // Keep one recovery point in this window only. Neither quote history nor autosave
    // should ever retain cleared customer details just to support Undo.
    private sealed record QuoteUndoState(UnfinishedQuoteState Quote, bool RequestCollapsed, bool SideBySide,
        bool PickerOpen, StyleGroup Group);

    private QuoteUndoState? _quoteUndo;
    public RelayCommand UndoQuoteCommand { get; private set; } = null!;
    public string UndoQuoteLabel { get; private set; } = string.Empty;
    public bool CanUndoQuote => _quoteUndo is not null && WorkflowStage == QuoteWorkflowStage.Review &&
                                CanEditQuote && !AutoFillCommand.IsRunning;

    private void InitializeQuoteUndo()
    {
        UndoQuoteCommand = new RelayCommand(UndoQuote, () => CanUndoQuote);
        PropertyChanged += (_, args) =>
        {
            if (args.PropertyName is nameof(CanEditQuote) or nameof(WorkflowStage))
                NotifyQuoteUndo();
        };
        AutoFillCommand.PropertyChanged += (_, args) =>
        {
            if (args.PropertyName == nameof(AutoFillCommand.IsRunning))
                NotifyQuoteUndo();
        };
    }

    private void NotifyQuoteUndo()
    {
        OnPropertyChanged(nameof(CanUndoQuote));
        UndoQuoteCommand.NotifyCanExecuteChanged();
    }

    private QuoteUndoState? CaptureQuoteUndo()
    {
        var state = CaptureUnfinishedQuoteState();
        return HasUnfinishedQuoteContent(state)
            ? new QuoteUndoState(state, IsRequestCollapsed, IsRequestSideBySide, IsStylePickerOpen, SelectedStyleGroup)
            : null;
    }

    private void RememberQuoteForUndo(QuoteUndoState? previous, string label)
    {
        _quoteUndo = previous;
        UndoQuoteLabel = previous is null ? string.Empty : label;
        OnPropertyChanged(nameof(UndoQuoteLabel));
        NotifyQuoteUndo();
    }

    private void ForgetQuoteUndo()
    {
        if (_quoteUndo is not null)
            RememberQuoteForUndo(null, string.Empty);
    }

    private void UndoQuote()
    {
        if (!CanUndoQuote || _quoteUndo is not { } previous)
            return;

        ForgetQuoteUndo();
        // Cancel any stale review results and force a fresh PDF for the restored state.
        InvalidatePricedSnapshot();
        _useCompletedQuoteForMessages = false;
        var missingPhotos = RestoreUnfinishedQuoteState(previous.Quote);
        ResetImportTracking();
        IsRequestCollapsed = previous.RequestCollapsed;
        IsRequestSideBySide = previous.SideBySide;
        IsStylePickerOpen = previous.PickerOpen;
        SelectedStyleGroup = previous.Group;
        StatusMessage = missingPhotos == 0
            ? "Previous quote restored."
            : $"Quote restored. Reattach {missingPhotos} missing photo(s) before drafting.";
        ScheduleUnfinishedQuoteSave();
    }
}
