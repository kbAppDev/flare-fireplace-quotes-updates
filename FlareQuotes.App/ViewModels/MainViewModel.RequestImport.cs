using System.Text.RegularExpressions;
using FlareQuotes.Core.Email;
using FlareQuotes.Core.Models;
using FlareQuotes.Core.Parsing;

namespace FlareQuotes.App.ViewModels;

public sealed partial class MainViewModel
{
    private string _importNotice = string.Empty;
    public string ImportNotice
    {
        get => _importNotice;
        private set => SetProperty(ref _importNotice, value);
    }

    private IReadOnlyList<string> _importedFields = [];
    public IReadOnlyList<string> ImportedFields
    {
        get => _importedFields;
        private set => SetProperty(ref _importedFields, value);
    }

    private void InitializeImportTracking()
    {
        PropertyChanged += (_, args) =>
        {
            if (args.PropertyName is nameof(Model) or nameof(Size) or nameof(GlassHeight) or
                nameof(FireplaceQuantity) or nameof(FireplaceLocation) or nameof(ClassicMediaChoice) or
                nameof(Email) or nameof(Phone) or nameof(Postal) or nameof(InstallDate) or
                nameof(ClientName) or nameof(ProjectName))
                ForgetImportedField(args.PropertyName);
        };
        SelectedFeatures.CollectionChanged += (_, _) => ForgetImportedField(nameof(SelectedFeatures));
        SelectedPremiumMedia.CollectionChanged += (_, _) => ForgetImportedField(nameof(SelectedPremiumMedia));
        Fireplaces.CollectionChanged += (_, _) => ForgetImportedField(nameof(Fireplaces));
    }

    private void ForgetImportedField(string field)
    {
        if (ImportedFields.Contains(field))
            ImportedFields = ImportedFields.Where(name => name != field).ToArray();
        // Changing a phone number or address doesn't resolve an ambiguous fireplace.
        if (field is nameof(Model) or nameof(Size) or nameof(GlassHeight) or nameof(FireplaceQuantity) or
            nameof(SelectedFeatures) or nameof(SelectedPremiumMedia) or nameof(ClassicMediaChoice) or nameof(Fireplaces))
            ImportNotice = string.Empty;
    }

    private void ResetImportTracking()
    {
        ImportNotice = string.Empty;
        ImportedFields = [];
    }

    private void ReviewImport(string message, bool inRequest = false)
    {
        IsRequestCollapsed = false;
        RequestHint = inRequest ? message : string.Empty;
        ImportNotice = inRequest ? string.Empty : message;
        StatusMessage = message;
    }

    // Automatic paste is for a new quote only. Deliberate Auto-fill and Ctrl+Enter
    // share the same validation, but can merge a single request with the open editor.
    public Task AutoFillNewPasteAsync() => ImportRequestAsync(automatic: true);
    private Task AutoFillAsync() => ImportRequestAsync(automatic: false);

