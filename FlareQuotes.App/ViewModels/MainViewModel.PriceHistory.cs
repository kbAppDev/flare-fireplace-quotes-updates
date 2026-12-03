using FlareQuotes.Core.Models;

namespace FlareQuotes.App.ViewModels;

public sealed partial class MainViewModel
{
    private QuotePriceSnapshot? _recallBaseline;

    public string RecallPriceSummary { get; private set; } = string.Empty;
    public IReadOnlyList<string> RecallPriceDetails { get; private set; } = [];
    public bool HasRecallPriceSummary => RecallPriceSummary.Length > 0;

    private void SetRecallBaseline(QuotePriceSnapshot? baseline)
    {
        _recallBaseline = baseline;
        SetRecallComparison(string.Empty, []);
    }

    private void CompareRecalledPrices(QuoteRequest request, PricedQuoteResult priced)
    {
        if (_recallBaseline is null)
            return;
        var current = QuotePriceSnapshot.Capture(request, priced);
        var comparison = _recallBaseline.Compare(current);
        SetRecallComparison(comparison.Summary, comparison.Details);
    }

    private void SetRecallComparison(string summary, IReadOnlyList<string> details)
    {
        RecallPriceSummary = summary;
        RecallPriceDetails = details;
        OnPropertyChanged(nameof(RecallPriceSummary));
        OnPropertyChanged(nameof(RecallPriceDetails));
        OnPropertyChanged(nameof(HasRecallPriceSummary));
    }
}
