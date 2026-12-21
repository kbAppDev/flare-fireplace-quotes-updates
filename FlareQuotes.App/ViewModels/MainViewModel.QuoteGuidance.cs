using FlareQuotes.Core.Email;
using FlareQuotes.Core.Models;

namespace FlareQuotes.App.ViewModels;

public sealed partial class MainViewModel
{
    public sealed record QuoteCheck(string Message, string Field, FireplaceQuoteDraft? SavedUnit = null);

    private string _nextQuoteField = string.Empty;
    public string NextQuoteField
    {
        get => _nextQuoteField;
        private set => SetProperty(ref _nextQuoteField, value);
    }

    public IReadOnlyList<QuoteCheck> QuoteChecks { get; private set; } = [];
    public string QuoteCheckSummary => QuoteChecks.Count switch
    {
        0 => string.Empty,
        1 => QuoteChecks[0].Message,
        _ => $"Review {QuoteChecks.Count} items  ·  {QuoteChecks[0].Message}"
    };

    private void InitializeQuoteGuidance()
    {
        NextQuoteField = FindNextField();
        PropertyChanged += (_, e) =>
        {
            if (e.PropertyName is nameof(PickerSummary) or nameof(CanGeneratePreview) or
                nameof(HasPreviewProblem) or nameof(HasInvalidDiscount) or nameof(IsEditingFireplace))
                NextQuoteField = FindNextField();

            // The final check uses the actual items headed to preview. Never price or open a
            // workbook on a keystroke and never turn an advisory into a new required field.
            if (e.PropertyName == nameof(WorkflowStage))
            {
                QuoteChecks = WorkflowStage == QuoteWorkflowStage.Review ? [] : CheckQuote();
                OnPropertyChanged(nameof(QuoteChecks));
                OnPropertyChanged(nameof(QuoteCheckSummary));
            }
        };
    }

    private string FindNextField()
    {
        if (HasInvalidDiscount)
            return nameof(DiscountPercentText);
        if (string.IsNullOrWhiteSpace(Model))
            return Fireplaces.Count == 0 || HasPendingNewFireplace ? nameof(Model) : string.Empty;
        if (!HasSelectedStyle)
            return nameof(Model);
        if (!WidthChoices.Any(option => option.IsSelected))
            return nameof(Size);
        if (!IsTraditionalStyle && !GlassChoices.Any(option => option.IsSelected))
            return nameof(GlassHeight);
        if (ModelPricingIssue.Length > 0 || HasPreviewProblem)
            return nameof(Model);
        return IsEditingFireplace || HasPendingNewFireplace ? nameof(AddFireplaceCommand) : string.Empty;
    }

    internal IReadOnlyList<QuoteCheck> CheckQuote()
    {
        var checks = new List<QuoteCheck>();
        if (!string.IsNullOrWhiteSpace(ImportNotice))
            checks.Add(new(ImportNotice, nameof(RawRequest)));
        if (!EmailAddressNormalizer.TryNormalizeSingle(Email, out _))
            checks.Add(new("Enter one customer email to create a Gmail draft", nameof(Email)));
        if (string.IsNullOrWhiteSpace(ProjectName) && string.IsNullOrWhiteSpace(ClientName))
            checks.Add(new("Consider adding a project or customer name", nameof(ProjectName)));

        var locations = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        if (Fireplaces.Count == 0 && HasCurrentCard)
        {
            CheckUnit(SelectedStyleName, FireplaceLocation, FireplaceQuantity, SelectedFeatures,
                TryGetCurrentDiscount(out var discount) ? discount : 0m, null);
        }
        for (var i = 0; i < Fireplaces.Count; i++)
        {
            var unit = Fireplaces[i];
            CheckUnit($"#{i + 1} {unit.DisplayName}", unit.Location, unit.Quantity, unit.Features, unit.DiscountPercent, unit);
        }
        return checks;

        void CheckUnit(string name, string location, int quantity, IEnumerable<FeatureSelection> options,
                       decimal discount, FireplaceQuoteDraft? unit)
        {
            if (Fireplaces.Count > 1 && string.IsNullOrWhiteSpace(location))
                checks.Add(new($"Add a room name for {name}", nameof(FireplaceLocation), unit));
            else if (!string.IsNullOrWhiteSpace(location) && !locations.Add(location.Trim()))
                checks.Add(new($"Check repeated location for {name}", nameof(FireplaceLocation), unit));

            if (quantity != 1)
                checks.Add(new($"Confirm {quantity} identical units for {name}", nameof(FireplaceQuantity), unit));
            if (discount >= 50m)
                checks.Add(new($"Confirm {discount:0.##}% off the base price for {name}", nameof(DiscountPercentText), unit));

            if (options.Count(f => IsHeatReleaseChoice(f.Key)) > 1)
                checks.Add(new($"Review multiple heat release options for {name}", nameof(SelectedFeatures), unit));
            if (options.Count(f => f.Key == "reflective_black_interior" ||
                f.Key.EndsWith("_brick_traditional", StringComparison.Ordinal)) > 1)
                checks.Add(new($"Review multiple interior finishes for {name}", nameof(SelectedFeatures), unit));
        }
    }
}