    private async Task ImportRequestAsync(bool automatic)
    {
        if (!CanEditQuote || WorkflowStage != QuoteWorkflowStage.Review ||
            (automatic && !AutoFillCommand.CanExecute(null)))
            return;
        if (string.IsNullOrWhiteSpace(RawRequest))
        {
            IsRequestCollapsed = false;
            return;
        }

        var previous = CaptureQuoteUndo();
        if (previous is null)
            return;
        var existing = FireplaceQuantity != 1 || LeadTime != "3-5 Business Days" ||
                       !string.IsNullOrWhiteSpace(CustomLeadTime) ||
                       HasUnfinishedQuoteContent(previous.Quote, includeRequest: false);
        if (automatic && existing)
        {
            // Keep the request and its explicit Auto-fill hint visible without replacing existing details.
            IsRequestCollapsed = false;
            return;
        }

        var analysis = QuoteRequestAnalyzer.Analyze(RawRequest, _parser);
        var batch = analysis.Units.Count > 1;
        if (batch && existing)
        {
            ReviewImport("Multiple fireplaces found. Start a blank quote or apply one request at a time. Your current quote is unchanged.", true);
            return;
        }
        if (batch && (analysis.Units.Any(unit => string.IsNullOrWhiteSpace(unit.Request.FireplaceLocation)) ||
                      analysis.Units.Select(unit => unit.Request.FireplaceLocation.Trim())
                          .Distinct(StringComparer.OrdinalIgnoreCase).Count() != analysis.Units.Count))
        {
            ReviewImport("Multiple fireplaces found. Give each fireplace a separate room name and model before using Auto-fill.", true);
            return;
        }

        var first = analysis.Units[0];
        var model = first.Request.Model;
        var issue = string.IsNullOrWhiteSpace(model) ? string.Empty : FireplaceModelClassifier.PricingIssue(model);
        if (!batch && IsDiscontinuedCommercialModel(model))
        {
            ReviewImport(FireplaceModelClassifier.DiscontinuedCommercialMessage);
            return;
        }
        if (!batch && issue.Length > 0)
        {
            // Leave an explicitly entered unsupported model editable, never substituting a different one.
            if (!automatic && !existing && issue == FireplaceModelClassifier.UnknownModelMessage)
            {
                Model = model;
                RememberQuoteForUndo(previous, "Undo auto-fill");
            }
            ReviewImport(issue);
            return;
        }
        if (analysis.Warnings.Count > 0)
        {
            if (!automatic && !existing && !batch && FireplaceModelClassifier.IsFourSided(model) &&
                ConfigurationIssue(analysis.Request.Model, analysis.Request.Size, analysis.Request.GlassHeight) ==
                FireplaceModelClassifier.FourSidedPricingMessage)
            {
                Model = "Four-Sided";
                RememberQuoteForUndo(previous, "Undo auto-fill");
            }
            ReviewImport(string.Join(" ", analysis.Warnings.Distinct(StringComparer.Ordinal)));
            return;
        }
        if (!batch && automatic && string.IsNullOrWhiteSpace(model))
        {
            ReviewImport("No supported fireplace recognized. Check the request or switch to Manual to choose a style.", true);
            return;
        }
        if (existing && first.HasExclusions &&
            (SelectedFeatures.Count > 0 || SelectedPremiumMedia.Count > 0 || ClassicMediaChoice is not null ||
             SelectedAdditionalClassicMedia.Count > 0))
        {
            ReviewImport("The request excludes options. Review the current selections before removing anything. The quote is unchanged.");
            return;
        }

        var imported = new HashSet<string>(StringComparer.Ordinal);
        ResetImportTracking();
        if (batch)
        {
            // The batch starts with an empty quote. Apply through the same catalog
            // checks and feature rules as individual cards, or restore the entire draft.
            var complete = false;
            var room = string.Empty;
            try
            {
                await MergeContactDetailsAsync(analysis.Request, imported);
                foreach (var unit in analysis.Units)
                {
                    room = unit.Request.FireplaceLocation;
                    ApplyImportedUnit(unit, []);
                    if (!HasCompleteSelection || !AddFireplaceCommand.CanExecute(null))
                        break;
                    AddFireplaceToQuote();
                }
                complete = Fireplaces.Count == analysis.Units.Count;
            }
            finally
            {
                if (!complete)
                    RestoreUnfinishedQuoteState(previous.Quote);
            }
            if (!complete)
            {
                ReviewImport($"Check the style, width and glass height for {room}. No fireplaces were added.");
                return;
            }
            imported.Add(nameof(Fireplaces));
        }
        else
        {
            await MergeContactDetailsAsync(analysis.Request, imported);
            // The old manual large-code entry keeps its implicit regular height until the user
            // changes width. The automatic path highlights the decoded 16-inch choice.
            var legacyLarge = !automatic && GlassHeight.Length == 0 && analysis.Request.GlassHeight.Length == 0 &&
                              first.Request.Model.StartsWith("Large ", StringComparison.Ordinal) &&
                              Regex.IsMatch(first.RawText, @"(?i)\bLDV[- ]*(?:FF|LC|RC|DC)[- ]*\d{3}\b");
            if (legacyLarge)
                first.Request.GlassHeight = string.Empty;
            ApplyImportedUnit(first, imported);
            if (!legacyLarge && !HasCompleteSelection && ModelPricingIssue.Length == 0)
                ValidatePickerSelection(true);
        }

        ImportedFields = imported.ToArray();
        RememberQuoteForUndo(previous, "Undo auto-fill");
        IsStylePickerOpen = !HasSelectedStyle;
        UpdateStatusCards();
        if (ModelPricingIssue.Length > 0)
        {
            ReviewImport(ModelPricingIssue);
            return;
        }
        if (imported.Count > 0 && BuilderView == QuoteBuilderView.Request)
            BuilderView = QuoteBuilderView.Selector;
        StatusMessage = batch ? $"Added {analysis.Units.Count} fireplaces. Review each room before previewing."
                              : "Auto-fill complete. Manual selections remain available.";
    }

    private async Task MergeContactDetailsAsync(QuoteRequest request, HashSet<string> imported)
    {
        void Merge(string field, string value, Action<string> assign)
        {
            if (string.IsNullOrWhiteSpace(value))
                return;
            assign(value);
            imported.Add(field);
        }

        Merge(nameof(ProjectName), request.ProjectName, value => ProjectName = value);
        // The parser can infer a name from any short line of prose. Do not
        // replace an existing customer's name with an unlabeled feature or greeting.
        if (string.IsNullOrWhiteSpace(ClientName) ||
            Regex.IsMatch(RawRequest, @"(?im)^[ \t]*(?:name|(?:client|customer|contact)(?: name)?)[ \t]*:"))
            Merge(nameof(ClientName), request.ClientName, value => ClientName = value);
        Merge(nameof(Email), EmailAddressNormalizer.NormalizeSingleOrEmpty(request.Email), value => Email = value);
        Merge(nameof(Phone), request.Phone, value => Phone = value);
        var address = await ResolveProjectAddressForQuoteAsync(FirstNonBlank(request.ProjectAddress, request.Postal), RawRequest);
        if (Postal.Length == 0 || request.ProjectAddress.Length > 0 || request.Postal.Length > 0)
            Merge(nameof(Postal), address, value => Postal = value);
        Merge(nameof(InstallDate), request.InstallDate, value => InstallDate = value);
    }

    private void ApplyImportedUnit(QuoteRequestUnit unit, HashSet<string> imported)
    {
        var parsed = unit.Request;
        var suppliedWidth = parsed.Size;
        var suppliedHeight = FirstNonBlank(NormalizeGlassHeightAlias(parsed.GlassHeight),
            ExtractGlassHeightFromModelCode(parsed.Model), ExtractGlassHeightFromModelCode(unit.RawText));
        if (!string.IsNullOrWhiteSpace(parsed.Model))
        {
            ValidatePickerSelection(false);
            imported.Add(nameof(Model));
            if (FireplaceModelClassifier.TryDecodeFourSided(parsed.Model, out var skuWidth, out var skuHeight))
            {
                Model = "Four-Sided";
                if (skuWidth.Length > 0 && skuWidth != parsed.Size)
                    Size = suppliedWidth = string.Empty;
                if (skuHeight.Length > 0 && skuHeight != parsed.GlassHeight)
                    GlassHeight = suppliedHeight = string.Empty;
            }
            else
            {
                Model = IsIndoorOutdoorSeeThroughModelCode(parsed.Model)
                    ? FirstNonBlank(ExtractIndoorOutdoorSeeThroughModelCode(parsed.Model), parsed.Model)
                    : parsed.Model;
            }
        }

        if (!string.IsNullOrWhiteSpace(suppliedWidth))
        {
            Size = suppliedWidth;
            imported.Add(nameof(Size));
        }
        if (IsTraditionalStyle)
            GlassHeight = string.Empty;
        else if (!string.IsNullOrWhiteSpace(suppliedHeight))
        {
            GlassHeight = suppliedHeight;
            imported.Add(nameof(GlassHeight));
        }
        ApplyPassageDefaultsForModel(Model);
        if (!string.IsNullOrWhiteSpace(parsed.FireplaceLocation))
        {
            FireplaceLocation = parsed.FireplaceLocation;
            imported.Add(nameof(FireplaceLocation));
        }
        if (unit.Quantity is int quantity)
        {
            FireplaceQuantity = quantity;
            imported.Add(nameof(FireplaceQuantity));
        }

        var type = DetectType(Model, Size);
        RefreshSelectionOptions(preserveSelected: true, forceType: type);
        var selectionModel = IsFourSided && ConfigurationIssue(Model, Size, GlassHeight) == string.Empty
            ? CanonicalModelForQuote(Model, type, Size, GlassHeight) : Model;
        foreach (var feature in _featureSelectionService.DetectFromText(unit.RawText, type, selectionModel))
        {
            SetFeatureSelected(feature.Key, true);
            if (SelectedFeatures.Any(item => item.Key == feature.Key))
                imported.Add(nameof(SelectedFeatures));
        }
        foreach (var media in _mediaSelectionService.DetectFromText(unit.RawText, type, selectionModel))
        {
            if (media.IsPremium)
            {
                SetPremiumMediaSelected(media.Key, true);
                if (SelectedPremiumMedia.Any(item => item.Key == media.Key))
                    imported.Add(nameof(SelectedPremiumMedia));
            }
            else if (!imported.Contains(nameof(ClassicMediaChoice)) &&
                     ClassicMediaOptions.FirstOrDefault(x => x.Key == media.Key) is { } choice)
            {
                ClassicMediaChoice = choice;
                imported.Add(nameof(ClassicMediaChoice));
            }
        }
    }
}
