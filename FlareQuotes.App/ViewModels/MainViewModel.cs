using System;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Globalization;
using System.Text.RegularExpressions;
using System.Text.Json;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using FlareQuotes.Core.Email;
using FlareQuotes.Core.Models;
using FlareQuotes.Core.Services;
using FlareQuotes.Core.Paths;
using FlareQuotes.Core.Security;
using FlareQuotes.App.Services;

namespace FlareQuotes.App.ViewModels;

public sealed partial class MainViewModel : ObservableObject
{
    private readonly FourSidedFramingGuides? _framingGuides;
    private readonly IQuoteRequestParser _parser;
    private readonly IFeatureSelectionService _featureSelectionService;
    private readonly IMediaSelectionService _mediaSelectionService;
    private readonly IPriceBookService _priceBookService;
    private readonly IQuotePdfService _quotePdfService;
    private readonly ISettingsService _settingsService;
    private readonly DraftWorkflowService _draftWorkflowService;
    private readonly AppSettings _settings;
    private readonly IAppLogger _logger;

    private string _rawRequest = string.Empty;
    private string _projectName = string.Empty;
    private string _clientName = string.Empty;
    private string _email = string.Empty;
    private string _phone = string.Empty;
    private string _postal = string.Empty;
    private string _installDate = string.Empty;
    private string _model = string.Empty;
    private string _size = string.Empty;
    private string _glassHeight = string.Empty;
    private string _fireplaceLocation = string.Empty;
    private int _fireplaceQuantity = 1;
    private string _leadTime = "3-5 Business Days";
    private string _statusMessage = "Ready. Choose a style or paste a quote request.";
    private string _gmailStatusText = InitialGmailStatusText();
    private string _featureSearch = string.Empty;
    private string _classicMediaSearch = string.Empty;
    private string _additionalClassicMediaSearch = string.Empty;
    private string _premiumMediaSearch = string.Empty;
    private bool _isFeatureDropdownOpen;
    private bool _isClassicMediaDropdownOpen;
    private bool _isAdditionalClassicMediaDropdownOpen;
    private bool _isPremiumMediaDropdownOpen;
    private bool _isLeadTimeDropdownOpen;
    private string _customLeadTime = string.Empty;
    private SelectableMediaOption? _classicMediaChoice;
    private SelectableMediaOption? _additionalClassicMediaChoice;
    private QuoteWorkflowStage _workflowStage = QuoteWorkflowStage.Review;
    private string _generatedPdfPath = string.Empty;
    private string _manualPhotoAttachmentPath = string.Empty;
    private QuoteRequest? _lastRequest;
    private PricedQuoteResult? _lastPricedQuote;
    private string _lastPricedWorkbookPath = string.Empty;
    private string _previewProblem = string.Empty;

    public string ActivePriceBookLabel => PricingCatalog.Label(PricingCatalog.Resolve(_settings.PricingFile));
    public string PreviewProblem
    {
        get => _previewProblem;
        private set
        {
            if (SetProperty(ref _previewProblem, value))
            {
                OnPropertyChanged(nameof(HasPreviewProblem));
                OnPropertyChanged(nameof(ReadinessText));
            }
        }
    }
    public bool HasPreviewProblem => !string.IsNullOrEmpty(PreviewProblem);
    private LastQuoteSnapshot? _lastCompletedQuoteSnapshot;
    private bool _canRecallLastQuote;
    private string _manualUrlToolName = string.Empty;
    private string _manualUrlValue = string.Empty;
    private bool _specLinksReviewed;
    private long _specLinkReviewGeneration;
    private readonly List<SpecLinkDraft> _specLinkGroupMetadata = [];
    private FireplaceQuoteDraft? _editingFireplace;

    public MainViewModel(IQuoteRequestParser parser, IFeatureSelectionService featureSelectionService,
                         IMediaSelectionService mediaSelectionService, IPriceBookService priceBookService,
                         IQuotePdfService quotePdfService, ISettingsService settingsService,
                         DraftWorkflowService draftWorkflowService, IAppLogger logger,
                         FourSidedFramingGuides? framingGuides = null)
    {
        _framingGuides = framingGuides;
        _parser = parser;
        _featureSelectionService = featureSelectionService;
        _mediaSelectionService = mediaSelectionService;
        _priceBookService = priceBookService;
        _quotePdfService = quotePdfService;
        _settingsService = settingsService;
        _draftWorkflowService = draftWorkflowService;
        _logger = logger;
        _settings = _settingsService.LoadAsync().GetAwaiter().GetResult();

        AutoFillCommand = new AsyncRelayCommand(() => EditQuoteWhenIdleAsync(AutoFillAsync), () => CanEditQuote);
        ClearCommand = new RelayCommand(() => EditQuoteWhenIdle(Clear), () => CanEditQuote);
        RecallLastQuoteCommand = new RelayCommand(() => EditQuoteWhenIdle(RecallLastQuote), () => CanEditQuote);
        RecallQuoteCommand = new RelayCommand<object>(
            value => EditQuoteWhenIdle(() => RecallQuote(value)), _ => CanEditQuote);
        RemoveFeatureCommand = new RelayCommand<FeatureSelection>(
            value => EditQuoteWhenIdle(() => RemoveFeature(value)), _ => CanEditQuote);
        RemovePremiumMediaCommand = new RelayCommand<MediaSelection>(
            value => EditQuoteWhenIdle(() => RemovePremiumMedia(value)), _ => CanEditQuote);
        RemoveAdditionalClassicMediaCommand = new RelayCommand<MediaSelection>(
            value => EditQuoteWhenIdle(() => RemoveAdditionalClassicMedia(value)), _ => CanEditQuote);
        ToggleFeatureCommand = new RelayCommand<SelectableFeatureOption>(
            value => EditQuoteWhenIdle(() => ToggleFeature(value)), _ => CanEditQuote);
        TogglePremiumMediaCommand = new RelayCommand<SelectableMediaOption>(
            value => EditQuoteWhenIdle(() => TogglePremiumMedia(value)), _ => CanEditQuote);
        SelectClassicMediaCommand = new RelayCommand<SelectableMediaOption>(
            value => EditQuoteWhenIdle(() => SelectClassicMedia(value)), _ => CanEditQuote);
        SelectAdditionalClassicMediaCommand = new RelayCommand<SelectableMediaOption>(
            value => EditQuoteWhenIdle(() => SelectAdditionalClassicMedia(value)), _ => CanEditQuote);
        ClearClassicMediaCommand = new RelayCommand(() => EditQuoteWhenIdle(ClearClassicMedia), () => CanEditQuote);
        ClearAdditionalClassicMediaCommand = new RelayCommand(() => EditQuoteWhenIdle(ClearAdditionalClassicMedia), () => CanEditQuote);
        ClearFeaturesCommand = new RelayCommand(() => EditQuoteWhenIdle(ClearFeaturesFromDropdown), () => CanEditQuote);
        ClearPremiumMediaCommand = new RelayCommand(() => EditQuoteWhenIdle(ClearPremiumMediaFromDropdown), () => CanEditQuote);
        ClearLeadTimeCommand = new RelayCommand(() => EditQuoteWhenIdle(ClearLeadTime), () => CanEditQuote);
        CloseFeatureDropdownCommand = new RelayCommand(() => IsFeatureDropdownOpen = false);
        CloseClassicMediaDropdownCommand = new RelayCommand(() => IsClassicMediaDropdownOpen = false);
        CloseAdditionalClassicMediaDropdownCommand =
            new RelayCommand(() => IsAdditionalClassicMediaDropdownOpen = false);
        ClosePremiumMediaDropdownCommand = new RelayCommand(() => IsPremiumMediaDropdownOpen = false);
        CloseLeadTimeDropdownCommand = new RelayCommand(() => IsLeadTimeDropdownOpen = false);
        SelectUrlVerificationFireplaceCommand =
            new RelayCommand<UrlVerificationFireplaceCard>(SelectUrlVerificationFireplace,
                card => card is not null && CanChangeSpecReview);
        AddManualUrlCommand = new RelayCommand(AddManualUrl, () => CanChangeSpecReview);
        ChooseWidthCommand = new RelayCommand<string>(value => EditQuoteWhenIdle(() => ChooseDimension(value, true)), _ => CanEditQuote);
        ChooseGlassCommand = new RelayCommand<string>(value => EditQuoteWhenIdle(() => ChooseDimension(value, false)), _ => CanEditQuote);
        ChooseFourSidedWidthCommand = new RelayCommand<string>(value =>
        {
            if (IsFourSided)
                ChooseWidthCommand.Execute(value);
        });
        ChooseFourSidedHeightCommand = new RelayCommand<string>(value =>
        {
            if (IsFourSided)
                ChooseGlassCommand.Execute(value);
        });
        ChooseIndoorStyleCommand = new RelayCommand<IndoorStyleChoice>(
            choice => EditQuoteWhenIdle(() => ChooseStyle(choice)), choice => choice is not null && CanEditQuote);
        PropertyChanged += StylePickerPropertyChanged;
        RemoveSpecLinkCommand = new RelayCommand<UrlVerificationRowVm>(
            RemoveSpecLink,
            row => row?.SourceLink is { } link && SpecLinks.Contains(link) && CanChangeSpecReview);

        SpecLinks.CollectionChanged += (_, _) =>
        {
            RefreshUrlVerificationCards();
            RemoveSpecLinkCommand.NotifyCanExecuteChanged();
        };
        SelectLeadTimeCommand = new RelayCommand<string>(
            value => EditQuoteWhenIdle(() => SelectLeadTime(value)), _ => CanEditQuote);
        AddFireplaceCommand = new RelayCommand(() => EditQuoteWhenIdle(AddFireplaceToQuote),
            () => CanEditQuote && !string.IsNullOrWhiteSpace(Model) && !HasInvalidCurrentDiscount && ModelPricingIssue.Length == 0);
        ClearCurrentFireplaceCommand = new RelayCommand(() => EditQuoteWhenIdle(ClearCurrentFireplaceInputs), () => CanEditQuote);
        DecreaseFireplaceQuantityCommand = new RelayCommand(
            () => EditQuoteWhenIdle(() => FireplaceQuantity--),
            () => CanEditQuote && FireplaceQuantity > 1);
        IncreaseFireplaceQuantityCommand = new RelayCommand(
            () => EditQuoteWhenIdle(() => FireplaceQuantity++),
            () => CanEditQuote && FireplaceQuantity < 100);
        RemoveFireplaceCommand = new RelayCommand<FireplaceQuoteDraft>(
            value => EditQuoteWhenIdle(() => RemoveFireplace(value)), _ => CanEditQuote);
        EditFireplaceCommand = new RelayCommand<FireplaceQuoteDraft>(
            value => EditQuoteWhenIdle(() => EditFireplace(value)), _ => CanEditQuote);
        MoveFireplaceUpCommand = new RelayCommand<FireplaceQuoteDraft>(
            fireplace => MoveFireplaceByOffset(fireplace, -1),
            fireplace => CanMoveFireplaceByOffset(fireplace, -1));
        MoveFireplaceDownCommand = new RelayCommand<FireplaceQuoteDraft>(
            fireplace => MoveFireplaceByOffset(fireplace, 1),
            fireplace => CanMoveFireplaceByOffset(fireplace, 1));
        Fireplaces.CollectionChanged += (_, _) => NotifyFireplaceMoveCommandsChanged();
        NextToPreviewCommand = new AsyncRelayCommand(() => EditQuoteWhenIdleAsync(NextToPreviewAsync),
            () => CanGeneratePreview);
        BackToReviewCommand = new RelayCommand(() => NavigateBackWhenIdle(QuoteWorkflowStage.Review),
            () => CanEditQuote);
        NextToSpecLinksCommand = new AsyncRelayCommand(() => EditQuoteWhenIdleAsync(NextToSpecLinksAsync),
            () => CanEditQuote);
        BackToPreviewCommand = new RelayCommand(() => NavigateBackWhenIdle(QuoteWorkflowStage.PdfPreview),
            () => CanEditQuote);
        CreateDraftCommand = new AsyncRelayCommand(CreateDraftAsync, () => CanCreateGmailDraft);
        CreateDraftCommand.PropertyChanged += (_, args) =>
        {
            if (args.PropertyName == nameof(CreateDraftCommand.IsRunning))
            {
                NotifyQuoteEditingAvailability();
                BackToReviewCommand.NotifyCanExecuteChanged();
                BackToPreviewCommand.NotifyCanExecuteChanged();
                AddManualUrlCommand.NotifyCanExecuteChanged();
                RemoveSpecLinkCommand.NotifyCanExecuteChanged();
                ChooseFireplacePhotoCommand?.NotifyCanExecuteChanged();
                ClearFireplacePhotoCommand?.NotifyCanExecuteChanged();
            }
        };
        ChooseFireplacePhotoCommand = new RelayCommand(ChooseFireplacePhoto, () => CanEditSpecLinks);
        ClearFireplacePhotoCommand = new RelayCommand(ClearFireplacePhoto, () => CanEditSpecLinks);
        OpenGeneratedPdfCommand = new RelayCommand(OpenGeneratedPdf);
        FireplacePhotoPaths.CollectionChanged += (_, _) =>
        {
            OnPropertyChanged(nameof(FireplacePhotoSummary));
            OnPropertyChanged(nameof(FireplacePhotoFileNames));
            OnPropertyChanged(nameof(FireplacePhotoDisplayText));
        };

        foreach (var preset in _settings.LeadTimePresets.DefaultIfEmpty("3-5 Business Days"))
            LeadTimePresets.Add(preset);
        if (!LeadTimePresets.Contains("TBD"))
            LeadTimePresets.Add("TBD");

        LoadRecallHistory();

        StatusCards.Add(new QuoteStatusCard
        {
            Name = "Fireplace Model",
            Detail = "Model missing.",
            State = QuoteFlowStepState.Pending
        });
        StatusCards.Add(new QuoteStatusCard
        {
            Name = "Fireplace Size",
            Detail = "Size missing.",
            State = QuoteFlowStepState.Pending
        });
        StatusCards.Add(new QuoteStatusCard
        {
            Name = "Fireplace Glass Height",
            Detail = "Glass height missing.",
            State = QuoteFlowStepState.Pending
        });
        StatusCards.Add(new QuoteStatusCard
        {
            Name = "Additional Features",
            Detail = "No features selected.",
            State = QuoteFlowStepState.Pending
        });
        StatusCards.Add(new QuoteStatusCard
        {
            Name = "Classic Media",
            Detail = "No classic media selected.",
            State = QuoteFlowStepState.Pending
        });
        StatusCards.Add(new QuoteStatusCard
        {
            Name = "Premium Media",
            Detail = "No premium media selected.",
            State = QuoteFlowStepState.Pending
        });

        RefreshSelectionOptions(preserveSelected: false);
        UpdateStatusCards();
        InitializeWorkflowPolish();
        InitializeMessaging();
        InitializeAutosave();
    }

    public string RawRequest
    {
        get => _rawRequest;
        set
        {
            if (SetProperty(ref _rawRequest, value))
                RequestHint = string.IsNullOrEmpty(value) ? string.Empty
                    : "Auto-fill replaces the current details and fireplace selections. Press Ctrl+Enter to apply.";
        }
    }

    private string _requestHint = string.Empty;
    public string RequestHint
    {
        get => _requestHint;
        internal set => SetProperty(ref _requestHint, value);
    }
    public string ProjectName
    {
        get => _projectName;
        set => SetProperty(ref _projectName, value);
    }
    public string ClientName
    {
        get => _clientName;
        set => SetProperty(ref _clientName, value);
    }
    public string Email
    {
        get => _email;
        set
        {
            if (!SetProperty(ref _email, value))
                return;

            OnPropertyChanged(nameof(CanCreateGmailDraft));
            OnPropertyChanged(nameof(GmailDraftRequirementText));
            CreateDraftCommand.NotifyCanExecuteChanged();
        }
    }
    public string Phone
    {
        get => _phone;
        set => SetProperty(ref _phone, value);
    }
    public string Postal
    {
        get => _postal;
        set => SetProperty(ref _postal, value);
    }
    public string InstallDate
    {
        get => _installDate;
        set => SetProperty(ref _installDate, value);
    }

    public bool IsFourSided => FireplaceModelClassifier.IsFourSided(Model);

    public string Model
    {
        get => _model;
        set
        {
            var finalModel = value ?? string.Empty;
            var decodedSize = string.Empty;
            var decodedGlassHeight = string.Empty;
            var decodedTraditionalModel = false;

            var catalogModel = FireplaceModelClassifier.NormalizeCatalogModel(finalModel);
            if (catalogModel is "FFPASS" or "STPASS")
                finalModel = catalogModel;
            if (FireplaceModelClassifier.TryDecodeFourSided(catalogModel, out var fsSize, out var fsHeight))
            {
                decodedSize = fsSize;
                decodedGlassHeight = fsHeight;
                // Keep partial codes editable so typing FS70 can continue to FS70EH.
                if (fsHeight.Length > 0 && !char.IsDigit(finalModel[^1]) &&
                    !finalModel.EndsWith("E", StringComparison.OrdinalIgnoreCase))
                    finalModel = "Four-Sided";
            }
            else if (LooksLikeCompleteFireplaceCode(catalogModel))
            {
                var decoded = _parser.Parse($"Model: {catalogModel}");
                if (catalogModel == finalModel)
                    finalModel = FirstNonBlank(decoded.Model, finalModel);
                decodedSize = decoded.Size;
                decodedGlassHeight = decoded.GlassHeight;
                decodedTraditionalModel = !string.IsNullOrWhiteSpace(decoded.Model) &&
                                          DetectType(decoded.Model, decoded.Size) == FireplaceType.Traditional;
            }

            var modelChanged = SetProperty(ref _model, finalModel);
            // Full codes can change dimensions while decoding to the same display model.
            // The Size/GlassHeight setters refresh the dependent quote and selection state.
            if (!string.IsNullOrWhiteSpace(decodedSize))
                Size = decodedSize;
            if (decodedTraditionalModel || !string.IsNullOrWhiteSpace(decodedGlassHeight))
                GlassHeight = decodedGlassHeight;

            if (modelChanged)
            {
                ApplyPassageDefaultsForModel(finalModel);
                ApplyModelGlassHeightHint(finalModel);
                RefreshSelectionOptions(preserveSelected: true);
                NotifyFireplaceContextChanged();
            }
        }
    }
    public string Size
    {
        get => _size;
        set
        {
            if (SetProperty(ref _size, value))
            {
                RefreshSelectionOptions(preserveSelected: true);
                NotifyFireplaceContextChanged();
            }
        }
    }
    public string GlassHeight
    {
        get => _glassHeight;
        set
        {
            var normalized = NormalizeGlassHeightAlias(value);
            if (SetProperty(ref _glassHeight, normalized))
                NotifyFireplaceContextChanged();
        }
    }
    public string FireplaceLocation
    {
        get => _fireplaceLocation;
        set
        {
            if (SetProperty(ref _fireplaceLocation, value))
                NotifyFireplaceContextChanged();
        }
    }
    public int FireplaceQuantity
    {
        get => _fireplaceQuantity;
        set
        {
            var normalized = Math.Clamp(value, 1, 100);
            if (SetProperty(ref _fireplaceQuantity, normalized))
            {
                DecreaseFireplaceQuantityCommand.NotifyCanExecuteChanged();
                IncreaseFireplaceQuantityCommand.NotifyCanExecuteChanged();
                NotifyFireplaceContextChanged();
            }
        }
    }
    public string LeadTime
    {
        get => _leadTime;
        set
        {
            if (SetProperty(ref _leadTime, value))
            {
                OnPropertyChanged(nameof(CurrentFireplaceLeadTimePreview));
                OnPropertyChanged(nameof(LeadTimeDropdownButtonText));
            }
        }
    }
    public string StatusMessage
    {
        get => _statusMessage;
        set => SetProperty(ref _statusMessage, value);
    }
    public string GmailStatusText
    {
        get => _gmailStatusText;
        set => SetProperty(ref _gmailStatusText, value);
    }

    public bool CanCreateGmailDraft =>
        !HasUnsavedSpecLinkEdits && !HasInvalidDiscount && !IsEditingFireplace && !HasPendingNewFireplace &&
        EmailAddressNormalizer.TryNormalizeSingle(Email, out _);

    public string GmailDraftRequirementText =>
        HasInvalidDiscount ? DiscountValidationMessage :
        IsEditingFireplace ? "Save or cancel the fireplace changes before creating the draft." :
        HasPendingNewFireplace ? "Add or clear the current fireplace before creating the draft." :
        HasUnsavedSpecLinkEdits ? "Save or cancel the link being edited before creating the draft." :
        CanCreateGmailDraft
            ? $"Gmail draft recipient: {EmailAddressNormalizer.NormalizeSingleOrEmpty(Email)}"
            : "Add one valid customer email in Step 1 to enable Gmail draft creation.";
    public string GeneratedPdfPath
    {
        get => _generatedPdfPath;
        set
        {
            if (SetProperty(ref _generatedPdfPath, value))
            {
                OnPropertyChanged(nameof(GeneratedPdfSummary));
                OnPropertyChanged(nameof(GeneratedPdfUri));
            }
        }
    }
    public string GeneratedPdfSummary => string.IsNullOrWhiteSpace(GeneratedPdfPath)
                                             ? "PDF has not been generated yet."
                                             : $"Generated PDF: {Path.GetFileName(GeneratedPdfPath)}";
    public Uri? GeneratedPdfUri => string.IsNullOrWhiteSpace(GeneratedPdfPath) || !File.Exists(GeneratedPdfPath)
                                       ? null
                                       : new Uri(GeneratedPdfPath);
    public string ManualPhotoAttachmentPath
    {
        get => _manualPhotoAttachmentPath;
        set
        {
            if (SetProperty(ref _manualPhotoAttachmentPath, value))
                OnPropertyChanged(nameof(ManualPhotoAttachmentSummary));
        }
    }

    public string ManualPhotoAttachmentSummary =>
        string.IsNullOrWhiteSpace(ManualPhotoAttachmentPath)
            ? ""
            : $"Photo selected: {Path.GetFileName(ManualPhotoAttachmentPath)}";
    public bool CanRecallLastQuote
    {
        get => _canRecallLastQuote;
        private
            set => SetProperty(ref _canRecallLastQuote, value);
    }

    public string ManualUrlToolName
    {
        get => _manualUrlToolName;
        set => SetProperty(ref _manualUrlToolName, value);
    }
    public string ManualUrlValue
    {
        get => _manualUrlValue;
        set => SetProperty(ref _manualUrlValue, value);
    }
    public int RecallQuoteHistoryLimit =>
        Math.Clamp(_settings.RecallQuoteHistoryLimit <= 0 ? 5 : _settings.RecallQuoteHistoryLimit, 1, 20);

    public string FeatureSearch
    {
        get => _featureSearch;
        set
        {
            if (SetProperty(ref _featureSearch, value))
                ApplyFeatureFilter();
        }
    }
    public string ClassicMediaSearch
    {
        get => _classicMediaSearch;
        set
        {
            if (SetProperty(ref _classicMediaSearch, value))
                ApplyClassicMediaFilter();
        }
    }
    public string AdditionalClassicMediaSearch
    {
        get => _additionalClassicMediaSearch;
        set
        {
            if (SetProperty(ref _additionalClassicMediaSearch, value))
                ApplyAdditionalClassicMediaFilter();
        }
    }
    public string PremiumMediaSearch
    {
        get => _premiumMediaSearch;
        set
        {
            if (SetProperty(ref _premiumMediaSearch, value))
                ApplyPremiumMediaFilter();
        }
    }
    public bool IsFeatureDropdownOpen
    {
        get => _isFeatureDropdownOpen;
        set => SetProperty(ref _isFeatureDropdownOpen, value);
    }
    public bool IsClassicMediaDropdownOpen
    {
        get => _isClassicMediaDropdownOpen;
        set => SetProperty(ref _isClassicMediaDropdownOpen, value);
    }
    public bool IsAdditionalClassicMediaDropdownOpen
    {
        get => _isAdditionalClassicMediaDropdownOpen;
        set => SetProperty(ref _isAdditionalClassicMediaDropdownOpen, value);
    }
    public bool IsPremiumMediaDropdownOpen
    {
        get => _isPremiumMediaDropdownOpen;
        set => SetProperty(ref _isPremiumMediaDropdownOpen, value);
    }
    public bool IsLeadTimeDropdownOpen
    {
        get => _isLeadTimeDropdownOpen;
        set => SetProperty(ref _isLeadTimeDropdownOpen, value);
    }
    public string CustomLeadTime
    {
        get => _customLeadTime;
        set => SetProperty(ref _customLeadTime, value);
    }
    public SelectableMediaOption? ClassicMediaChoice
    {
        get => _classicMediaChoice;
        set
        {
            if (SetProperty(ref _classicMediaChoice, value))
            {
                if (value is not null)
                    RemoveSelectedAdditionalClassicMediaByKey(value.Key);

                SyncClassicMediaSelectionIndicator();
                ApplyAdditionalClassicMediaFilter();
                OnPropertyChanged(nameof(ClassicMediaSummary));
                OnPropertyChanged(nameof(ClassicMediaDropdownButtonText));
                OnPropertyChanged(nameof(AdditionalClassicMediaSummary));
                OnPropertyChanged(nameof(AdditionalClassicMediaDropdownButtonText));
                OnPropertyChanged(nameof(ChargeableMediaSummary));
                UpdateStatusForManualSelection();
            }
        }
    }
    public SelectableMediaOption? AdditionalClassicMediaChoice
    {
        get => _additionalClassicMediaChoice;
        set
        {
            if (value is null)
            {
                ClearAdditionalClassicMedia();
                return;
            }

            if (ClassicMediaChoice is not null &&
                string.Equals(ClassicMediaChoice.Key, value.Key, StringComparison.OrdinalIgnoreCase))
            {
                return;
            }

            SetAdditionalClassicMediaSelected(value.Key, true);
        }
    }

    public QuoteWorkflowStage WorkflowStage
    {
        get => _workflowStage;
        set
        {
            if (SetProperty(ref _workflowStage, value))
            {
                OnPropertyChanged(nameof(WorkflowTitle));
                OnPropertyChanged(nameof(WorkflowSubtitle));
            }
        }
    }
    public string WorkflowTitle => WorkflowStage switch
    {
        QuoteWorkflowStage.Review => "2. Review",
        QuoteWorkflowStage.PdfPreview => "2. Preview Quote PDF",
        QuoteWorkflowStage.SpecLinks => "2. Review Spec Files",
        _ => "2. Review"
    };
    public string WorkflowSubtitle => WorkflowStage switch
    {
        QuoteWorkflowStage.Review => "Review fields, selections, and fireplaces before previewing the quote.",
        QuoteWorkflowStage.PdfPreview => "Preview the generated quote PDF before reviewing spec links.",
        QuoteWorkflowStage.SpecLinks => "Review approved spec-file URLs before creating the Gmail draft.",
        _ => string.Empty
    };

    public ObservableCollection<SelectableFeatureOption> AllFeatureOptions { get; } = [];
    public ObservableCollection<SelectableFeatureOption> FilteredFeatureOptions { get; } = [];
    public ObservableCollection<SelectableMediaOption> ClassicMediaOptions { get; } = [];
    public ObservableCollection<SelectableMediaOption> FilteredClassicMediaOptions { get; } = [];
    public ObservableCollection<SelectableMediaOption> AdditionalClassicMediaOptions { get; } = [];
    public ObservableCollection<SelectableMediaOption> FilteredAdditionalClassicMediaOptions { get; } = [];
    public ObservableCollection<SelectableMediaOption> AllPremiumMediaOptions { get; } = [];
    public ObservableCollection<SelectableMediaOption> FilteredPremiumMediaOptions { get; } = [];
    public ObservableCollection<FeatureSelection> SelectedFeatures { get; } = [];
    public ObservableCollection<MediaSelection> SelectedPremiumMedia { get; } = [];
    public ObservableCollection<MediaSelection> SelectedAdditionalClassicMedia { get; } = [];
    public ObservableCollection<string> LeadTimePresets { get; } = [];
    public ObservableCollection<FireplaceQuoteDraft> Fireplaces { get; } = [];
    public ObservableCollection<QuoteStatusCard> StatusCards { get; } = [];
    public ObservableCollection<QuotePreviewRow> QuotePreviewRows { get; } = [];
    public ObservableCollection<SpecLinkDraft> SpecLinks { get; } = [];
    public ObservableCollection<string> FireplacePhotoPaths { get; } = [];

    public System.Collections.Generic.IReadOnlyList<string> FireplacePhotoFileNames
    {
        get
        {
            var names = new System.Collections.Generic.List<string>();

            foreach (var path in FireplacePhotoPaths)
            {
                if (string.IsNullOrWhiteSpace(path))
                    continue;

                var fileName = System.IO.Path.GetFileName(path);
                names.Add(string.IsNullOrWhiteSpace(fileName) ? path : fileName);
            }

            return names;
        }
    }
    public string FireplacePhotoSummary => FireplacePhotoPaths.Count == 0 ? "No fireplace photos selected."
                                           : FireplacePhotoPaths.Count == 1
                                               ? "1 fireplace photo selected."
                                               : $"{FireplacePhotoPaths.Count} fireplace photos selected.";
    public string FireplacePhotoDisplayText
    {
        get
        {
            if (FireplacePhotoPaths.Count == 0)
                return "No fireplace photos selected.";

            var names = FireplacePhotoFileNames;
            return names.Count == 0 ? FireplacePhotoSummary
                                    : $"{FireplacePhotoSummary}  " + string.Join("  •  ", names);
        }
    }
    public ObservableCollection<LastQuoteSnapshot> RecentQuoteHistory { get; } = [];

    private UrlVerificationFireplaceCard? _selectedUrlVerificationFireplace;

    public ObservableCollection<UrlVerificationFireplaceCard> UrlVerificationFireplaces { get; } = [];
    public ObservableCollection<UrlVerificationRowVm> SelectedUrlVerificationRows { get; } = [];

    public UrlVerificationFireplaceCard? SelectedUrlVerificationFireplace
    {
        get => _selectedUrlVerificationFireplace;
        set
        {
            if (SetProperty(ref _selectedUrlVerificationFireplace, value))
            {
                foreach (var card in UrlVerificationFireplaces)
                    card.IsSelected = ReferenceEquals(card, value);

                RefreshSelectedUrlVerificationRows();
                OnPropertyChanged(nameof(SelectedUrlVerificationSummary));
            }
        }
    }

    public string SelectedUrlVerificationSummary => SelectedUrlVerificationFireplace is null
                                                        ? "Select a fireplace to review its URLs."
                                                        : SelectedUrlVerificationFireplace.UrlHeading;

    public RelayCommand<UrlVerificationFireplaceCard> SelectUrlVerificationFireplaceCommand
    {
        get;
    }
    public RelayCommand AddManualUrlCommand
    {
        get;
    }
    public RelayCommand<UrlVerificationRowVm> RemoveSpecLinkCommand { get; }
    private bool CanEditSpecLinks => !CreateDraftCommand.IsRunning;
    private bool CanChangeSpecReview => CanEditSpecLinks && !HasUnsavedSpecLinkEdits;

    public string SelectedFeatureSummary =>
        SelectedFeatures.Count == 0 ? "None selected" : string.Join(", ", SelectedFeatures.Select(x => x.DisplayName));
    public string ClassicMediaSummary => ClassicMediaChoice?.DisplayName ?? "None selected";
    public string AdditionalClassicMediaSummary =>
        SelectedAdditionalClassicMedia.Count == 0
            ? "None selected"
            : string.Join(", ", SelectedAdditionalClassicMedia.Select(x => x.DisplayName));
    public string SelectedPremiumMediaSummary =>
        SelectedPremiumMedia.Count == 0 ? "None selected"
                                        : string.Join(", ", SelectedPremiumMedia.Select(x => x.DisplayName));
    public string ChargeableMediaSummary
    {
        get
        {
            var parts = SelectedPremiumMedia.Select(x => x.DisplayName).ToList();
            parts.AddRange(SelectedAdditionalClassicMedia.Select(x => $"Additional Classic: {x.DisplayName}"));
            return parts.Count == 0 ? "None selected" : string.Join(", ", parts);
        }
    }
    private static string PickerCount(int count) => count == 0 ? "None" : $"{count} selected";
    public string FeatureDropdownButtonText => PickerCount(SelectedFeatures.Count);
    public string ClassicMediaDropdownButtonText => ClassicMediaChoice?.DisplayName ?? "Choose one";
    public string AdditionalClassicMediaDropdownButtonText => PickerCount(SelectedAdditionalClassicMedia.Count);
    public string PremiumMediaDropdownButtonText => PickerCount(SelectedPremiumMedia.Count);
    public string CurrentFireplaceLeadTimePreview => $"Lead time for this fireplace: {LeadTime}";
    public string CurrentFireplaceHeading => IsFourSided ? "Four-Sided  \u00b7  RGB LEDs included"
                                                : DetectType(Model, Size) == FireplaceType.Traditional
                                                ? TraditionalFireplaceModel.IsBonfire(Model)
                                                      ? "Traditional Bonfire"
                                                      : "Traditional Summit"
                                                : HasSelectedStyle ? SelectedStyleName : "Choose a style or enter a model code";
    public string LeadTimeDropdownButtonText => string.IsNullOrWhiteSpace(LeadTime) ? "Select Lead Time" : LeadTime;
    public string FireplaceQuoteSummary =>
        Fireplaces.Count == 0 ? "No fireplaces added yet."
                              : string.Join("; ", Fireplaces.Select(
                                                x => $"{x.FireplaceLabel} (Qty {Math.Max(1, x.Quantity)}): {x.LeadTime}"));
    public bool IsEditingFireplace => _editingFireplace is not null;
    public string AddFireplaceButtonText => IsEditingFireplace ? "Save Changes" : "Add Fireplace";
    public string CurrentFireplaceLabel
    {
        get
        {
            var parts = new[] { FireplaceLocation, Model, string.IsNullOrWhiteSpace(Size) ? string.Empty : $"{Size}\"",
                                string.IsNullOrWhiteSpace(GlassHeight) ? string.Empty : $"{GlassHeight}\" glass" }
                            .Where(x => !string.IsNullOrWhiteSpace(x));
            var label = string.Join(" | ", parts);
            return string.IsNullOrWhiteSpace(label) ? "Current Fireplace" : label;
        }
    }

    public IAsyncRelayCommand AutoFillCommand
    {
        get;
    }
    public RelayCommand ClearCommand
    {
        get;
    }
    public RelayCommand RecallLastQuoteCommand
    {
        get;
    }
    public RelayCommand<object> RecallQuoteCommand
    {
        get;
    }
    public RelayCommand<FeatureSelection> RemoveFeatureCommand
    {
        get;
    }
    public RelayCommand<MediaSelection> RemovePremiumMediaCommand
    {
        get;
    }
    public RelayCommand<MediaSelection> RemoveAdditionalClassicMediaCommand
    {
        get;
    }
    public RelayCommand<SelectableFeatureOption> ToggleFeatureCommand
    {
        get;
    }
    public RelayCommand<SelectableMediaOption> TogglePremiumMediaCommand
    {
        get;
    }
    public RelayCommand<SelectableMediaOption> SelectClassicMediaCommand
    {
        get;
    }
    public RelayCommand<SelectableMediaOption> SelectAdditionalClassicMediaCommand
    {
        get;
    }
    public RelayCommand ClearClassicMediaCommand
    {
        get;
    }
    public RelayCommand ClearAdditionalClassicMediaCommand
    {
        get;
    }
    public RelayCommand ClearFeaturesCommand
    {
        get;
    }
    public RelayCommand ClearPremiumMediaCommand
    {
        get;
    }
    public RelayCommand ClearLeadTimeCommand
    {
        get;
    }
    public RelayCommand CloseFeatureDropdownCommand
    {
        get;
    }
    public RelayCommand CloseClassicMediaDropdownCommand
    {
        get;
    }
    public RelayCommand CloseAdditionalClassicMediaDropdownCommand
    {
        get;
    }
    public RelayCommand ClosePremiumMediaDropdownCommand
    {
        get;
    }
    public RelayCommand CloseLeadTimeDropdownCommand
    {
        get;
    }
    public RelayCommand<string> SelectLeadTimeCommand
    {
        get;
    }
    public RelayCommand AddFireplaceCommand
    {
        get;
    }
    public RelayCommand ClearCurrentFireplaceCommand
    {
        get;
    }
    public RelayCommand DecreaseFireplaceQuantityCommand
    {
        get;
    }
    public RelayCommand IncreaseFireplaceQuantityCommand
    {
        get;
    }
    public RelayCommand<FireplaceQuoteDraft> RemoveFireplaceCommand
    {
        get;
    }
    public RelayCommand<FireplaceQuoteDraft> EditFireplaceCommand
    {
        get;
    }
    public RelayCommand<FireplaceQuoteDraft> MoveFireplaceUpCommand
    {
        get;
    }
    public RelayCommand<FireplaceQuoteDraft> MoveFireplaceDownCommand
    {
        get;
    }
    public IAsyncRelayCommand NextToPreviewCommand
    {
        get;
    }
    public RelayCommand BackToReviewCommand
    {
        get;
    }
    public IAsyncRelayCommand NextToSpecLinksCommand
    {
        get;
    }
    public RelayCommand BackToPreviewCommand
    {
        get;
    }
    public IAsyncRelayCommand CreateDraftCommand
    {
        get;
    }
    public RelayCommand ChooseFireplacePhotoCommand
    {
        get;
    }
    public RelayCommand ClearFireplacePhotoCommand
    {
        get;
    }
    public RelayCommand OpenGeneratedPdfCommand
    {
        get;
    }

    public void ApplySettings(AppSettings settings)
    {
        ArgumentNullException.ThrowIfNull(settings);

        var quoteSnapshotChanged =
            !string.Equals(_settings.PricingFile, settings.PricingFile, StringComparison.OrdinalIgnoreCase) ||
            !string.Equals(_settings.SalesEmail, settings.SalesEmail, StringComparison.Ordinal) ||
            !string.Equals(_settings.SalesPhone, settings.SalesPhone, StringComparison.Ordinal) ||
            !string.Equals(_settings.Website, settings.Website, StringComparison.Ordinal);
        _settings.SalesEmail = settings.SalesEmail;
        _settings.SalesPhone = settings.SalesPhone;
        _settings.Website = settings.Website;
        _settings.HubSpotBcc = settings.HubSpotBcc;
        _settings.ConsultationUrl = settings.ConsultationUrl;
        _settings.PricingFile = settings.PricingFile;
        _settings.UseGmailSignature = settings.UseGmailSignature;
        _settings.CheckUpdatesOnStartup = settings.CheckUpdatesOnStartup;
        _settings.UpdateManifestUrl = settings.UpdateManifestUrl;
        _settings.GmailCredentialsPath = settings.GmailCredentialsPath;
        _settings.RecallQuoteHistoryLimit = settings.RecallQuoteHistoryLimit;
        _settings.LeadTimePresets = settings.LeadTimePresets.ToList();

        LeadTimePresets.Clear();
        foreach (var preset in _settings.LeadTimePresets.DefaultIfEmpty("3-5 Business Days"))
            LeadTimePresets.Add(preset);
        if (!LeadTimePresets.Contains("TBD"))
            LeadTimePresets.Add("TBD");

        while (RecentQuoteHistory.Count > RecallQuoteHistoryLimit)
            RecentQuoteHistory.RemoveAt(RecentQuoteHistory.Count - 1);

        SaveRecallHistory();
        if (quoteSnapshotChanged)
            InvalidatePricedSnapshot();
        OnPropertyChanged(nameof(LeadTimeDropdownButtonText));
        OnPropertyChanged(nameof(RecallQuoteHistoryLimit));
        OnPropertyChanged(nameof(ActivePriceBookLabel));
    }

    // Called only after a paste into an empty request box. Never replace a draft or
    // treat typing, restoring a quote or editing the original request as a new import.
    public async Task AutoFillNewPasteAsync()
    {
        if (!AutoFillCommand.CanExecute(null) || WorkflowStage != QuoteWorkflowStage.Review ||
            string.IsNullOrWhiteSpace(RawRequest) || FireplaceQuantity != 1 ||
            LeadTime != "3-5 Business Days" || !string.IsNullOrWhiteSpace(CustomLeadTime) ||
            HasUnfinishedQuoteContent(CaptureUnfinishedQuoteState(), includeRequest: false))
            return;
        // Multiple model lines may have separate option lists. Keep them visible for review.
        if (Regex.Count(RawRequest, @"(?im)^[ \t]*(?:fireplace[ \t]+)?(?:model|style)[ \t]*:") > 1)
        {
            RequestHint = StatusMessage = "Multiple fireplaces found. Review one request at a time before using Auto-fill.";
            return;
        }
        var parsed = _parser.Parse(RawRequest);
        if (string.IsNullOrWhiteSpace(parsed.Model) || FireplaceModelClassifier.PricingIssue(parsed.Model).Length > 0)
        {
            RequestHint = "No supported fireplace recognized. Check the request or choose a style below.";
            return;
        }
        await FillRequestAsync(parsed);
        if (!HasCompleteSelection)
        {
            IsRequestCollapsed = false;
            if (ModelPricingIssue.Length == 0)
                ValidatePickerSelection(true);
            RequestHint = StatusMessage = ModelPricingIssue;
        }
    }

    private async Task AutoFillAsync()
    {
        if (string.IsNullOrWhiteSpace(RawRequest))
        {
            IsRequestCollapsed = false;
            return;
        }
        await FillRequestAsync(_parser.Parse(RawRequest));
    }

    private async Task FillRequestAsync(QuoteRequest parsed)
    {
        ValidatePickerSelection(false);
        FireplaceQuantity = 1;
        DiscountPercentText = string.Empty;
        ProjectName = parsed.ProjectName;
        ClientName = parsed.ClientName;
        Email = EmailAddressNormalizer.NormalizeSingleOrEmpty(parsed.Email);
        Phone = parsed.Phone;
        Postal = await ResolveProjectAddressForQuoteAsync(parsed.Postal, RawRequest);
        InstallDate = parsed.InstallDate;

        if (IsDiscontinuedCommercialModel(parsed.Model))
        {
            IsRequestCollapsed = false;
            Model = Size = GlassHeight = FireplaceLocation = string.Empty;
            LeadTime = "3-5 Business Days";
            ClearFeatureSelections();
            ClearPremiumMediaSelections();
            ClearAdditionalClassicMedia();
            ClassicMediaChoice = null;
            ResetStylePicker();
            StatusMessage = "Commercial fireplace models are discontinued and cannot be quoted.";
            UpdateStatusCards();
            return;
        }

        if (FireplaceModelClassifier.TryDecodeFourSided(parsed.Model, out var skuWidth, out var skuHeight))
        {
            // Never let the editor discard contradictory specifications by decoding a SKU a second time.
            Model = "Four-Sided";
            Size = skuWidth.Length > 0 && skuWidth != parsed.Size ? string.Empty : parsed.Size;
            GlassHeight = skuHeight.Length > 0 && skuHeight != parsed.GlassHeight ? string.Empty : parsed.GlassHeight;
        }
        else
        {
            // Give an explicit model priority over codes mentioned elsewhere in forwarded mail.
            Model = string.IsNullOrWhiteSpace(parsed.Model)
                ? ExtractIndoorOutdoorSeeThroughModelCode(RawRequest)
                : IsIndoorOutdoorSeeThroughModelCode(parsed.Model)
                    ? FirstNonBlank(ExtractIndoorOutdoorSeeThroughModelCode(parsed.Model), parsed.Model)
                    : parsed.Model;
            Size = parsed.Size;
            GlassHeight = FirstNonBlank(NormalizeGlassHeightAlias(parsed.GlassHeight),
                ExtractGlassHeightFromModelCode(parsed.Model), ExtractGlassHeightFromModelCode(RawRequest));
        }
        ApplyPassageDefaultsForModel(Model);
        FireplaceLocation = parsed.FireplaceLocation;
        LeadTime = "3-5 Business Days";
        var type = DetectType(Model, Size);
        RefreshSelectionOptions(preserveSelected: false, forceType: type);
        ClearFeatureSelections();
        var selectionModel = IsFourSided && ConfigurationIssue(Model, Size, GlassHeight).Length == 0
            ? CanonicalModelForQuote(Model, type, Size, GlassHeight) : Model;
        foreach (var feature in _featureSelectionService.DetectFromText(RawRequest, type, selectionModel))
            SetFeatureSelected(feature.Key, true);
        ClearPremiumMediaSelections();
        ClassicMediaChoice = null;
        foreach (var media in _mediaSelectionService.DetectFromText(RawRequest, type, selectionModel))
        {
            if (media.IsPremium)
                SetPremiumMediaSelected(media.Key, true);
            else if (ClassicMediaChoice is null)
                ClassicMediaChoice = ClassicMediaOptions.FirstOrDefault(x => x.Key == media.Key);
        }
        var selectionCount = SelectedFeatures.Count + SelectedPremiumMedia.Count + (ClassicMediaChoice is null ? 0 : 1);
        IsRequestCollapsed = !IsRequestSideBySide && ModelPricingIssue.Length == 0 &&
                             (!string.IsNullOrWhiteSpace(Model) || !string.IsNullOrWhiteSpace(ProjectName) ||
                              !string.IsNullOrWhiteSpace(ClientName) || !string.IsNullOrWhiteSpace(Email));
        IsStylePickerOpen = !HasSelectedStyle;
        StatusMessage = ModelPricingIssue is { Length: > 0 } issue ? issue
                        : selectionCount == 0 ? "Auto-fill complete. Manual selections remain available."
                                            : $"Auto-fill complete. Auto-selected {selectionCount} selection(s).";
        UpdateStatusCards();
    }

    private static Task<string> ResolveProjectAddressForQuoteAsync(string? parsedValue, string? rawRequest)
    {
        var value = FirstNonBlank(parsedValue, ExtractLabeledProjectAddress(rawRequest), ExtractLooseUsZip(rawRequest));

        value = (value ?? string.Empty).Trim();

        if (string.IsNullOrWhiteSpace(value))
            return Task.FromResult(string.Empty);

        // Full address already pasted. Keep it.
        if (!LooksLikeOnlyUsZip(value))
            return Task.FromResult(value);

        var zip = ExtractLooseUsZip(value);

        if (string.IsNullOrWhiteSpace(zip))
            return Task.FromResult(value);

        // Keep postal data local. A ZIP-only address remains a ZIP until the user supplies a full address.
        return Task.FromResult(zip);
    }

    private static string ExtractLabeledProjectAddress(string? rawRequest)
    {
        var text = rawRequest ?? string.Empty;

        foreach (var line in text.Split(new[] { "\r\n", "\n", "\r" }, StringSplitOptions.None))
        {
            var match = Regex.Match(line,
                                    @"^\s*(?:project\s+address|address|site\s+address|job\s+site|jobsite|postal\s+" +
                                        @"code|postal|zip(?:\s+code)?)\s*[:\-]\s*(.+?)\s*$",
                                    RegexOptions.IgnoreCase);

            if (match.Success)
                return match.Groups[1].Value.Trim();
        }

        return string.Empty;
    }

    private static string ExtractLooseUsZip(string? value)
    {
        var match = Regex.Match(value ?? string.Empty, @"\b\d{5}(?:-\d{4})?\b");
        return match.Success ? match.Value : string.Empty;
    }

    private static bool LooksLikeOnlyUsZip(string? value)
    {
        return Regex.IsMatch((value ?? string.Empty).Trim(), @"^\d{5}(?:-\d{4})?$");
    }

    private bool _isRequestSideBySide;
    public bool IsRequestSideBySide
    {
        get => _isRequestSideBySide;
        set => SetProperty(ref _isRequestSideBySide, value);
    }

    private bool _isRequestCollapsed;
    public bool IsRequestCollapsed
    {
        get => _isRequestCollapsed;
        set
        {
            if (SetProperty(ref _isRequestCollapsed, value) && value)
                IsRequestSideBySide = false;
        }
    }

    private void Clear()
    {
        ValidatePickerSelection(false);
        IsRequestCollapsed = false;
        IsRequestSideBySide = false;
        RequestHint = string.Empty;
        ResetStylePicker();
        SetRecallBaseline(null);
        _useCompletedQuoteForMessages = false;
        EndFireplaceEdit();
        RawRequest = ProjectName = ClientName = Email = Phone = Postal = InstallDate = Model = Size = GlassHeight =
            FireplaceLocation = string.Empty;
        FireplaceQuantity = 1;
        DiscountPercentText = DiscountTerms = string.Empty;
        LeadTime = "3-5 Business Days";
        Fireplaces.Clear();
        ClearFeatureSelections();
        ClearPremiumMediaSelections();
        ClearAdditionalClassicMedia();
        ClassicMediaChoice = null;
        FeatureSearch = ClassicMediaSearch = AdditionalClassicMediaSearch = PremiumMediaSearch = CustomLeadTime =
            string.Empty;
        IsFeatureDropdownOpen = IsClassicMediaDropdownOpen = IsAdditionalClassicMediaDropdownOpen =
            IsPremiumMediaDropdownOpen = IsLeadTimeDropdownOpen = false;
        QuotePreviewRows.Clear();
        ResetSpecLinkReview();
        FireplacePhotoPaths.Clear();
        WorkflowStage = QuoteWorkflowStage.Review;
        GeneratedPdfPath = string.Empty;
        _lastRequest = null;
        _lastPricedQuote = null;
        NotifyFireplaceContextChanged();
        OnPropertyChanged(nameof(FireplaceQuoteSummary));
        StatusMessage = "Ready. Choose a style or paste a quote request.";
        UpdateStatusCards();
        FireplacePhotoPaths.Clear();
        ManualPhotoAttachmentPath = string.Empty;
        ManualUrlToolName = ManualUrlValue = string.Empty;
        SpecLinkValidationMessage = string.Empty;
        ClearUnfinishedQuote();
    }

    private async Task NextToPreviewAsync()
    {
        if (!CanContinueQuoteWorkflow())
            return;
        try
        {
            PreviewProblem = string.Empty;
            StatusMessage = "Pricing quote and generating PDF...";
            ApplySettings(await _settingsService.LoadAsync());
            if (!CanContinueQuoteWorkflow())
                return;
            var quoteRevision = _quoteRevision;
            var request = BuildQuoteRequest();
            if (request.Fireplaces.Count == 0 && string.IsNullOrWhiteSpace(request.Model))
            {
                StatusMessage = "Add at least one fireplace before previewing.";
                return;
            }

            if (RequestContainsDiscontinuedCommercialModel(request))
            {
                StatusMessage = "Commercial fireplace models are discontinued and cannot be quoted.";
                return;
            }

            var pricingPath = PricingCatalog.Resolve(_settings.PricingFile);
            var priced = await _priceBookService.BuildPricedQuoteAsync(request, pricingPath);
            if (QuoteChangedDuringPreview(quoteRevision))
                return;
            if (!priced.Success)
            {
                _lastRequest = null;
                _lastPricedQuote = null;
                GeneratedPdfPath = string.Empty;
                QuotePreviewRows.Clear();
                WorkflowStage = QuoteWorkflowStage.Review;
                StatusMessage = string.IsNullOrWhiteSpace(priced.Message)
                                    ? "Quote preview was blocked because one or more selected items could not be priced."
                                    : priced.Message;
                PreviewProblem = StatusMessage.Trim();
                return;
            }

            priced.PriceBookLabel = PricingCatalog.Label(pricingPath);
            request.Tag = priced;
            var pdfPath = CreateFreshQuotePdfPath(request, priced);
            await _quotePdfService.BuildQuotePdfAsync(request, pdfPath);
            if (QuoteChangedDuringPreview(quoteRevision))
                return;
            _lastRequest = request;
            _lastPricedQuote = priced;
            _lastPricedWorkbookPath = pricingPath;
            GeneratedPdfPath = string.Empty;
            GeneratedPdfPath = pdfPath;
            BuildQuotePreviewRows(priced);
            CompareRecalledPrices(request, priced);
            WorkflowStage = QuoteWorkflowStage.PdfPreview;
            StatusMessage =
                priced.Success ? $"PDF preview ready for {priced.TotalFireplaceQuantity} fireplace(s)." : priced.Message;
        }
        catch (Exception ex)
        {
            StatusMessage = "Preview failed: " + SafeForUser(ex.Message);
            PreviewProblem = StatusMessage;
        }
    }

    private async Task NextToSpecLinksAsync()
    {
        if (_specLinksReviewed)
        {
            WorkflowStage = QuoteWorkflowStage.SpecLinks;
            StatusMessage = $"Spec link review ready with {SpecLinks.Count} URL(s).";
            return;
        }

        var reviewGeneration = _specLinkReviewGeneration;
        try
        {
            var request = _lastRequest ?? BuildQuoteRequest();
            var settings = await _settingsService.LoadAsync();
            var pricingPath = PricingCatalog.Resolve(settings.PricingFile);
            var links = await _priceBookService.ResolveResourceLinksAsync(request, pricingPath);
            var unavailable = _framingGuides is null ? 0 : await _framingGuides.RemoveUnavailableAsync(links);
            // Clear, recall, or a changed fireplace can invalidate the request while lookup awaits.
            // An old response must never repopulate the new quote or its autosaved recovery state.
            if (reviewGeneration != _specLinkReviewGeneration)
                return;
            ResetSpecLinkReview();
            reviewGeneration = _specLinkReviewGeneration;

            for (var setIndex = 0; setIndex < links.Count; setIndex++)
            {
                var set = links[setIndex];
                var groupId = $"{setIndex + 1:D3}:{FirstNonBlank(set.ModelNumber, "Fireplace")}";
                _specLinkGroupMetadata.Add(new SpecLinkDraft
                {
                    FireplaceGroupId = groupId,
                    FireplaceCode = set.ModelNumber,
                    FireplaceLocation = set.FireplaceLocation
                });

                foreach (var link in set.Links)
                {
                    SpecLinks.Add(
                        new SpecLinkDraft
                        {
                            FireplaceGroupId = groupId,
                            FireplaceCode = set.ModelNumber,
                            FireplaceLocation = set.FireplaceLocation,
                            Label = link.Key,
                            Url = link.Value,
                            Status = set.Sources.TryGetValue(link.Key, out var s) ? s : "specific"
                        });
                }
            }
            _specLinksReviewed = true;
            RefreshUrlVerificationCards();
            WorkflowStage = QuoteWorkflowStage.SpecLinks;
            StatusMessage = unavailable > 0
                ? "Unavailable Four-Sided framing guides were left out. The other links are ready to review."
                : $"Spec link review ready with {SpecLinks.Count} URL(s).";
        }
        catch (Exception ex)
        {
            if (reviewGeneration != _specLinkReviewGeneration)
                return;
            StatusMessage = "Spec link lookup failed: " + SafeForUser(ex.Message);
        }
    }
    private async Task CreateDraftAsync()
    {
        if (!CanContinueQuoteWorkflow())
            return;
        if (HasUnsavedSpecLinkEdits)
        {
            StatusMessage = "Save or cancel the link being edited before creating the draft.";
            return;
        }
        var stageBeforeDraft = WorkflowStage;
        var modelSummary =
            string.Join(", ", (_lastRequest?.Fireplaces.Count > 0
                                   ? _lastRequest.Fireplaces.Select(x => FirstNonBlank(x.Model, x.Size, "Unknown"))
                                   : Fireplaces.Select(x => FirstNonBlank(x.Model, x.Size, "Unknown"))));

        try
        {
            if (!EmailAddressNormalizer.TryNormalizeSingle(Email, out var normalizedRecipient))
            {
                WorkflowStage = stageBeforeDraft;
                StatusMessage = "Enter one valid customer email address before creating the Gmail draft.";
                _logger.Warning(
                    $"Gmail draft stopped before PDF or API work. Recipient invalid. Models={modelSummary}.");
                return;
            }

            if (!string.Equals(Email, normalizedRecipient, StringComparison.Ordinal))
                Email = normalizedRecipient;

            StatusMessage = "Preparing current quote for Gmail draft...";
            _logger.Info(
                $"Gmail draft started. Stage={stageBeforeDraft}; Models={modelSummary}; Fireplaces={Fireplaces.Count}.");

            // Do not force the UI back through PDF Preview when a current PDF already exists.
            // Regenerate only when the current quote has no usable PDF snapshot.
            if (_lastRequest is null || _lastPricedQuote is null || string.IsNullOrWhiteSpace(GeneratedPdfPath) ||
                !File.Exists(GeneratedPdfPath))
            {
                _logger.Info("No usable current PDF snapshot. Regenerating quote before Gmail draft.");
                await NextToPreviewAsync();
            }

            if (_lastRequest is null || _lastPricedQuote is null || string.IsNullOrWhiteSpace(GeneratedPdfPath))
            {
                WorkflowStage = stageBeforeDraft;
                StatusMessage = "Gmail draft was not created because the quote PDF could not be generated.";
                _logger.Warning(
                    $"Gmail draft stopped before API call. Missing request, priced quote, or PDF. Models={modelSummary}.");
                return;
            }

            if (!_lastPricedQuote.Success)
            {
                WorkflowStage = stageBeforeDraft;
                StatusMessage = string.IsNullOrWhiteSpace(_lastPricedQuote.Message)
                                    ? "Gmail draft was blocked because one or more selected items could not be priced."
                                    : _lastPricedQuote.Message;
                _logger.Warning($"Gmail draft blocked by incomplete pricing. Models={modelSummary}.");
                return;
            }

            if (!File.Exists(GeneratedPdfPath))
            {
                WorkflowStage = stageBeforeDraft;
                StatusMessage = "Gmail draft was not created because the generated quote PDF could not be found.";
                _logger.Warning($"Gmail draft stopped before API call. PDF missing. Models={modelSummary}.");
                return;
            }

            var pdfInfo = new FileInfo(GeneratedPdfPath);
            _logger.Info($"Draft PDF ready. Bytes={pdfInfo.Length}; Models={modelSummary}.");

            // Refresh the draft snapshot from the visible, normalized email field.
            // This prevents stale or copied hidden characters from reaching the MIME To header.
            _lastRequest.Email = normalizedRecipient;

            var quoteRevision = _quoteRevision;
            if (!_specLinksReviewed)
            {
                StatusMessage = "Preparing approved spec links for the Gmail draft...";
                _logger.Info($"Resolving spec links. Models={modelSummary}.");
                await NextToSpecLinksAsync();
            }

            var currentSettings = await _settingsService.LoadAsync();
            if (QuoteChangedDuringPreview(quoteRevision) || !CanContinueQuoteWorkflow())
                return;

            var activeWorkbook = PricingCatalog.Resolve(currentSettings.PricingFile);
            if (!string.Equals(_lastPricedWorkbookPath, activeWorkbook, StringComparison.OrdinalIgnoreCase))
            {
                // Preserve reviewed URL edits, but never attach a preview made under the previous price book.
                _lastRequest = null;
                _lastPricedQuote = null;
                GeneratedPdfPath = string.Empty;
                WorkflowStage = QuoteWorkflowStage.Review;
                await NextToPreviewAsync();
                if (_lastPricedQuote?.Success == true)
                    StatusMessage = "The active price book changed. Review the updated PDF before creating the draft.";
                return;
            }

            IReadOnlyList<ResourceLinkSet> resourceSets =
                _specLinksReviewed ? BuildResourceSetsFromEditableSpecLinks() : _lastPricedQuote.ResourceLinks;

            StatusMessage = "Creating Gmail draft...";
            var attachments = ResolveSelectedPhotoAttachments();
            var result = await _draftWorkflowService.ExecuteAsync(
                new DraftWorkflowInput(_lastRequest, _lastPricedQuote, resourceSets, GeneratedPdfPath, attachments,
                                       currentSettings, modelSummary));

            if (result.Success)
            {
                var completedProject = FirstNonBlank(ProjectName, ClientName, _lastRequest.ProjectName,
                                                     _lastRequest.ClientName, "Last quote");
                _logger.Info(
                    $"Gmail draft created successfully. DraftIdPresent={!string.IsNullOrWhiteSpace(result.DraftId)}; BrowserOpened={result.OpenedGmail}; Models={modelSummary}.");

                CaptureLastQuoteForRecall();
                DeleteGeneratedPdfAfterSuccessfulDraft();
                ClearQuoteAfterSuccessfulEmail();

                GmailStatusText = "Gmail: Connected";
                StatusMessage =
                    $"Gmail draft created for {completedProject}. Quote cleared for the next request. Use Recall Last Quote if you need it again.";
            }
            else
            {
                WorkflowStage = stageBeforeDraft;
                _logger.Warning($"Gmail draft API returned failure. Message={result.Message}; Models={modelSummary}.");
                StatusMessage = result.Message;
            }
        }
        catch (Exception ex)
        {
            WorkflowStage = stageBeforeDraft;
            _logger.Error(ex, $"Gmail draft failed. Models={modelSummary}; StageBeforeDraft={stageBeforeDraft}.");
            StatusMessage = "Gmail draft failed: " + SafeForUser(ex.Message);
        }
    }
    private List<string> ResolveSelectedPhotoAttachments()
    {
        var attachments = new List<string>();

        if (IsSupportedManualPhotoAttachment(ManualPhotoAttachmentPath))
            attachments.Add(ManualPhotoAttachmentPath);

        foreach (var selectedPhotoPath in FireplacePhotoPaths)
        {
            if (!IsSupportedManualPhotoAttachment(selectedPhotoPath))
                continue;

            if (!attachments.Any(existing =>
                                     string.Equals(existing, selectedPhotoPath, StringComparison.OrdinalIgnoreCase)))
            {
                attachments.Add(selectedPhotoPath);
            }
        }

        return attachments;
    }

    private void ChooseFireplacePhoto()
    {
        if (!CanEditSpecLinks)
            return;

        var dialog = new Microsoft.Win32.OpenFileDialog
        {
            Title = "Select Fireplace Photos",
            Filter =
                "Image files (*.jpg;*.jpeg;*.png;*.webp;*.bmp)|*.jpg;*.jpeg;*.png;*.webp;*.bmp|All files (*.*)|*.*",
            Multiselect = true
        };

        if (dialog.ShowDialog() != true)
            return;

        var added = 0;

        foreach (var path in dialog.FileNames ?? Array.Empty<string>())
        {
            if (string.IsNullOrWhiteSpace(path) || !System.IO.File.Exists(path))
                continue;

            if (FireplacePhotoPaths.Any(existing => string.Equals(existing, path, StringComparison.OrdinalIgnoreCase)))
                continue;

            FireplacePhotoPaths.Add(path);
            added++;
        }

        // Clear the old single-photo slot so the URL page never shows stale "Photo selected:" text.
        ManualPhotoAttachmentPath = string.Empty;

        OnPropertyChanged(nameof(FireplacePhotoSummary));
        OnPropertyChanged(nameof(FireplacePhotoFileNames));
        OnPropertyChanged(nameof(FireplacePhotoDisplayText));

        if (added == 0)
        {
            StatusMessage = FireplacePhotoPaths.Count == 0
                                ? "No fireplace photos selected."
                                : $"{FireplacePhotoPaths.Count} fireplace photo(s) already selected.";
            return;
        }

        StatusMessage = FireplacePhotoPaths.Count == 1
                            ? "1 fireplace photo selected for the Gmail draft."
                            : $"{FireplacePhotoPaths.Count} fireplace photos selected for the Gmail draft.";
    }

    private void ClearFireplacePhoto()
    {
        if (!CanEditSpecLinks)
            return;

        var hadPhotos = FireplacePhotoPaths.Count > 0 || !string.IsNullOrWhiteSpace(ManualPhotoAttachmentPath);

        FireplacePhotoPaths.Clear();
        ManualPhotoAttachmentPath = string.Empty;

        OnPropertyChanged(nameof(FireplacePhotoSummary));
        OnPropertyChanged(nameof(FireplacePhotoFileNames));
        OnPropertyChanged(nameof(FireplacePhotoDisplayText));

        StatusMessage = hadPhotos ? "Cleared fireplace photo attachments." : "No fireplace photos were selected.";
    }
    private static bool IsFf25EhModelText(string? value)
    {
        var compact = Regex.Replace(value ?? string.Empty, @"[^A-Za-z0-9]+", string.Empty).ToUpperInvariant();
        return compact.Contains("FF25EH") || compact.Contains("FF25EXTRAHIGH");
    }

    private static bool IsSupportedManualPhotoAttachment(string path)
    {
        if (string.IsNullOrWhiteSpace(path) || !File.Exists(path))
            return false;

        var extension = Path.GetExtension(path).ToLowerInvariant();
        return extension is ".jpg" or ".jpeg" or ".png" or ".webp";
    }

    private IReadOnlyList<ResourceLinkSet> BuildResourceSetsFromEditableSpecLinks()
    {
        return _specLinkGroupMetadata.Concat(SpecLinks)
            .GroupBy(
                x => FirstNonBlank(x.FireplaceGroupId, x.FireplaceCode),
                StringComparer.OrdinalIgnoreCase)
            .Select(group =>
                    {
                        var modelNumber = group.Select(x => x.FireplaceCode)
                                               .FirstOrDefault(value => !string.IsNullOrWhiteSpace(value)) ??
                                          group.Key;
                        var fireplaceLocation = group.Select(x => x.FireplaceLocation)
                                                     .FirstOrDefault(value => !string.IsNullOrWhiteSpace(value)) ??
                                                  string.Empty;
                        var set = new ResourceLinkSet
                        {
                            ModelNumber = modelNumber,
                            FireplaceLocation = fireplaceLocation
                        };

                        foreach (var item in group)
                        {
                            if (_specLinkGroupMetadata.Contains(item))
                                continue;

                            set.Links[item.Label] = item.Url;
                            set.Sources[item.Label] = item.Status;
                        }

                        return set;
                    })
            .ToList();
    }

    private void OpenGeneratedPdf()
    {
        try
        {
            if (File.Exists(GeneratedPdfPath))
                Process.Start(new ProcessStartInfo(GeneratedPdfPath) { UseShellExecute = true });
        }
        catch (Exception ex)
        {
            StatusMessage = "Could not open PDF: " + SafeForUser(ex.Message);
        }
    }

    private void SelectUrlVerificationFireplace(UrlVerificationFireplaceCard? card)
    {
        if (card is null || !TryChangeSpecReview())
            return;

        SelectedUrlVerificationFireplace = card;
    }

    private void ResetSpecLinkReview()
    {
        _specLinkReviewGeneration++;
        _specLinksReviewed = false;
        _specLinkGroupMetadata.Clear();
        SpecLinks.Clear();
    }

    private void RemoveSpecLink(UrlVerificationRowVm? row)
    {
        if (!TryChangeSpecReview() || row?.SourceLink is not { } link || !SpecLinks.Remove(link))
            return;

        StatusMessage = $"Removed URL '{link.Label}' from {link.FireplaceCode}.";
    }
    private List<List<object>> BuildUrlVerificationRowGroups(List<object> rows)
    {
        var instanceGroups =
            rows.Select((row, index) => new
            {
                Row = row,
                Index = index,
                GroupId = GetUrlVerificationExplicitGroupId(row)
            })
                .Where(item => !string.IsNullOrWhiteSpace(item.GroupId))
                .GroupBy(item => item.GroupId!, StringComparer.OrdinalIgnoreCase)
                .OrderBy(group => group.Min(item => item.Index))
                .Select(group => group.OrderBy(item => item.Index).Select(item => item.Row).ToList())
                .ToList();

        if (instanceGroups.Count > 0)
            return instanceGroups;

        var explicitCodeGroups =
            rows.Select((row, index) => new
            {
                Row = row,
                Index = index,
                Code = NormalizeUrlVerificationExplicitGroupCode(
                        GetUrlVerificationExplicitFireplaceCode(row))
            })
                .Where(item => !string.IsNullOrWhiteSpace(item.Code))
                .GroupBy(item => item.Code!, StringComparer.OrdinalIgnoreCase)
                .OrderBy(group => group.Min(item => item.Index))
                .Select(group => group.OrderBy(item => item.Index).Select(item => item.Row).ToList())
                .ToList();

        if (explicitCodeGroups.Count > 0)
            return explicitCodeGroups;

        var parsedGroups =
            rows.Select((row, index) => new
            {
                Row = row,
                Index = index,
                Code = TryParseUrlVerificationModelCode(row)
            })
                .Where(item => !string.IsNullOrWhiteSpace(item.Code))
                .GroupBy(item => item.Code!, StringComparer.OrdinalIgnoreCase)
                .OrderBy(group => group.Min(item => item.Index))
                .Select(group => group.OrderBy(item => item.Index).Select(item => item.Row).ToList())
                .ToList();

        if (parsedGroups.Count > 0)
            return parsedGroups;

        if (rows.Count == 0)
            return [];

        return [rows];
    }

    private static string? GetUrlVerificationExplicitGroupId(object row)
    {
        return GetObjectStringValue(row, "FireplaceGroupId", "ResourceSetId", "GroupId", "InstanceId");
    }

    private static string? GetUrlVerificationExplicitFireplaceCode(object row)
    {
        return GetObjectStringValue(row, "FireplaceCode", "ModelCode", "ModelNumber", "Model", "FireplaceModel",
                                    "Fireplace", "FireplaceLabel", "Code", "Unit", "Sku", "SKU");
    }

    private static string? NormalizeUrlVerificationExplicitGroupCode(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
            return null;

        var parsed = TryParseUrlVerificationModelCode(value);

        return string.IsNullOrWhiteSpace(parsed) ? value.Trim() : parsed;
    }

    private string ResolveUrlVerificationModelCode(List<object> rows, int index)
    {
        var explicitCode = rows.Select(row => GetObjectStringValue(row, "FireplaceCode", "ModelCode", "ModelNumber",
                                                                   "Model", "FireplaceModel", "Fireplace",
                                                                   "FireplaceLabel", "Code", "Unit", "Sku", "SKU"))
                               .FirstOrDefault(value => !string.IsNullOrWhiteSpace(value));

        if (!string.IsNullOrWhiteSpace(explicitCode))
            return NormalizeUrlVerificationModelCode(explicitCode!);

        var parsedCode =
            rows.Select(TryParseUrlVerificationModelCode).FirstOrDefault(value => !string.IsNullOrWhiteSpace(value));

        if (!string.IsNullOrWhiteSpace(parsedCode))
            return parsedCode!;

        return $"Fireplace {index}";
    }
    private static string ResolveUrlVerificationFireplaceLocation(IEnumerable<object> rows)
    {
        return rows.Select(row => GetObjectStringValue(row, "FireplaceLocation", "Location", "Room", "Area"))
                   .FirstOrDefault(value => !string.IsNullOrWhiteSpace(value))?
                   .Trim() ?? string.Empty;
    }
    private void AddManualUrl()
    {
        if (!TryChangeSpecReview())
            return;

        if (SelectedUrlVerificationFireplace is null)
        {
            StatusMessage = "Select a fireplace card before adding a manual URL.";
            return;
        }

        var toolName = (ManualUrlToolName ?? string.Empty).Trim();
        var url = (ManualUrlValue ?? string.Empty).Trim();

        var fireplaceCode = FirstNonBlank(SelectedUrlVerificationFireplace.ModelCode, "Manual");
        var fireplaceGroupId =
            FirstNonBlank(SelectedUrlVerificationFireplace.GroupId, $"manual:{SelectedUrlVerificationFireplace.Index}");
        if (!TryValidateSpecLink(toolName, url, fireplaceGroupId, null, out toolName,
                                 out var trustedUrl, out var error))
        {
            SpecLinkValidationMessage = error;
            StatusMessage = error;
            return;
        }
        SpecLinkValidationMessage = string.Empty;
        var draft = new SpecLinkDraft
        {
            FireplaceGroupId = fireplaceGroupId,
            FireplaceCode = fireplaceCode,
            FireplaceLocation = SelectedUrlVerificationFireplace.FireplaceLocation,
            Label = toolName,
            Url = trustedUrl,
            Status = "manual"
        };

        var insertIndex = -1;
        for (var i = 0; i < SpecLinks.Count; i++)
        {
            if (string.Equals(SpecLinks[i].FireplaceGroupId, fireplaceGroupId, StringComparison.OrdinalIgnoreCase))
                insertIndex = i;
        }

        if (insertIndex >= 0 && insertIndex + 1 <= SpecLinks.Count)
            SpecLinks.Insert(insertIndex + 1, draft);
        else
            SpecLinks.Add(draft);

        ManualUrlToolName = string.Empty;
        ManualUrlValue = string.Empty;

        StatusMessage = $"Added manual URL '{toolName}' to {fireplaceCode}.";
    }

    private void RefreshUrlVerificationCards()
    {
        var rows = _specLinkGroupMetadata.Cast<object>().Concat(SpecLinks).ToList();
        var previousIndex = SelectedUrlVerificationFireplace?.Index ?? 1;
        var previousGroupId = SelectedUrlVerificationFireplace?.GroupId;

        UrlVerificationFireplaces.Clear();
        SelectedUrlVerificationRows.Clear();

        if (rows.Count == 0)
        {
            SelectedUrlVerificationFireplace = null;
            OnPropertyChanged(nameof(SelectedUrlVerificationSummary));
            NotifySpecEditState();
            return;
        }

        var groups = BuildUrlVerificationRowGroups(rows);

        for (var i = 0; i < groups.Count; i++)
        {
            var groupRows = groups[i];
            var linkRows = groupRows.Where(row => row is not SpecLinkDraft link ||
                                                  !_specLinkGroupMetadata.Contains(link)).ToList();
            var modelCode = ResolveUrlVerificationModelCode(groupRows, i + 1);
            var styleKey = ResolveUrlVerificationStyleKey(modelCode, groupRows);
            var isValid = linkRows.All(IsUrlVerificationRowValid);
            var fireplaceLocation = ResolveUrlVerificationFireplaceLocation(groupRows);
            var urlHeading = BuildUrlVerificationHeading(modelCode, styleKey, groupRows);

            UrlVerificationFireplaces.Add(new UrlVerificationFireplaceCard
            {
                Index = i + 1,
                GroupId = groupRows.Select(GetUrlVerificationExplicitGroupId)
                                   .FirstOrDefault(value => !string.IsNullOrWhiteSpace(value)) ??
                          $"legacy:{i + 1:D3}:{modelCode}",
                ModelCode = modelCode,
                FireplaceLocation = fireplaceLocation,
                StyleKey = styleKey,
                StyleLabel = ResolveUrlVerificationStyleLabel(styleKey, modelCode, groupRows),
                UrlHeading = string.IsNullOrWhiteSpace(fireplaceLocation)
                                 ? urlHeading
                                 : $"{fireplaceLocation} — {urlHeading}",
                ImagePath = IsFf25EhModelText(modelCode) ? "pack://application:,,,/Assets/UrlStyleCards/FF25EH.png"
                            : string.Equals(styleKey, "TR", StringComparison.OrdinalIgnoreCase)
                                ? "pack://application:,,,/Assets/UrlStyleCards/TR.png"
                            : string.Equals(styleKey, "PASS", StringComparison.OrdinalIgnoreCase)
                                ? "pack://application:,,,/Assets/UrlStyleCards/PASS.png"
                                : $"pack://application:,,,/Assets/UrlStyleCards/{styleKey}.png",
                IsValid = isValid,
                StatusText = linkRows.Count == 0 ? "No URLs" : isValid ? "Approved" : "Needs Attention",
                StatusGlyph = linkRows.Count == 0 ? "—" : isValid ? "✓" : "✕",
                Rows = linkRows
            });
        }

        SelectedUrlVerificationFireplace =
            UrlVerificationFireplaces.FirstOrDefault(card =>
                string.Equals(card.GroupId, previousGroupId, StringComparison.OrdinalIgnoreCase)) ??
            UrlVerificationFireplaces.FirstOrDefault(card => card.Index == previousIndex) ??
            UrlVerificationFireplaces.FirstOrDefault();

        RefreshSelectedUrlVerificationRows();
    }
    private void RefreshSelectedUrlVerificationRows()
    {
        SelectedUrlVerificationRows.Clear();

        if (SelectedUrlVerificationFireplace is null)
        {
            OnPropertyChanged(nameof(SelectedUrlVerificationSummary));
            NotifySpecEditState();
            return;
        }

        foreach (var row in SelectedUrlVerificationFireplace.Rows)
        {
            var url = GetObjectStringValue(row, "Url", "URL", "Link", "Href") ?? string.Empty;
            var item = GetObjectStringValue(row, "Label", "ResourceLabel", "ResourceType", "Type", "Name", "Title",
                                            "DisplayName") ??
                       "Resource";
            var valid = IsUrlVerificationRowValid(row);

            SelectedUrlVerificationRows.Add(
                new UrlVerificationRowVm
                {
                    SourceLink = row as SpecLinkDraft,
                    Item = item,
                    Url = url,
                    StatusText = valid ? "Approved" : "Needs Attention",
                    StatusGlyph = valid ? "✓" : "✕",
                    IsValid = valid
                });
        }

        OnPropertyChanged(nameof(SelectedUrlVerificationSummary));
        NotifySpecEditState();
    }

    private static string? GetObjectStringValue(object source, params string[] propertyNames)
    {
        var type = source.GetType();

        foreach (var propertyName in propertyNames)
        {
            var property = type.GetProperty(propertyName);
            if (property is null)
                continue;

            var value = property.GetValue(source);
            if (value is null)
                continue;

            var text = value.ToString();
            if (!string.IsNullOrWhiteSpace(text))
                return text;
        }

        return null;
    }

    private static bool? GetObjectBoolValue(object source, params string[] propertyNames)
    {
        var type = source.GetType();

        foreach (var propertyName in propertyNames)
        {
            var property = type.GetProperty(propertyName);
            if (property is null)
                continue;

            var value = property.GetValue(source);
            if (value is bool boolValue)
                return boolValue;

            if (bool.TryParse(value?.ToString(), out var parsed))
                return parsed;
        }

        return null;
    }

    private static bool IsUrlVerificationRowValid(object row)
    {
        var url = GetObjectStringValue(row, "Url", "URL", "Link", "Href");
        if (!TrustedExternalLinkPolicy.TryNormalize(url, out _))
            return false;

        var explicitValid = GetObjectBoolValue(row, "IsValid", "Valid", "IsMatched", "Matched");
        if (explicitValid.HasValue)
            return explicitValid.Value;

        var fallback = GetObjectBoolValue(row, "IsFallback", "Fallback", "UsesFallback", "IsDefault");
        if (fallback.HasValue && fallback.Value)
            return false;

        return !url!.Contains("fallback", StringComparison.OrdinalIgnoreCase);
    }
    private static string? TryParseUrlVerificationModelCode(object row)
    {
        var values =
            new[] { GetObjectStringValue(row, "FireplaceCode", "ModelCode", "ModelNumber", "Model", "FireplaceModel",
                                         "Fireplace", "FireplaceLabel", "Code", "Unit", "Sku", "SKU"),
                    GetObjectStringValue(row, "Label", "ResourceLabel", "ResourceType", "Type", "Name", "Title",
                                         "DisplayName"),
                    GetObjectStringValue(row, "Url", "URL", "Link", "Href") };

        foreach (var value in values)
        {
            var parsed = TryParseUrlVerificationModelCode(value);
            if (!string.IsNullOrWhiteSpace(parsed))
                return parsed;
        }

        return null;
    }
    private static bool IsUrlVerificationPassageText(string? value)
    {
        var text = value ?? string.Empty;
        var compact = Regex.Replace(text, @"[^A-Za-z0-9]+", string.Empty).ToUpperInvariant();

        return text.Contains("passage", StringComparison.OrdinalIgnoreCase) ||
               compact.Contains("FFPASS", StringComparison.OrdinalIgnoreCase) ||
               compact.Contains("PASSFF", StringComparison.OrdinalIgnoreCase) ||
               compact.Contains("STPASS", StringComparison.OrdinalIgnoreCase) ||
               compact.Contains("PASSST", StringComparison.OrdinalIgnoreCase) ||
               text.Contains("/Data/Passage/", StringComparison.OrdinalIgnoreCase) ||
               text.Contains("\\Data\\Passage\\", StringComparison.OrdinalIgnoreCase);
    }

    private static bool IsUrlVerificationSeeThroughPassageText(string? value)
    {
        var text = value ?? string.Empty;
        var compact = Regex.Replace(text, @"[^A-Za-z0-9]+", string.Empty).ToUpperInvariant();
        var normalized = NormalizeForUrlVerification(text);

        return IsUrlVerificationPassageText(text) &&
               (compact.Contains("STPASS", StringComparison.OrdinalIgnoreCase) ||
                compact.Contains("PASSST", StringComparison.OrdinalIgnoreCase) ||
                compact.Contains("ST30EH", StringComparison.OrdinalIgnoreCase) ||
                normalized.Contains("see through", StringComparison.OrdinalIgnoreCase) ||
                normalized.Contains("see-through", StringComparison.OrdinalIgnoreCase) ||
                text.Contains("Passage-ST", StringComparison.OrdinalIgnoreCase) ||
                text.Contains("PAS-ST", StringComparison.OrdinalIgnoreCase));
    }
    private static string? TryParseUrlVerificationModelCode(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
            return null;

        var compact = Regex.Replace(value.ToUpperInvariant(), @"[^A-Z0-9]+", string.Empty);
        var normalized = NormalizeForUrlVerification(value);

        if (FireplaceModelClassifier.TryDecodeFourSided(value, out var width, out var height) && width.Length > 0)
            return "FS" + width + (height == "16" ? "R" : GlassSuffixForCanonicalModel(height));

        // Passage must win before normal FF/ST 30EH parsing.
        if (IsUrlVerificationPassageText(value))
        {
            if (IsUrlVerificationSeeThroughPassageText(value))
                return "STPASS";

            return "FFPASS";
        }

        if (TraditionalFireplaceModel.IsBonfire(value))
        {
            var bonfireSize = Regex.Match(value, @"(?<!\d)(42|46)(?!\d)").Value;
            if (!string.IsNullOrWhiteSpace(bonfireSize))
                return $"TRA-BON-{bonfireSize}";
        }

        var patterns =
            new[] { @"(LDVFF|LDVST|LDVLC|LDVRC|LDVDC|VFST|VFF|VST|VLC|VRC|VDC|FF|ST|LC|RC|DC|RD|TRA|TR)(\d{2,3})(EH|H|R)?",
                    @"(FF|ST|LC|RC|DC|RD)(\d{2,3})(EH|H|R)?" };

        foreach (var pattern in patterns)
        {
            var match = Regex.Match(compact, pattern);
            if (match.Success)
                return $"{match.Groups[1].Value}{match.Groups[2].Value}{match.Groups[3].Value}";
        }

        return null;
    }
    private static string NormalizeUrlVerificationModelCode(string value)
    {
        var parsed = TryParseUrlVerificationModelCode(value);
        if (!string.IsNullOrWhiteSpace(parsed))
            return parsed!;

        return value.Trim();
    }
    private static bool IsUrlVerificationPassageRow(object row)
    {
        var combined = string.Join(" ", new[] { GetObjectStringValue(row, "FireplaceCode", "ModelCode", "ModelNumber",
                                                                     "Model", "FireplaceModel", "Fireplace",
                                                                     "FireplaceLabel", "Code", "Unit", "Sku", "SKU"),
                                                GetObjectStringValue(row, "Label", "ResourceLabel", "ResourceType",
                                                                     "Type", "Name", "Title", "DisplayName"),
                                                GetObjectStringValue(row, "Url", "URL", "Link", "Href") }
                                            .Where(value => !string.IsNullOrWhiteSpace(value)));

        return IsUrlVerificationPassageText(combined);
    }
    private static bool IsTraditionalUrlVerificationCard(string? modelCode, System.Collections.IEnumerable? rows)
    {
        var text = UrlVerificationCardText(modelCode, rows) ?? string.Empty;
        var compact = Regex.Replace(text, @"[^A-Za-z0-9]+", string.Empty).ToUpperInvariant();
        var normalized = Regex.Replace(text, @"[^A-Za-z0-9]+", " ").Trim().ToLowerInvariant();

        return TraditionalFireplaceModel.IsBonfire(modelCode) ||
               Regex.IsMatch(compact, @"^(TR|TRA)\d{0,3}(R|H|EH)?$") ||
               compact.Contains("TRADITIONAL", StringComparison.OrdinalIgnoreCase) ||
               text.Contains("/TR/", StringComparison.OrdinalIgnoreCase) ||
               text.Contains("\\TR\\", StringComparison.OrdinalIgnoreCase) ||
               Regex.IsMatch(normalized, @"\b(tr|tra|trad|traditional)\b", RegexOptions.IgnoreCase);
    }

    private static string UrlVerificationCardText(string? modelCode, System.Collections.IEnumerable? rows)
    {
        var text = modelCode ?? string.Empty;

        if (rows is not null)
        {
            foreach (var row in rows)
            {
                text += " " + UrlVerificationObjectText(row);
            }
        }

        return text;
    }

    private static string UrlVerificationObjectText(object? value)
    {
        if (value is null)
            return string.Empty;

        if (value is string text)
            return text;

        var result = value.ToString() ?? string.Empty;

        foreach (var prop in value.GetType().GetProperties())
        {
            if (prop.GetIndexParameters().Length > 0)
                continue;

            try
            {
                var propValue = prop.GetValue(value);
                if (propValue is null)
                    continue;

                if (propValue is string || propValue is not System.Collections.IEnumerable)
                    result += " " + propValue;
            }
            catch
            {
                // Ignore reflection-only display failures.
            }
        }

        return result;
    }

    private static string TraditionalUrlVerificationHeading(string? modelCode)
    {
        var size = Regex.Match(modelCode ?? string.Empty, @"(?<!\d)(\d{2,3})(?!\d)").Groups[1].Value;
        var style = TraditionalFireplaceModel.IsBonfire(modelCode) ? "Traditional Bonfire" : "Traditional";
        return string.IsNullOrWhiteSpace(size) ? $"{style} URLs" : $"{style} {size} URLs";
    }

    private static string ResolveUrlVerificationStyleKey(string modelCode, IEnumerable<object> rows)
    {
        // traditional style-key override
        if (IsTraditionalUrlVerificationCard(modelCode, rows))
            return "TR";
        var combined =
            $"{modelCode} " +
            string.Join(" ", rows.Select(row => GetObjectStringValue(row, "Style", "FireplaceStyle", "Type", "Model",
                                                                     "ModelCode", "FireplaceModel", "Description",
                                                                     "Url", "URL", "Link", "Href") ??
                                                string.Empty));

        var normalized = NormalizeForUrlVerification(combined);
        var compact =
            System.Text.RegularExpressions.Regex.Replace(combined ?? string.Empty, @"[^A-Za-z0-9]+", string.Empty)
                .ToUpperInvariant();

        if (FireplaceModelClassifier.IsFourSided(modelCode))
            return "FS";

        // Passage URL card style override
        if (IsPassageModel(modelCode) || IsUrlVerificationPassageText(combined) ||
            rows.Any(IsUrlVerificationPassageRow))
            return "PASS";
        // Outdoor Vent Free first so VST/VLC/VRC/VDC do not fall into indoor ST/LC/RC/DC cards.
        if (compact.Contains("VDC") || compact.Contains("VFDC"))
            return "VDC";

        if (compact.Contains("VST") || compact.Contains("VFST"))
            return "VST";

        if (compact.Contains("VLC") || compact.Contains("VFLC"))
            return "VLC";

        if (compact.Contains("VRC") || compact.Contains("VFRC"))
            return "VRC";

        if (compact.Contains("VFF") || compact.Contains("VFRONTFACING") ||
            System.Text.RegularExpressions.Regex.IsMatch(compact, @"(^|[^A-Z0-9])VF\d"))
            return "VFF";

        if (IsPassageModel(combined))
            return "PASS";

        if (normalized.Contains("room definer") || compact.Contains("ROOMDEFINER") || compact.StartsWith("RD") ||
            compact.Contains("DVDRD"))
            return "RD";

        if (normalized.Contains("traditional") || compact.Contains("TRAD") || compact.StartsWith("TRA"))
            return "TRA";

        if (normalized.Contains("double corner") || compact.Contains("DOUBLECORNER") || compact.StartsWith("DC") ||
            compact.Contains("DVDC") || compact.Contains("LDVDC"))
            return "DC";

        if (normalized.Contains("left corner") || compact.StartsWith("LC") || compact.Contains("LEFTCORNER"))
            return "LC";

        if (normalized.Contains("right corner") || compact.StartsWith("RC") || compact.Contains("RIGHTCORNER"))
            return "RC";

        if (normalized.Contains("see through") || normalized.Contains("see-through") || compact.StartsWith("ST"))
            return "ST";

        return "FF";
    }
    private string BuildUrlVerificationHeading(string modelCode, string styleKey, IEnumerable<object> rows)
    {
        // traditional heading override
        if (string.Equals(styleKey, "TR", StringComparison.OrdinalIgnoreCase) ||
            IsTraditionalUrlVerificationCard(modelCode, rows))
            return TraditionalUrlVerificationHeading(modelCode);
        var styleLabel = ResolveUrlVerificationStyleLabel(styleKey, modelCode, rows);
        var size = ResolveUrlVerificationSize(modelCode, rows);
        var glassHeight = ResolveUrlVerificationGlassHeight(modelCode, styleKey, rows);

        if (styleKey == "FS")
            return $"Four-Sided {size}\u2033 \u00d7 {glassHeight}\u2033";

        if (!string.IsNullOrWhiteSpace(size) && !string.IsNullOrWhiteSpace(glassHeight))
            return $"{styleLabel} {size}x{glassHeight} URLs";

        if (!string.IsNullOrWhiteSpace(size))
            return $"{styleLabel} {size} URLs";

        return $"{styleLabel} URLs";
    }
    private string ResolveUrlVerificationSize(string modelCode, IEnumerable<object> rows)
    {
        if (IsPassageModel(modelCode) || rows.Any(IsUrlVerificationPassageRow))
            return "30";

        var fromRow = rows.Select(row => GetObjectStringValue(row, "Size", "FireplaceSize", "ModelSize", "Width"))
                          .FirstOrDefault(value => !string.IsNullOrWhiteSpace(value));

        var normalizedFromRow = NormalizeUrlVerificationNumber(fromRow);
        if (!string.IsNullOrWhiteSpace(normalizedFromRow))
            return normalizedFromRow;

        var code = modelCode ?? string.Empty;
        var matches = Regex.Matches(code, @"\d+");

        foreach (Match match in matches)
        {
            if (match.Value.Length >= 2)
                return match.Value;
        }

        var fallbackSize = NormalizeUrlVerificationNumber(Size);
        return fallbackSize ?? string.Empty;
    }
    private string ResolveUrlVerificationGlassHeight(string modelCode, string styleKey, IEnumerable<object> rows)
    {
        if (IsPassageModel(modelCode) || rows.Any(IsUrlVerificationPassageRow))
            return "60";

        var fromRow =
            rows.Select(row => GetObjectStringValue(row, "GlassHeight", "FireplaceGlassHeight", "Height", "Glass"))
                .FirstOrDefault(value => !string.IsNullOrWhiteSpace(value));

        var normalizedFromRow = NormalizeUrlVerificationGlassHeight(fromRow);
        if (!string.IsNullOrWhiteSpace(normalizedFromRow))
            return normalizedFromRow;

        var code = (modelCode ?? string.Empty).ToUpperInvariant();

        if (code.Contains("EH") || code.EndsWith("-E") || code.EndsWith("E"))
            return "30";

        if (Regex.IsMatch(code, @"(^|[-_ ])H($|[-_ ])") || code.EndsWith("H"))
            return "24";

        if (Regex.IsMatch(code, @"(^|[-_ ])R($|[-_ ])") || code.EndsWith("R"))
            return "16";

        var fallbackGlassHeight = NormalizeUrlVerificationGlassHeight(GlassHeight);
        if (!string.IsNullOrWhiteSpace(fallbackGlassHeight))
            return fallbackGlassHeight;

        // Room Definer currently resolves as RD45, so use 16 when the quote does not carry a suffix.
        if (string.Equals(styleKey, "RD", StringComparison.OrdinalIgnoreCase))
            return "16";

        return string.Empty;
    }

    private static string? NormalizeUrlVerificationNumber(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
            return null;

        var match = System.Text.RegularExpressions.Regex.Match(value, @"\d+");
        return match.Success ? match.Value : null;
    }

    private static string? NormalizeUrlVerificationGlassHeight(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
            return null;

        var normalized = value.Trim().ToUpperInvariant();

        return normalized switch
        {
            "R" => "16",
            "REGULAR" => "16",
            "H" => "24",
            "HIGH" => "24",
            "EH" => "30",
            "EXTRA HIGH" => "30",
            _ => NormalizeUrlVerificationNumber(normalized)
        };
    }
    private static string ResolveUrlVerificationStyleLabel(string styleKey) =>
        ResolveUrlVerificationStyleLabel(styleKey, string.Empty, Array.Empty<object>());
    private static string ResolveUrlVerificationStyleLabel(string styleKey, string? modelCode,
                                                           IEnumerable<object>? rows)
    {
        if (string.Equals(styleKey, "TR", StringComparison.OrdinalIgnoreCase) ||
            IsTraditionalUrlVerificationCard(modelCode, rows))
            return TraditionalFireplaceModel.IsBonfire(modelCode) ? "Traditional Bonfire" : "Traditional";

        if (string.Equals(styleKey, "PASS", StringComparison.OrdinalIgnoreCase))
        {
            var combined = $"{modelCode} " +
                           string.Join(" ", rows?.Select(row => GetObjectStringValue(row, "Style", "FireplaceStyle",
                                                                                     "Type", "Model", "ModelCode",
                                                                                     "FireplaceModel", "Description",
                                                                                     "Url", "URL", "Link", "Href") ??
                                                                string.Empty) ??
                                                Array.Empty<string>());

            return IsUrlVerificationSeeThroughPassageText(combined) ? "See Through Passage" : "Front Facing Passage";
        }

        return styleKey switch
        {
            "TR" => "Traditional",
            "VFF" => "Outdoor Vent Free Front Facing",
            "VST" => "Outdoor Vent Free See Through",
            "VLC" => "Outdoor Vent Free Left Corner",
            "VRC" => "Outdoor Vent Free Right Corner",
            "VDC" => "Outdoor Vent Free Double Corner",
            "LC" => "Left Corner",
            "RC" => "Right Corner",
            "ST" => "See Through",
            "RD" => "Room Definer",
            "FS" => "Four-Sided",
            "DC" => "Double Corner",
            "TRA" => "Traditional",
            _ => "Front Facing"
        };
    }
    private static string NormalizeForUrlVerification(string? value)
    {
        return System.Text.RegularExpressions.Regex.Replace(value ?? string.Empty, @"[\s_\-]+", " ")
            .Trim()
            .ToLowerInvariant();
    }

    private QuoteRequest BuildQuoteRequest()
    {
        if (HasInvalidDiscount)
            throw new InvalidOperationException(DiscountValidationMessage);
        var request = new QuoteRequest
        {
            ProjectName = ProjectName,
            ClientName = ClientName,
            Email = EmailAddressNormalizer.NormalizeSingleOrEmpty(Email),
            Phone = Phone,
            Postal = Postal,
            ProjectAddress = Postal,
            InstallDate = InstallDate,
            DiscountTerms = DiscountTerms,
            Model = ModelForQuotePreservingOdIo(
                                             Model, ForceOutdoorVentFreeType(Model, DetectType(Model, Size)), Size,
                                             EffectiveGlassHeight(GlassHeight, Model)),
            Size = Size,
            GlassHeight = EffectiveGlassHeight(GlassHeight, Model),
            FireplaceLocation = FireplaceLocation,
            Branding = new QuoteBranding
            {
                SalesEmail = _settings.SalesEmail,
                SalesPhone = _settings.SalesPhone,
                Website = _settings.Website
            }
        };

        if (ClassicMediaChoice is not null)
            request.ClassicMedia.Add(new MediaSelection
            {
                Key = ClassicMediaChoice.Key,
                DisplayName = ClassicMediaChoice.DisplayName,
                IsPremium = false
            });

        foreach (var media in CurrentChargeableMediaSelections())
            request.PremiumMedia.Add(Clone(media));

        foreach (var feature in SelectedFeatures)
            request.SelectedFeatures.Add(Clone(feature));

        foreach (var fireplace in Fireplaces)
            request.Fireplaces.Add(BuildFireplaceQuote(fireplace));

        if (request.Fireplaces.Count == 0 && HasCurrentFireplaceDetails())
            request.Fireplaces.Add(BuildCurrentFireplaceQuote());

        return request;
    }
    private bool HasCurrentFireplaceDetails()
    {
        return !string.IsNullOrWhiteSpace(Model) || !string.IsNullOrWhiteSpace(Size) ||
               !string.IsNullOrWhiteSpace(GlassHeight) || SelectedFeatures.Count > 0 ||
               SelectedPremiumMedia.Count > 0 || SelectedAdditionalClassicMedia.Count > 0 ||
               ClassicMediaChoice is not null;
    }
    private static bool IsOutdoorKitFeatureSelection(FeatureSelection? feature)
    {
        if (feature is null)
            return false;

        var normalized = NormalizeModelForRules($"{feature.Key} {feature.DisplayName} {feature.PdfDescription}");

        return normalized.Contains("outdoor kit") || normalized.Contains("outdoorkit") ||
               normalized.Contains("indoor outdoor") || normalized.Contains("indooroutdoor") ||
               normalized.Contains("indoor outdoor") || normalized.Contains("outdoor conversion") ||
               normalized.Contains("od kit") || normalized.Contains("od st") || normalized.Contains("odpass") ||
               normalized.Contains("odpast");
    }

    private static bool HasOutdoorKitSelection(IEnumerable<FeatureSelection>? features)
    {
        return features?.Any(IsOutdoorKitFeatureSelection) == true;
    }

    private static FireplaceType ResolveTypeForQuote(string? model, string? size,
                                                     IEnumerable<FeatureSelection>? features)
    {
        var detected = ForceOutdoorVentFreeType(model, DetectType(model ?? string.Empty, size ?? string.Empty));

        // ResolveTypeForQuote OD/IO model code
        if (IsIndoorOutdoorSeeThroughModelCode(model))
            return FireplaceType.IndoorOutdoorSeeThrough;
        if (HasOutdoorKitSelection(features) && IsSeeThroughForReflectiveBackRules(detected, model) &&
            detected is not (FireplaceType.Outdoor or FireplaceType.OutdoorSeeThrough))
        {
            return FireplaceType.IndoorOutdoorSeeThrough;
        }

        return detected;
    }

    private FireplaceQuote BuildCurrentFireplaceQuote()
    {
        return new FireplaceQuote
        {
            FireplaceLocation = FireplaceLocation,
            Quantity = FireplaceQuantity,
            DiscountPercent = CurrentDiscountPercent(),
            Type = ResolveTypeForQuote(Model, Size, SelectedFeatures),
            Model = ModelForQuotePreservingOdIo(
                                        Model, ForceOutdoorVentFreeType(Model, DetectType(Model, Size)), Size,
                                        EffectiveGlassHeight(GlassHeight, Model)),
            Size = Size,
            GlassHeight = EffectiveGlassHeight(GlassHeight, Model),
            LeadTime = string.IsNullOrWhiteSpace(LeadTime) ? "TBD" : LeadTime.Trim(),
            ClassicMediaDisplay = ClassicMediaChoice?.DisplayName ?? string.Empty,
            Features = SelectedFeatures.Select(Clone).ToList(),
            PremiumMedia = CurrentChargeableMediaSelections()
        };
    }

    private static FireplaceQuote BuildFireplaceQuote(FireplaceQuoteDraft fireplace)
    {
        return new FireplaceQuote
        {
            FireplaceLocation = fireplace.Location,
            Quantity = Math.Max(1, fireplace.Quantity),
            DiscountPercent = fireplace.DiscountPercent,
            ProjectName = fireplace.ProjectName,
            ProjectAddress = fireplace.ProjectAddress,
            Type = ResolveTypeForQuote(fireplace.Model, fireplace.Size, fireplace.Features),
            Model = ModelForQuotePreservingOdIo(
                fireplace.Model, ForceOutdoorVentFreeType(fireplace.Model, DetectType(fireplace.Model, fireplace.Size)),
                fireplace.Size, EffectiveGlassHeight(fireplace.GlassHeight, fireplace.Model)),
            Size = fireplace.Size,
            GlassHeight = EffectiveGlassHeight(fireplace.GlassHeight, fireplace.Model),
            LeadTime = string.IsNullOrWhiteSpace(fireplace.LeadTime) ? "TBD" : fireplace.LeadTime,
            ClassicMediaDisplay =
                IsNoneSelectedText(fireplace.ClassicMediaSummary) ? string.Empty : fireplace.ClassicMediaSummary,
            Features = fireplace.Features.Select(Clone).ToList(),
            PremiumMedia = fireplace.PremiumMedia.Select(Clone).ToList()
        };
    }

    private void BuildQuotePreviewRows(PricedQuoteResult priced)
    {
        QuotePreviewRows.Clear();
        foreach (var fp in priced.Fireplaces)
            QuotePreviewRows.Add(new QuotePreviewRow
            {
                FireplaceLabel = string.IsNullOrWhiteSpace(fp.ModelNumber) ? fp.FireplaceLabel : fp.ModelNumber,
                FireplaceLocation = fp.FireplaceLocation,
                Quantity = Math.Max(1, fp.Quantity),
                LeadTime = fp.LeadTime,
                Features = fp.OptionalFeatures.Count == 0
                               ? "None"
                               : string.Join(", ", fp.OptionalFeatures.Select(
                                                 x => $"{x.Feature} (Qty {Math.Max(1, x.Quantity)}) {x.PriceText}")),
                ClassicMedia =
                    string.IsNullOrWhiteSpace(fp.ClassicMediaDisplay) ? ClassicMediaSummary : fp.ClassicMediaDisplay,
                PremiumMedia =
                    fp.OptionalFeatures.Any(x => x.Feature.Contains("Stone") || x.Feature.Contains("Glass") ||
                                                 x.Feature.Contains("Drift") || x.Feature.Contains("Birch") ||
                                                 x.Feature.Contains("Additional Classic"))
                        ? "Included in optional feature rows"
                        : ChargeableMediaSummary,
                BasePrice = fp.HasDiscount ? fp.DiscountedBasePrice?.ToString("C2") ?? string.Empty
                                           : fp.BaseLine.PriceText,
                TotalPrice = fp.TotalAfterDiscount.ToString(fp.HasDiscount ? "C2" : "C0")
            });
    }

    // Selection UI helpers from previous phases
    private void RefreshSelectionOptions(bool preserveSelected, FireplaceType? forceType = null)
    {
        var type = forceType ?? ForceOutdoorVentFreeType(Model, DetectType(Model, Size));
        var selectedFeatureKeys =
            preserveSelected ? SelectedFeatures.Select(x => x.Key).ToHashSet(StringComparer.OrdinalIgnoreCase) : [];
        var selectedPremiumKeys =
            preserveSelected ? SelectedPremiumMedia.Select(x => x.Key).ToHashSet(StringComparer.OrdinalIgnoreCase) : [];
        var selectedAdditionalClassicKeys =
            preserveSelected
                ? SelectedAdditionalClassicMedia.Select(x => x.Key).ToHashSet(StringComparer.OrdinalIgnoreCase)
                : [];
        var classicKey = preserveSelected ? ClassicMediaChoice?.Key : null;

        AllFeatureOptions.Clear();
        var featureOptions =
            _featureSelectionService.GetAvailableOptions(type, Model)
                .Where(option => !ShouldHideFeatureForCurrentFireplace(option.Key, option.DisplayName))
                // hide Outdoor Kit manual feature
                .Where(option => !string.Equals(option.Key, "outdoor_kit", StringComparison.OrdinalIgnoreCase) &&
                                 !string.Equals(option.DisplayName, "Outdoor Kit", StringComparison.OrdinalIgnoreCase))
                .ToList();

        foreach (var option in featureOptions)
        {
            var selectable = new SelectableFeatureOption(option);
            selectable.PropertyChanged += SelectableFeature_PropertyChanged;
            selectable.IsSelected = selectedFeatureKeys.Contains(option.Key);
            AllFeatureOptions.Add(selectable);
        }
        ApplyFeatureFilter();
        SyncSelectedFeaturesFromOptions();

        var classicOptions = ResolveClassicMediaOptions(type).ToList();
        ClassicMediaOptions.Clear();
        foreach (var option in classicOptions)
            ClassicMediaOptions.Add(new SelectableMediaOption(option));
        ApplyClassicMediaFilter();
        ClassicMediaChoice = classicKey is null
                                 ? null
                                 : ClassicMediaOptions.FirstOrDefault(
                                       x => string.Equals(x.Key, classicKey, StringComparison.OrdinalIgnoreCase));
        SyncClassicMediaSelectionIndicator();

        AdditionalClassicMediaOptions.Clear();
        foreach (var option in classicOptions)
        {
            var selectable = new SelectableMediaOption(option);
            selectable.IsSelected = selectedAdditionalClassicKeys.Contains(option.Key);
            AdditionalClassicMediaOptions.Add(selectable);
        }
        ApplyAdditionalClassicMediaFilter();
        SyncSelectedAdditionalClassicMediaFromOptions();
        SyncAdditionalClassicMediaSelectionIndicator();

        var premiumOptions = ResolvePremiumMediaOptions(type).ToList();
        AllPremiumMediaOptions.Clear();
        foreach (var option in premiumOptions)
        {
            var selectable = new SelectableMediaOption(option);
            selectable.PropertyChanged += SelectablePremiumMedia_PropertyChanged;
            selectable.IsSelected = selectedPremiumKeys.Contains(option.Key);
            AllPremiumMediaOptions.Add(selectable);
        }
        ApplyPremiumMediaFilter();
        SyncSelectedPremiumMediaFromOptions();
    }

    private IEnumerable<MediaOption> ResolveClassicMediaOptions(FireplaceType type)
    {
        return _mediaSelectionService.GetClassicMedia(type);
    }

    private IEnumerable<MediaOption> ResolvePremiumMediaOptions(FireplaceType type)
    {
        var options = _mediaSelectionService.GetPremiumMedia(type, Model)
                          .Where(x => !x.Key.Equals("small_driftwood", StringComparison.OrdinalIgnoreCase) &&
                                      !x.Key.Equals("large_driftwood", StringComparison.OrdinalIgnoreCase))
                          .ToList();

        if (type != FireplaceType.Traditional)
            return options;

        var size = ParseFireplaceSize(Size);
        var normalizedModel = NormalizeModelForRules(Model);
        var modelSays42 = normalizedModel.Contains("42");
        var modelSays46 = normalizedModel.Contains("46");
        var isSize42 = size == 42 || modelSays42;
        var isSize46 = size == 46 || modelSays46;
        var isBonfireTraditional = TraditionalFireplaceModel.IsBonfire(Model);

        if (isBonfireTraditional)
        {
            return options
                .Where(x => IsBonfirePremiumMediaAvailable(x.Key, isSize42, isSize46))
                .OrderBy(x => x.Label)
                .ToList();
        }

        return options
            .Where(x => x.Key.Equals("birchwood", StringComparison.OrdinalIgnoreCase) ||
                        x.Key.Equals("pmd_birch", StringComparison.OrdinalIgnoreCase) ||
                        x.Key.Equals("pmdbirch", StringComparison.OrdinalIgnoreCase) ||
                        (isSize42 && x.Key.Equals("tr42bch", StringComparison.OrdinalIgnoreCase)) ||
                        (isSize46 && x.Key.Equals("tr46bch", StringComparison.OrdinalIgnoreCase)) ||
                        (!isSize42 && !isSize46 && IsDvtraOnlyPremiumMedia(x.Key)))
            .OrderBy(x => x.Label)
            .ToList();
    }
    private static bool IsIndoorOutdoorSeeThroughModelCode(string? model)
    {
        var compact = Regex.Replace(model ?? string.Empty, @"[^A-Za-z0-9]+", string.Empty).ToUpperInvariant();

        return Regex.IsMatch(compact, @"^ST(OD|IO)$", RegexOptions.IgnoreCase) ||
               Regex.IsMatch(compact, @"^STPASS(OD|IO)$", RegexOptions.IgnoreCase);
    }

    private static bool IsSeeThroughForReflectiveBackRules(FireplaceType type, string? model)
    {
        if (type is FireplaceType.IndoorSeeThrough or FireplaceType.IndoorOutdoorSeeThrough or
                FireplaceType.OutdoorSeeThrough)
            return true;

        var compact = System.Text.RegularExpressions.Regex.Replace(model ?? string.Empty, @"[^A-Za-z0-9]", string.Empty)
                          .ToUpperInvariant();

        var text =
            System.Text.RegularExpressions.Regex.Replace(model ?? string.Empty, @"[\-_]+", " ").ToLowerInvariant();

        return compact.StartsWith("ST") || compact.StartsWith("VST") || compact.StartsWith("VFST") ||
               text.Contains("see through") || text.Contains("see-through");
    }
    private bool ShouldHideFeatureForCurrentFireplace(string featureKey, string displayName)
    {
        var normalizedFeature = NormalizeModelForRules($"{featureKey} {displayName}");

        if (IsRoomDefinerModel(Model))
        {
            return normalizedFeature.Contains("reflective black back") ||
                   normalizedFeature.Contains("reflective back") ||
                   normalizedFeature.Contains("reflective black sides") ||
                   normalizedFeature.Contains("reflective sides");
        }

        if (IsDoubleCornerModel(Model))
            return IsReflectiveSidesFeatureForRules(featureKey, displayName);

        return false;
    }

    private static int? ParseFireplaceSize(string value)
    {
        if (string.IsNullOrWhiteSpace(value))
            return null;

        var match = System.Text.RegularExpressions.Regex.Match(value, @"\d+");
        return match.Success && int.TryParse(match.Value, out var result) ? result : null;
    }

    private static bool IsDvtraOnlyPremiumMedia(string key)
    {
        return key.Equals("tr42bch", StringComparison.OrdinalIgnoreCase) ||
               key.Equals("tr46bch", StringComparison.OrdinalIgnoreCase) ||
               key.Equals("birchwood", StringComparison.OrdinalIgnoreCase) ||
               key.Equals("pmd_birch", StringComparison.OrdinalIgnoreCase) ||
               key.Equals("pmdbirch", StringComparison.OrdinalIgnoreCase);
    }

    private static bool IsTraditionalBirchLogMedia(string key) =>
        key.Equals("tr42bch", StringComparison.OrdinalIgnoreCase) ||
        key.Equals("tr46bch", StringComparison.OrdinalIgnoreCase);

    private static bool IsBonfirePremiumMediaAvailable(string key, bool isSize42, bool isSize46)
    {
        if (IsTraditionalBirchLogMedia(key))
            return false;
        if (!isSize42 && !isSize46)
            return true;
        if (key.Equals("loak42", StringComparison.OrdinalIgnoreCase))
            return isSize42;
        if (key.Equals("loak46", StringComparison.OrdinalIgnoreCase))
            return isSize46;
        return true;
    }

    private static string NormalizeModelForRules(string value) => System.Text.RegularExpressions.Regex
                                                                      .Replace(value ?? string.Empty, @"[^a-zA-Z0-9]+",
                                                                               " ")
                                                                      .Trim()
                                                                      .ToLowerInvariant();
    private static bool IsDoubleCornerModel(string model)
    {
        var normalized = NormalizeModelForRules(model);
        var compact = Regex.Replace(model ?? string.Empty, @"[^A-Za-z0-9]+", string.Empty).ToUpperInvariant();

        return normalized.Equals("dc", StringComparison.OrdinalIgnoreCase) ||
               compact.Equals("DC", StringComparison.OrdinalIgnoreCase) ||
               compact.StartsWith("DC", StringComparison.OrdinalIgnoreCase) ||
               compact.Contains("DOUBLECORNER", StringComparison.OrdinalIgnoreCase) ||
               compact.Contains("LDVDC", StringComparison.OrdinalIgnoreCase) ||
               compact.Contains("DVDC", StringComparison.OrdinalIgnoreCase) ||
               compact.Contains("VFDC", StringComparison.OrdinalIgnoreCase) ||
               compact.Contains("VDC", StringComparison.OrdinalIgnoreCase) || normalized.Contains("double corner");
    }

    private static bool IsReflectiveSidesFeatureForRules(string featureKey, string displayName)
    {
        var normalizedFeature = NormalizeModelForRules($"{featureKey} {displayName}");
        return normalizedFeature.Contains("reflective") &&
               (normalizedFeature.Contains("side") || normalizedFeature.Contains("sides"));
    }

    private static bool IsRoomDefinerModel(string model)
    {
        var normalized = NormalizeModelForRules(model);
        var compact = Regex.Replace(model ?? string.Empty, @"[^A-Za-z0-9]+", string.Empty).ToUpperInvariant();

        return normalized.Equals("rd", StringComparison.OrdinalIgnoreCase) ||
               compact.Equals("RD", StringComparison.OrdinalIgnoreCase) || normalized.Contains("room definer") ||
               compact.Contains("ROOMDEFINER", StringComparison.OrdinalIgnoreCase) || normalized.Contains("dvdrd") ||
               normalized.Contains(" rd ") || normalized.EndsWith(" rd") || normalized.StartsWith("rd ");
    }
    public bool MoveFireplace(FireplaceQuoteDraft? source, FireplaceQuoteDraft? target)
    {
        if (!CanEditQuote)
            return false;
        var moved = MoveSelectionItem(Fireplaces, source, target);

        if (!moved || source is null)
            return false;

        InvalidatePricedSnapshot();
        OnPropertyChanged(nameof(FireplaceQuoteSummary));
        NotifyFireplaceContextChanged();
        StatusMessage = $"Moved {source.FireplaceLabel} to position {Fireplaces.IndexOf(source) + 1}.";
        return true;
    }

    private bool CanMoveFireplaceByOffset(FireplaceQuoteDraft? fireplace, int offset)
    {
        if (!CanEditQuote || fireplace is null)
            return false;

        var currentIndex = Fireplaces.IndexOf(fireplace);
        var requestedIndex = currentIndex + offset;
        return currentIndex >= 0 && requestedIndex >= 0 && requestedIndex < Fireplaces.Count;
    }

    private void MoveFireplaceByOffset(FireplaceQuoteDraft? fireplace, int offset)
    {
        if (!CanMoveFireplaceByOffset(fireplace, offset) || fireplace is null)
            return;

        var oldIndex = Fireplaces.IndexOf(fireplace);
        Fireplaces.Move(oldIndex, oldIndex + offset);
        InvalidatePricedSnapshot();
        OnPropertyChanged(nameof(FireplaceQuoteSummary));
        NotifyFireplaceContextChanged();
        StatusMessage = $"Moved {fireplace.FireplaceLabel} to position {Fireplaces.IndexOf(fireplace) + 1}.";
    }

    private void NotifyFireplaceMoveCommandsChanged()
    {
        MoveFireplaceUpCommand.NotifyCanExecuteChanged();
        MoveFireplaceDownCommand.NotifyCanExecuteChanged();
    }

    public bool MoveSelectedFeature(FeatureSelection? source, FeatureSelection? target)
    {
        if (!CanEditQuote)
            return false;
        var moved = MoveSelectionItem(SelectedFeatures, source, target);

        if (!moved)
            return false;

        OnPropertyChanged(nameof(SelectedFeatureSummary));
        UpdateStatusForManualSelection();
        return true;
    }

    public bool MoveSelectedPremiumMedia(MediaSelection? source, MediaSelection? target)
    {
        if (!CanEditQuote)
            return false;
        var moved = MoveSelectionItem(SelectedPremiumMedia, source, target);

        if (!moved)
            return false;

        OnPropertyChanged(nameof(SelectedPremiumMediaSummary));
        OnPropertyChanged(nameof(ChargeableMediaSummary));
        UpdateStatusForManualSelection();
        return true;
    }

    private static bool MoveSelectionItem<T>(ObservableCollection<T> collection, T? source, T? target)
        where T : class
    {
        if (source is null || target is null || ReferenceEquals(source, target))
            return false;

        var oldIndex = collection.IndexOf(source);
        var newIndex = collection.IndexOf(target);

        if (oldIndex < 0 || newIndex < 0 || oldIndex == newIndex)
            return false;

        collection.Move(oldIndex, newIndex);
        return true;
    }

    private void SyncClassicMediaSelectionIndicator()
    {
        foreach (var option in ClassicMediaOptions)
            option.IsSelected = ClassicMediaChoice is not null &&
                                string.Equals(option.Key, ClassicMediaChoice.Key, StringComparison.OrdinalIgnoreCase);
    }

    private void SyncSelectedAdditionalClassicMediaFromOptions()
    {
        var selectedOptions = AdditionalClassicMediaOptions.Where(x => x.IsSelected).ToList();

        var selectedKeys = selectedOptions.Select(x => x.Key).ToHashSet(StringComparer.OrdinalIgnoreCase);

        for (var i = SelectedAdditionalClassicMedia.Count - 1; i >= 0; i--)
        {
            if (!selectedKeys.Contains(SelectedAdditionalClassicMedia[i].Key))
                SelectedAdditionalClassicMedia.RemoveAt(i);
        }

        foreach (var option in selectedOptions.OrderBy(x => x.Label))
        {
            if (SelectedAdditionalClassicMedia.Any(
                    x => string.Equals(x.Key, option.Key, StringComparison.OrdinalIgnoreCase)))
                continue;

            SelectedAdditionalClassicMedia.Add(
                new MediaSelection { Key = option.Key, DisplayName = option.DisplayName, IsPremium = false });
        }

        _additionalClassicMediaChoice = AdditionalClassicMediaOptions.FirstOrDefault(x => x.IsSelected);
        OnPropertyChanged(nameof(AdditionalClassicMediaChoice));
        OnPropertyChanged(nameof(AdditionalClassicMediaSummary));
        OnPropertyChanged(nameof(AdditionalClassicMediaDropdownButtonText));
        OnPropertyChanged(nameof(ChargeableMediaSummary));
    }

    private void SetAdditionalClassicMediaSelected(string key, bool isSelected)
    {
        var option = AdditionalClassicMediaOptions.FirstOrDefault(
            x => string.Equals(x.Key, key, StringComparison.OrdinalIgnoreCase));

        if (option is null)
            return;

        if (ClassicMediaChoice is not null &&
            string.Equals(ClassicMediaChoice.Key, option.Key, StringComparison.OrdinalIgnoreCase))
        {
            option.IsSelected = false;
            RemoveSelectedAdditionalClassicMediaByKey(option.Key);
            return;
        }

        option.IsSelected = isSelected;
        SyncSelectedAdditionalClassicMediaFromOptions();
        SyncAdditionalClassicMediaSelectionIndicator();
        UpdateStatusForManualSelection();
    }

    private void RemoveAdditionalClassicMedia(MediaSelection? selection)
    {
        if (selection is null)
            return;

        SetAdditionalClassicMediaSelected(selection.Key, false);
    }

    private void RemoveSelectedAdditionalClassicMediaByKey(string key)
    {
        if (string.IsNullOrWhiteSpace(key))
            return;

        var option = AdditionalClassicMediaOptions.FirstOrDefault(
            x => string.Equals(x.Key, key, StringComparison.OrdinalIgnoreCase));

        if (option is not null)
            option.IsSelected = false;

        for (var i = SelectedAdditionalClassicMedia.Count - 1; i >= 0; i--)
        {
            if (string.Equals(SelectedAdditionalClassicMedia[i].Key, key, StringComparison.OrdinalIgnoreCase))
                SelectedAdditionalClassicMedia.RemoveAt(i);
        }

        _additionalClassicMediaChoice = AdditionalClassicMediaOptions.FirstOrDefault(x => x.IsSelected);
        OnPropertyChanged(nameof(AdditionalClassicMediaChoice));
        OnPropertyChanged(nameof(AdditionalClassicMediaSummary));
        OnPropertyChanged(nameof(AdditionalClassicMediaDropdownButtonText));
        OnPropertyChanged(nameof(ChargeableMediaSummary));
    }

    public bool MoveSelectedAdditionalClassicMedia(MediaSelection? source, MediaSelection? target)
    {
        var moved = MoveSelectionItem(SelectedAdditionalClassicMedia, source, target);

        if (!moved)
            return false;

        OnPropertyChanged(nameof(AdditionalClassicMediaSummary));
        OnPropertyChanged(nameof(AdditionalClassicMediaDropdownButtonText));
        OnPropertyChanged(nameof(ChargeableMediaSummary));
        UpdateStatusForManualSelection();
        return true;
    }

    private static string JoinAdditionalClassicMediaKeys(IEnumerable<MediaSelection> selections) =>
        string.Join("|", selections.Select(x => x.Key)
                             .Where(x => !string.IsNullOrWhiteSpace(x))
                             .Distinct(StringComparer.OrdinalIgnoreCase));

    private void RestoreAdditionalClassicMediaSelections(
        string? joinedKeys,
        IEnumerable<MediaSelection>? chargeableMedia = null)
    {
        ClearAdditionalClassicMedia();

        var persistedKeys = (joinedKeys ?? string.Empty)
            .Split('|', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        var embeddedKeys = (chargeableMedia ?? [])
            .Where(media => media.Key.StartsWith("additional_classic::", StringComparison.OrdinalIgnoreCase))
            .Select(media => media.Key["additional_classic::".Length..]);

        foreach (var key in persistedKeys.Concat(embeddedKeys).Distinct(StringComparer.OrdinalIgnoreCase))
            SetAdditionalClassicMediaSelected(key, true);
    }

    private void SyncAdditionalClassicMediaSelectionIndicator()
    {
        var selectedKeys =
            SelectedAdditionalClassicMedia.Select(x => x.Key).ToHashSet(StringComparer.OrdinalIgnoreCase);

        foreach (var option in AdditionalClassicMediaOptions)
            option.IsSelected = selectedKeys.Contains(option.Key);

        _additionalClassicMediaChoice = AdditionalClassicMediaOptions.FirstOrDefault(x => x.IsSelected);
        OnPropertyChanged(nameof(AdditionalClassicMediaChoice));
    }
    private void ApplyFeatureFilter()
    {
        var term = (FeatureSearch ?? string.Empty).Trim();
        FilteredFeatureOptions.Clear();
        foreach (var option in AllFeatureOptions.Where(x => Matches(x.SearchText, term)))
            FilteredFeatureOptions.Add(option);
    }
    private void ApplyClassicMediaFilter()
    {
        var term = (ClassicMediaSearch ?? string.Empty).Trim();
        FilteredClassicMediaOptions.Clear();
        foreach (var option in ClassicMediaOptions.Where(x => Matches(x.SearchText, term))
                     .OrderBy(x => x.Label))
            FilteredClassicMediaOptions.Add(option);
    }
    private void ApplyAdditionalClassicMediaFilter()
    {
        var term = (AdditionalClassicMediaSearch ?? string.Empty).Trim();
        var includedKey = ClassicMediaChoice?.Key ?? string.Empty;

        FilteredAdditionalClassicMediaOptions.Clear();

        foreach (var option in AdditionalClassicMediaOptions
                     .Where(x => !string.Equals(x.Key, includedKey, StringComparison.OrdinalIgnoreCase))
                     .Where(x => Matches(x.SearchText, term))
                     .OrderBy(x => x.Label))
            FilteredAdditionalClassicMediaOptions.Add(option);
    }
    private void ApplyPremiumMediaFilter()
    {
        var term = (PremiumMediaSearch ?? string.Empty).Trim();
        FilteredPremiumMediaOptions.Clear();
        foreach (var option in AllPremiumMediaOptions.Where(x => Matches(x.SearchText, term))
                     .OrderBy(x => x.Label))
            FilteredPremiumMediaOptions.Add(option);
    }
    private static bool Matches(string value, string term) =>
        string.IsNullOrWhiteSpace(term) || (value ?? string.Empty).Contains(term, StringComparison.OrdinalIgnoreCase);
    private void SelectableFeature_PropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(SelectableFeatureOption.IsSelected))
        {
            if (IsFourSided && sender is SelectableFeatureOption { IsSelected: true } selected &&
                IsHeatReleaseChoice(selected.Key))
            {
                foreach (var alternative in AllFeatureOptions.Where(option => option != selected &&
                    option.IsSelected && IsHeatReleaseChoice(option.Key)))
                    alternative.IsSelected = false;
            }
            SyncSelectedFeaturesFromOptions();
            UpdateStatusForManualSelection();
        }
    }
    private static bool IsHeatReleaseChoice(string key) =>
        key is "active_heat_flex" or "passive_heat_flex" or "heat_release_louver";

    private void SelectablePremiumMedia_PropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(SelectableMediaOption.IsSelected))
        {
            SyncSelectedPremiumMediaFromOptions();
            UpdateStatusForManualSelection();
        }
    }
    private void SyncSelectedFeaturesFromOptions()
    {
        var selectedOptions = AllFeatureOptions.Where(x => x.IsSelected).ToList();

        var selectedKeys = selectedOptions.Select(x => x.Key).ToHashSet(StringComparer.OrdinalIgnoreCase);

        for (var i = SelectedFeatures.Count - 1; i >= 0; i--)
        {
            if (!selectedKeys.Contains(SelectedFeatures[i].Key) ||
                (SelectedFeatures[i].Key == "double_glass" &&
                 selectedOptions.Any(option => option.Key == "double_glass" &&
                                               option.DisplayName != SelectedFeatures[i].DisplayName)))
                SelectedFeatures.RemoveAt(i);
        }

        foreach (var option in selectedOptions.OrderBy(x => x.DisplayName))
        {
            if (SelectedFeatures.Any(x => string.Equals(x.Key, option.Key, StringComparison.OrdinalIgnoreCase)))
                continue;

            SelectedFeatures.Add(new FeatureSelection
            {
                Key = option.Key,
                DisplayName = option.DisplayName,
                PdfDescription = option.PdfDescription
            });
        }

        OnPropertyChanged(nameof(SelectedFeatureSummary));
        OnPropertyChanged(nameof(FeatureDropdownButtonText));
    }
    private void SyncSelectedPremiumMediaFromOptions()
    {
        var selectedOptions = AllPremiumMediaOptions.Where(x => x.IsSelected).ToList();

        var selectedKeys = selectedOptions.Select(x => x.Key).ToHashSet(StringComparer.OrdinalIgnoreCase);

        for (var i = SelectedPremiumMedia.Count - 1; i >= 0; i--)
        {
            if (!selectedKeys.Contains(SelectedPremiumMedia[i].Key))
                SelectedPremiumMedia.RemoveAt(i);
        }

        foreach (var option in selectedOptions.OrderBy(x => x.Label))
        {
            if (SelectedPremiumMedia.Any(x => string.Equals(x.Key, option.Key, StringComparison.OrdinalIgnoreCase)))
                continue;

            SelectedPremiumMedia.Add(
                new MediaSelection { Key = option.Key, DisplayName = option.DisplayName, IsPremium = true });
        }

        OnPropertyChanged(nameof(SelectedPremiumMediaSummary));
        OnPropertyChanged(nameof(PremiumMediaDropdownButtonText));
        OnPropertyChanged(nameof(ChargeableMediaSummary));
    }
    private void SetFeatureSelected(string key, bool isSelected)
    {
        var option =
            AllFeatureOptions.FirstOrDefault(x => string.Equals(x.Key, key, StringComparison.OrdinalIgnoreCase));
        if (option is not null)
            option.IsSelected = isSelected;
    }
    private void SetPremiumMediaSelected(string key, bool isSelected)
    {
        var option =
            AllPremiumMediaOptions.FirstOrDefault(x => string.Equals(x.Key, key, StringComparison.OrdinalIgnoreCase));
        if (option is not null)
            option.IsSelected = isSelected;
    }
    private void ClearFeatureSelections()
    {
        foreach (var option in AllFeatureOptions)
            option.IsSelected = false;
        SyncSelectedFeaturesFromOptions();
    }
    private void ClearPremiumMediaSelections()
    {
        foreach (var option in AllPremiumMediaOptions)
            option.IsSelected = false;
        SyncSelectedPremiumMediaFromOptions();
    }
    private void ClearFeaturesFromDropdown()
    {
        ClearFeatureSelections();
        FeatureSearch = string.Empty;
        UpdateStatusForManualSelection();
    }
    private void ClearPremiumMediaFromDropdown()
    {
        ClearPremiumMediaSelections();
        PremiumMediaSearch = string.Empty;
        UpdateStatusForManualSelection();
    }
    private void ToggleFeature(SelectableFeatureOption? option)
    {
        if (option is null)
            return;
        option.IsSelected = !option.IsSelected;
    }
    private void TogglePremiumMedia(SelectableMediaOption? option)
    {
        if (option is null)
            return;
        option.IsSelected = !option.IsSelected;
    }
    private void RemoveFeature(FeatureSelection? selection)
    {
        if (selection is null)
            return;
        SetFeatureSelected(selection.Key, false);
    }
    private void SelectClassicMedia(SelectableMediaOption? selection)
    {
        if (selection is null)
            return;
        ClassicMediaChoice = selection;
        IsClassicMediaDropdownOpen = false;
    }
    private void SelectAdditionalClassicMedia(SelectableMediaOption? selection)
    {
        if (selection is null)
            return;

        if (ClassicMediaChoice is not null &&
            string.Equals(ClassicMediaChoice.Key, selection.Key, StringComparison.OrdinalIgnoreCase))
        {
            return;
        }

        SetAdditionalClassicMediaSelected(selection.Key, !selection.IsSelected);
    }
    private void RemovePremiumMedia(MediaSelection? selection)
    {
        if (selection is null)
            return;
        SetPremiumMediaSelected(selection.Key, false);
    }
    private void ClearClassicMedia()
    {
        ClassicMediaChoice = null;
    }
    private void ClearAdditionalClassicMedia()
    {
        foreach (var option in AdditionalClassicMediaOptions)
            option.IsSelected = false;

        SelectedAdditionalClassicMedia.Clear();
        _additionalClassicMediaChoice = null;
        AdditionalClassicMediaSearch = string.Empty;

        SyncAdditionalClassicMediaSelectionIndicator();
        OnPropertyChanged(nameof(AdditionalClassicMediaSummary));
        OnPropertyChanged(nameof(AdditionalClassicMediaDropdownButtonText));
        OnPropertyChanged(nameof(ChargeableMediaSummary));
        UpdateStatusForManualSelection();
    }
    private List<MediaSelection> BuildAdditionalClassicMediaSelections() =>
        SelectedAdditionalClassicMedia
            .Select(x => new MediaSelection
            {
                Key = $"additional_classic::{x.Key}",
                DisplayName = x.DisplayName,
                IsPremium = false
            })
            .ToList();
    private List<MediaSelection> CurrentChargeableMediaSelections()
    {
        var media = SelectedPremiumMedia.Select(Clone).ToList();
        media.AddRange(BuildAdditionalClassicMediaSelections());
        return media;
    }
    private void ClearLeadTime()
    {
        LeadTime = string.Empty;
        CustomLeadTime = string.Empty;
        OnPropertyChanged(nameof(LeadTimeDropdownButtonText));
    }
    private void SelectLeadTime(string? value)
    {
        var finalValue = string.IsNullOrWhiteSpace(value) ? CustomLeadTime : value;
        if (string.IsNullOrWhiteSpace(finalValue))
            return;
        LeadTime = finalValue.Trim();
        CustomLeadTime = string.Empty;
        IsLeadTimeDropdownOpen = false;
    }
    private void AddFireplaceToQuote()
    {
        if (string.IsNullOrWhiteSpace(Model))
        {
            StatusMessage = "Choose a style or enter a model code.";
            return;
        }
        var modelIssue = _pickerDimensionIssue.Length > 0 ? _pickerDimensionIssue : ConfigurationIssue(Model, Size, GlassHeight);
        if (modelIssue.Length > 0)
        {
            StatusMessage = modelIssue;
            return;
        }
        if (!TryGetCurrentDiscount(out var discountPercent))
        {
            StatusMessage = DiscountValidationMessage;
            return;
        }

        var label = CurrentFireplaceLabel;
        var value = string.IsNullOrWhiteSpace(LeadTime) ? "TBD" : LeadTime.Trim();

        var fireplace = new FireplaceQuoteDraft
        {
            FireplaceLabel = label,
            Model = ModelForQuotePreservingOdIo(Model, ForceOutdoorVentFreeType(Model, DetectType(Model, Size)), Size,
                                                EffectiveGlassHeight(GlassHeight, Model)),
            Size = Size,
            GlassHeight = EffectiveGlassHeight(GlassHeight, Model),
            Location = FireplaceLocation,
            Quantity = FireplaceQuantity,
            DiscountPercent = discountPercent,
            ProjectName = ProjectName,
            ProjectAddress = Postal,
            LeadTime = value,
            FeaturesSummary = SelectedFeatureSummary,
            ClassicMediaSummary = ClassicMediaSummary,
            PremiumMediaSummary = ChargeableMediaSummary,
            Features = SelectedFeatures.Select(Clone).ToList(),
            PremiumMedia = CurrentChargeableMediaSelections(),
            ClassicMediaKey = ClassicMediaChoice?.Key ?? string.Empty,
            AdditionalClassicMediaKey = JoinAdditionalClassicMediaKeys(SelectedAdditionalClassicMedia)
        };

        if (_editingFireplace is not null)
        {
            var index = Fireplaces.IndexOf(_editingFireplace);
            if (index >= 0)
                Fireplaces[index] = fireplace;
            else
                Fireplaces.Add(fireplace);

            StatusMessage = $"Updated {label} (quantity {FireplaceQuantity}) with lead time {value}.";
            EndFireplaceEdit();
        }
        else
        {
            Fireplaces.Add(fireplace);
            StatusMessage = $"Added {label} (quantity {FireplaceQuantity}) with lead time {value}.";
        }

        InvalidatePricedSnapshot();
        OnPropertyChanged(nameof(FireplaceQuoteSummary));
        UpdateStatusCards();
        ClearCurrentFireplaceInputs();
    }
    private void ClearCurrentFireplaceInputs()
    {
        ValidatePickerSelection(false);
        IsStylePickerOpen = true;
        var canceledEdit = IsEditingFireplace;
        EndFireplaceEdit();
        Model = Size = GlassHeight = FireplaceLocation = string.Empty;
        FireplaceQuantity = 1;
        DiscountPercentText = string.Empty;
        LeadTime = "3-5 Business Days";
        CustomLeadTime = string.Empty;
        ClearFeatureSelections();
        ClearPremiumMediaSelections();
        AdditionalClassicMediaChoice = null;
        ClassicMediaChoice = null;
        FeatureSearch = ClassicMediaSearch = AdditionalClassicMediaSearch = PremiumMediaSearch = string.Empty;
        IsFeatureDropdownOpen = IsClassicMediaDropdownOpen = IsAdditionalClassicMediaDropdownOpen =
            IsPremiumMediaDropdownOpen = IsLeadTimeDropdownOpen = false;
        QuotePreviewRows.Clear();
        ResetSpecLinkReview();
        WorkflowStage = QuoteWorkflowStage.Review;
        NotifyFireplaceContextChanged();
        if (canceledEdit)
            StatusMessage = "Editing canceled. The original fireplace remains on the quote.";
    }

    private void RemoveFireplace(FireplaceQuoteDraft? fireplace)
    {
        if (fireplace is null)
            return;

        var wasEditing = ReferenceEquals(_editingFireplace, fireplace);
        Fireplaces.Remove(fireplace);
        if (wasEditing)
        {
            EndFireplaceEdit();
            ClearCurrentFireplaceInputs();
        }

        InvalidatePricedSnapshot();
        OnPropertyChanged(nameof(FireplaceQuoteSummary));
        StatusMessage = "Fireplace removed from the quote.";
        NotifyFireplaceContextChanged();
    }

    // Loads an already-added fireplace into the builder while keeping the original
    // safely on the quote until Save Changes replaces it.
    private void EditFireplace(FireplaceQuoteDraft? fireplace)
    {
        if (fireplace is null)
            return;

        ValidatePickerSelection(false);
        IsStylePickerOpen = false;
        _editingFireplace = fireplace;
        OnPropertyChanged(nameof(IsEditingFireplace));
        OnPropertyChanged(nameof(AddFireplaceButtonText));
        OnPropertyChanged(nameof(HasPendingNewFireplace));
        OnPropertyChanged(nameof(HasDiscontinuedCommercialSelection));
        OnPropertyChanged(nameof(CanGeneratePreview));
        OnPropertyChanged(nameof(ReadinessText));
        OnPropertyChanged(nameof(ReadyToGenerateDetail));

        Model = fireplace.Model;
        Size = fireplace.Size;
        GlassHeight = fireplace.GlassHeight;
        FireplaceLocation = fireplace.Location;
        FireplaceQuantity = Math.Max(1, fireplace.Quantity);
        DiscountPercentText = fireplace.DiscountPercent.ToString(CultureInfo.CurrentCulture);
        LeadTime = string.IsNullOrWhiteSpace(fireplace.LeadTime) ? "3-5 Business Days" : fireplace.LeadTime;
        if (!string.IsNullOrWhiteSpace(fireplace.ProjectName))
            ProjectName = fireplace.ProjectName;
        if (!string.IsNullOrWhiteSpace(fireplace.ProjectAddress))
            Postal = fireplace.ProjectAddress;

        RefreshSelectionOptions(preserveSelected: false);

        ClearFeatureSelections();
        foreach (var feature in fireplace.Features)
            if (!string.IsNullOrWhiteSpace(feature?.Key))
                SetFeatureSelected(feature.Key, true);

        ClearPremiumMediaSelections();
        foreach (var media in fireplace.PremiumMedia)
        {
            if (string.IsNullOrWhiteSpace(media?.Key))
                continue;
            if (media.Key.StartsWith("additional_classic::", StringComparison.OrdinalIgnoreCase))
                continue; // additional-classic media is restored via AdditionalClassicMediaChoice below
            SetPremiumMediaSelected(media.Key, true);
        }

        ClassicMediaChoice =
            string.IsNullOrWhiteSpace(fireplace.ClassicMediaKey)
                ? null
                : ClassicMediaOptions.FirstOrDefault(
                      x => string.Equals(x.Key, fireplace.ClassicMediaKey, StringComparison.OrdinalIgnoreCase));

        RestoreAdditionalClassicMediaSelections(fireplace.AdditionalClassicMediaKey, fireplace.PremiumMedia);

        WorkflowStage = QuoteWorkflowStage.Review;
        InvalidatePricedSnapshot();
        NotifyFireplaceContextChanged();
        StatusMessage =
            $"Editing {fireplace.FireplaceLabel}. Update the details, then choose Save Changes.";
    }

    private void EndFireplaceEdit()
    {
        if (_editingFireplace is null)
            return;

        _editingFireplace = null;
        OnPropertyChanged(nameof(IsEditingFireplace));
        OnPropertyChanged(nameof(AddFireplaceButtonText));
        OnPropertyChanged(nameof(HasPendingNewFireplace));
        OnPropertyChanged(nameof(HasDiscontinuedCommercialSelection));
        OnPropertyChanged(nameof(CanGeneratePreview));
        OnPropertyChanged(nameof(ReadinessText));
        OnPropertyChanged(nameof(ReadyToGenerateDetail));
    }

    private void InvalidatePricedSnapshot()
    {
        if (_restoringUnfinishedQuote)
            return;

        PreviewProblem = string.Empty;
        _quoteRevision++;
        ResetSpecLinkReview();
        if (_lastRequest is not null || _lastPricedQuote is not null || !string.IsNullOrWhiteSpace(GeneratedPdfPath))
        {
            _lastRequest = null;
            _lastPricedQuote = null;
            GeneratedPdfPath = string.Empty;
            WorkflowStage = QuoteWorkflowStage.Review;
        }


    }

    // Readiness / summary values surfaced to the redesigned build workspace.
    public bool HasFireplacesOnQuote => Fireplaces.Count > 0;
    public bool HasPendingNewFireplace => !IsEditingFireplace && Fireplaces.Count > 0 &&
                                         (!string.IsNullOrWhiteSpace(Model) ||
                                          !string.IsNullOrWhiteSpace(DiscountPercentText));
    public bool HasDiscontinuedCommercialSelection =>
        IsDiscontinuedCommercialModel(Model) ||
        Fireplaces.Any(fireplace => IsDiscontinuedCommercialModel(fireplace.Model));
    private static string ConfigurationIssue(string model, string size, string height)
    {
        if (!FireplaceModelClassifier.TryDecodeFourSided(model, out var skuSize, out var skuHeight))
            return FireplaceModelClassifier.PricingIssue(model);
        return FireplaceModelClassifier.IsFourSidedSize(size) && FireplaceModelClassifier.IsFourSidedHeight(height) &&
               (skuSize.Length == 0 || skuSize == size) && (skuHeight.Length == 0 || skuHeight == height)
            ? string.Empty : FireplaceModelClassifier.FourSidedPricingMessage;
    }

    private string ModelPricingIssue
    {
        get
        {
            if (_pickerDimensionIssue.Length > 0)
                return _pickerDimensionIssue;
            if (!string.IsNullOrWhiteSpace(Model) && ConfigurationIssue(Model, Size, GlassHeight) is { Length: > 0 } issue)
                return issue;
            return Fireplaces.Select(fireplace => ConfigurationIssue(fireplace.Model, fireplace.Size, fireplace.GlassHeight))
                .FirstOrDefault(message => message.Length > 0) ?? string.Empty;
        }
    }
    public bool CanGeneratePreview => CanEditQuote && !IsEditingFireplace && !HasPendingNewFireplace && !HasInvalidDiscount &&
                                      ModelPricingIssue.Length == 0 &&
                                      (Fireplaces.Count > 0 || !string.IsNullOrWhiteSpace(Model));
    public string ReadinessText => _pickerDimensionIssue.Length > 0 ? _pickerDimensionIssue
                                       : HasPreviewProblem ? "Quote needs attention"
                                       : ModelPricingIssue == FireplaceModelClassifier.FourSidedPricingMessage ? "Check Four-Sided dimensions"
                                       : ModelPricingIssue == FireplaceModelClassifier.UnknownModelMessage ? "Enter a recognized fireplace model"
                                       : HasInvalidDiscount ? "Correct the fireplace discount to continue"
                                       : HasDiscontinuedCommercialSelection
                                       ? "Commercial fireplace models are discontinued"
                                       : IsEditingFireplace ? "Save fireplace changes to continue"
                                       : HasPendingNewFireplace ? "Add the current fireplace to continue"
                                       : CanGeneratePreview ? "Draft ready to preview"
                                                            : "Add a fireplace to continue";
    public string ReadyToGenerateDetail =>
        _pickerDimensionIssue.Length > 0 ? "Choose an available dimension or enter it directly."
        : ModelPricingIssue is { Length: > 0 } issue ? issue
        : HasInvalidDiscount ? DiscountValidationMessage
        : HasDiscontinuedCommercialSelection ? "Remove the discontinued Commercial fireplace"
        : IsEditingFireplace ? "The saved card stays unchanged until you save."
        : HasPendingNewFireplace ? "Choose Add Fireplace or Clear current."
        : HasCurrentCard && !HasFireplacesOnQuote ? "Preview includes the current fireplace."
        : TotalSavedFireplaceQuantity == 1 ? "1 fireplace on quote"
        : TotalSavedFireplaceQuantity > 1 ? $"{TotalSavedFireplaceQuantity} fireplaces on quote"
                               : "Choose a style or enter a model code.";
    // The first fireplace can be previewed without first saving it as a separate row.
    public bool HasCurrentCard => !string.IsNullOrWhiteSpace(Model) && !IsEditingFireplace;
    public bool IsQuoteEmpty => !HasFireplacesOnQuote && !HasCurrentCard;
    public string CurrentCardStatus => HasFireplacesOnQuote ? "NOT ADDED" : "CURRENT FIREPLACE";
    public string FireplaceCountText => (HasCurrentCard && !HasFireplacesOnQuote
        ? FireplaceQuantity : TotalSavedFireplaceQuantity).ToString();
    public bool ShowDiscountTerms => !string.IsNullOrWhiteSpace(DiscountPercentText) ||
                                     !string.IsNullOrWhiteSpace(DiscountTerms) || Fireplaces.Any(fp => fp.HasDiscount);
    private int TotalSavedFireplaceQuantity => Fireplaces.Sum(fireplace => Math.Max(1, fireplace.Quantity));
    private void UpdateStatusForManualSelection()
    {
        InvalidatePricedSnapshot();
        var count = SelectedFeatures.Count + SelectedPremiumMedia.Count + SelectedAdditionalClassicMedia.Count +
                    (ClassicMediaChoice is null ? 0 : 1);

        StatusMessage =
            count == 0 ? "No manual selections yet." : $"{count} quote selection(s) ready for pricing review.";
        UpdateStatusCards();
    }
    private void UpdateStatusCards()
    {
        var type = ForceOutdoorVentFreeType(Model, DetectType(Model, Size));
        var glassRequired = type is not FireplaceType.Traditional and not FireplaceType.Large;
        var hasChargeableMedia = SelectedPremiumMedia.Count > 0 || SelectedAdditionalClassicMedia.Count > 0;

        SetStatusCard("Fireplace Model",
                      string.IsNullOrWhiteSpace(Model) ? QuoteFlowStepState.Pending : QuoteFlowStepState.Complete,
                      string.IsNullOrWhiteSpace(Model) ? "Model missing." : Model);
        SetStatusCard("Fireplace Size",
                      string.IsNullOrWhiteSpace(Size) ? QuoteFlowStepState.Pending : QuoteFlowStepState.Complete,
                      string.IsNullOrWhiteSpace(Size) ? "Size missing." : Size);
        SetStatusCard("Fireplace Glass Height",
                      (!glassRequired || !string.IsNullOrWhiteSpace(GlassHeight)) ? QuoteFlowStepState.Complete
                                                                                  : QuoteFlowStepState.Pending,
                      !glassRequired ? "Not required for this type."
                      : string.IsNullOrWhiteSpace(GlassHeight) ? "Glass height missing."
                                                               : GlassHeight);
        SetStatusCard("Additional Features",
                      SelectedFeatures.Count > 0 ? QuoteFlowStepState.Complete : QuoteFlowStepState.Pending,
                      SelectedFeatures.Count > 0 ? SelectedFeatureSummary : "No features selected.");
        SetStatusCard("Classic Media",
                      ClassicMediaChoice is not null ? QuoteFlowStepState.Complete : QuoteFlowStepState.Pending,
                      ClassicMediaChoice is not null ? ClassicMediaSummary : "No classic media selected.");
        SetStatusCard("Premium Media", hasChargeableMedia ? QuoteFlowStepState.Complete : QuoteFlowStepState.Pending,
                      hasChargeableMedia ? ChargeableMediaSummary : "No premium media selected.");
    }
    private void SetStatusCard(string name, QuoteFlowStepState state, string detail)
    {
        var card = StatusCards.FirstOrDefault(x => string.Equals(x.Name, name, StringComparison.OrdinalIgnoreCase));
        if (card is null)
            return;
        card.State = state;
        card.Detail = detail;
    }
    private void NotifyFireplaceContextChanged()
    {
        InvalidatePricedSnapshot();
        OnPropertyChanged(nameof(CurrentFireplaceLabel));
        OnPropertyChanged(nameof(CurrentFireplaceHeading));
        OnPropertyChanged(nameof(IsFourSided));
        OnPropertyChanged(nameof(ClassicMediaDropdownButtonText));
        OnPropertyChanged(nameof(AdditionalClassicMediaDropdownButtonText));
        OnPropertyChanged(nameof(PremiumMediaDropdownButtonText));
        OnPropertyChanged(nameof(CurrentFireplaceLeadTimePreview));
        OnPropertyChanged(nameof(HasFireplacesOnQuote));
        OnPropertyChanged(nameof(HasPendingNewFireplace));
        OnPropertyChanged(nameof(HasDiscontinuedCommercialSelection));
        OnPropertyChanged(nameof(CanGeneratePreview));
        OnPropertyChanged(nameof(ReadinessText));
        OnPropertyChanged(nameof(ReadyToGenerateDetail));
        OnPropertyChanged(nameof(FireplaceCountText));
        OnPropertyChanged(nameof(HasCurrentCard));
        OnPropertyChanged(nameof(CurrentCardStatus));
        OnPropertyChanged(nameof(IsQuoteEmpty));
        OnPropertyChanged(nameof(ShowDiscountTerms));
        AddFireplaceCommand?.NotifyCanExecuteChanged();
        OnPropertyChanged(nameof(HasInvalidDiscount));
        OnPropertyChanged(nameof(DiscountValidationMessage));
        OnPropertyChanged(nameof(CanCreateGmailDraft));
        OnPropertyChanged(nameof(GmailDraftRequirementText));
        NextToPreviewCommand?.NotifyCanExecuteChanged();
        CreateDraftCommand?.NotifyCanExecuteChanged();
        UpdateStatusCards();
    }
    private static string CreateFreshQuotePdfPath(QuoteRequest request, PricedQuoteResult priced)
    {
        var runDirectory =
            Path.Combine(GetQuoteTempDirectory(), "preview-" + DateTime.Now.ToString("yyyyMMdd-HHmmssfff"));

        Directory.CreateDirectory(runDirectory);

        return Path.Combine(runDirectory, BuildQuotePdfFileName(request, priced));
    }
    private static string BuildQuotePdfFileName(QuoteRequest request, PricedQuoteResult priced)
    {
        var fireplaces = (priced.Fireplaces ?? new List<PricedFireplaceQuote>()).ToList();

        if (fireplaces.Count >= 5)
            return AppendCustomerNameToPdfFileName("Flare Fireplaces Quote - Multiple Fireplaces.pdf",
                                                   request.ClientName);

        if (fireplaces.Count == 0)
        {
            var fallbackModel = CompactFireplaceModelForFileName(FirstNonBlank(request.Model, "Fireplace"));
            return AppendCustomerNameToPdfFileName(
                $"Flare Fireplace Quote - {SafeFileNamePart(fallbackModel)}.pdf", request.ClientName);
        }

        var modelNames = new List<string>();

        for (var i = 0; i < fireplaces.Count; i++)
        {
            var modelName = BuildCompactFireplaceModelName(fireplaces[i]);

            if (string.IsNullOrWhiteSpace(modelName))
                modelName = $"Fireplace{i + 1}";

            modelNames.Add(modelName);
        }

        var title = fireplaces.Sum(fireplace => Math.Max(1, fireplace.Quantity)) == 1
                        ? "Flare Fireplace Quote"
                        : "Flare Fireplaces Quote";

        var modelPart = fireplaces.Count == 1 ? modelNames[0] : JoinModelNamesForFileName(modelNames);

        return AppendCustomerNameToPdfFileName($"{title} - {SafeFileNamePart(modelPart)}.pdf", request.ClientName);
    }

    private static string AppendCustomerNameToPdfFileName(string fileName, string? customerName)
    {
        var safeCustomerName = SafeFileNamePart(customerName ?? string.Empty);
        if (string.IsNullOrWhiteSpace(safeCustomerName))
            return fileName;

        var baseName = Path.GetFileNameWithoutExtension(fileName);
        return $"{baseName} - {safeCustomerName}.pdf";
    }

    private static string BuildCompactFireplaceModelName(PricedFireplaceQuote pricedFireplace)
    {
        var rawModel = FirstNonBlank(pricedFireplace.ModelNumber, pricedFireplace.Model, pricedFireplace.FireplaceLabel,
                                     pricedFireplace.Description, "Fireplace");

        return CompactFireplaceModelForFileName(rawModel);
    }

    private static string CompactFireplaceModelForFileName(string value)
    {
        var safe = SafeFileNamePart(value);

        if (string.IsNullOrWhiteSpace(safe))
            return string.Empty;

        return System.Text.RegularExpressions.Regex.Replace(safe, @"[\s\-_]+", string.Empty).ToUpperInvariant();
    }

    private static string JoinModelNamesForFileName(List<string> modelNames)
    {
        if (modelNames.Count == 0)
            return "Multiple Fireplaces";

        if (modelNames.Count == 1)
            return modelNames[0];

        if (modelNames.Count == 2)
            return $"{modelNames[0]} and {modelNames[1]}";

        return string.Join(", ", modelNames);
    }

    private void ApplyPassageDefaultsForModel(string? model)
    {
        if (!IsPassageModel(model))
            return;

        if (!string.Equals(Size, "30", StringComparison.OrdinalIgnoreCase))
            Size = "30";

        if (!string.Equals(NormalizeGlassHeightAlias(GlassHeight), "60", StringComparison.OrdinalIgnoreCase))
            GlassHeight = "60";
    }
    private static bool IsDiscontinuedCommercialModel(string? value) =>
        FireplaceModelClassifier.IsDiscontinuedCommercialModel(value);

    private static bool RequestContainsDiscontinuedCommercialModel(QuoteRequest request)
    {
        return IsDiscontinuedCommercialModel(request.Model) ||
               request.Fireplaces.Any(fireplace => IsDiscontinuedCommercialModel(fireplace.Model));
    }

    private static bool LooksLikeCompleteFireplaceCode(string? value)
    {
        var compact = Regex.Replace(value ?? string.Empty, @"[^A-Za-z0-9]", string.Empty).ToUpperInvariant();

        return Regex.IsMatch(compact, @"^(?:DV)?ST\d{2,3}(?:EH|E|H|R)?(?:OD|IO)$") ||
               Regex.IsMatch(compact, @"^DV(?:FF|ST|LC|RC|DC|RD)\d{2,3}(?:EH|E|H|R)$") ||
               Regex.IsMatch(compact, @"^(?:VFFF|VFST|VFLC|VFRC|VFDC|VFF|VST|VLC|VRC|VDC)\d{2,3}(?:EH|H|R)?$") ||
               Regex.IsMatch(compact, @"^LDV(?:FF|LC|RC|DC)\d{3}H?$") ||
               Regex.IsMatch(compact, @"^(?:DVTRA|TRA|TR)\d{2,3}$") ||
               Regex.IsMatch(compact, @"^(?:FLARE)?(?:TRABON|TRBON|BONTR|BONTRA)(?:42|46)$") ||
               compact is "DVPAFF" or "DVPAST";
    }

    private static bool IsPassageModel(string? value)
    {
        var compact = Regex.Replace(value ?? string.Empty, @"[^A-Za-z0-9]+", string.Empty).ToUpperInvariant();

        return compact.Equals("FFPASS", StringComparison.OrdinalIgnoreCase) ||
               compact.Equals("PASSFF", StringComparison.OrdinalIgnoreCase) ||
               compact.Equals("STPASS", StringComparison.OrdinalIgnoreCase) ||
               compact.Equals("PASSST", StringComparison.OrdinalIgnoreCase) ||
               Regex.IsMatch(compact, @"^STPASS(OD|IO)$", RegexOptions.IgnoreCase);
    }
    private static bool IsSeeThroughPassageModel(string? value)
    {
        var compact = Regex.Replace(value ?? string.Empty, @"[^A-Za-z0-9]+", string.Empty).ToUpperInvariant();

        return compact.Equals("STPASS", StringComparison.OrdinalIgnoreCase) ||
               compact.Equals("PASSST", StringComparison.OrdinalIgnoreCase) ||
               Regex.IsMatch(compact, @"^STPASS(OD|IO)$", RegexOptions.IgnoreCase);
    }

    private static string PassageCanonicalModelCode(string? value) => IsSeeThroughPassageModel(value) ? "STPASS"
                                                                                                      : "FFPASS";

    private void ApplyModelGlassHeightHint(string? model)
    {
        var hint = IsPassageModel(model) ? "60" : ExtractGlassHeightFromModelCode(model);

        if (string.IsNullOrWhiteSpace(hint))
            return;

        if (!string.Equals(NormalizeGlassHeightAlias(_glassHeight), hint, StringComparison.OrdinalIgnoreCase))
            GlassHeight = hint;
    }
    private static string EffectiveGlassHeight(string? glassHeight, string? model)
    {
        if (IsPassageModel(model))
            return "60";

        return FirstNonBlank(NormalizeGlassHeightAlias(glassHeight), ExtractGlassHeightFromModelCode(model));
    }

    private static string NormalizeGlassHeightAlias(string? value)
    {
        var text = (value ?? string.Empty).Trim();
        if (string.IsNullOrWhiteSpace(text))
            return string.Empty;

        var number = System.Text.RegularExpressions.Regex.Match(text, @"\d+").Value;
        if (!string.IsNullOrWhiteSpace(number))
            return number;

        // Check EH before H so 30\" glass is never accidentally parsed as 24\".
        if (System.Text.RegularExpressions.Regex.IsMatch(text, @"(?i)^\s*EH?\s*$"))
            return "30";
        if (System.Text.RegularExpressions.Regex.IsMatch(text, @"(?i)^\s*H\s*$"))
            return "24";
        if (System.Text.RegularExpressions.Regex.IsMatch(text, @"(?i)^\s*R\s*$"))
            return "16";

        return text;
    }
    private static string ExtractIndoorOutdoorSeeThroughModelCode(string? value)
    {
        var text = value ?? string.Empty;
        if (string.IsNullOrWhiteSpace(text))
            return string.Empty;

        // Keep token boundaries. Compacting an entire email turns "questions" into an STIO match.
        var match = Regex.Match(text, @"\bST[\p{Pd} \t_]*(?:PASS[\p{Pd} \t_]*)?(?:OD|IO)\b",
            RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
        return Regex.Replace(match.Value, @"[^A-Za-z0-9]+", string.Empty).ToUpperInvariant();
    }

    private static string ModelForQuotePreservingOdIo(string? model, FireplaceType type, string? size,
                                                      string? glassHeight)
    {
        model = FireplaceModelClassifier.NormalizeCatalogModel(model);
        var odIoModel = ExtractIndoorOutdoorSeeThroughModelCode(model);
        if (!string.IsNullOrWhiteSpace(odIoModel))
            return odIoModel;

        return CanonicalModelForQuote(model, type, size, glassHeight);
    }

    private static string ExtractGlassHeightFromModelCode(string? value)
    {
        if (IsPassageModel(value))
            return "60";

        var text = value ?? string.Empty;
        if (string.IsNullOrWhiteSpace(text))
            return string.Empty;

        // Examples: FF-80-H, FF80H, FF-80-EH, FF80EH, DVDR45R.
        // EH is listed before H so the 30" suffix wins correctly.
        var match = Regex.Match(text, @"(?i)\b[A-Z]{1,10}[-\s]*\d{2,3}[-\s]*(EH|H|R)(?:[-\s]*(OD|IO))?\b");
        return match.Success ? NormalizeGlassHeightAlias(match.Groups[1].Value) : string.Empty;
    }

    private static bool IsNoneSelectedText(string? value)
    {
        var normalized = Regex.Replace(value ?? string.Empty, @"[^A-Za-z0-9]+", " ").Trim().ToLowerInvariant();
        return normalized is "none" or "none selected" or "no classic media selected";
    }

    private static string FirstNonBlank(params string?[] values)
    {
        foreach (var value in values)
        {
            if (!string.IsNullOrWhiteSpace(value))
                return value.Trim();
        }

        return string.Empty;
    }

    private static string SafeFileNamePart(string value)
    {
        var cleaned = value ?? string.Empty;
        foreach (var invalid in Path.GetInvalidFileNameChars())
            cleaned = cleaned.Replace(invalid, ' ');

        cleaned = cleaned.Replace("[", " ").Replace("]", " ").Replace("(", " ").Replace(")", " ");
        cleaned = System.Text.RegularExpressions.Regex.Replace(cleaned, @"\s+", " ").Trim();
        return cleaned.Length > 80 ? cleaned[..80].Trim() : cleaned;
    }

    internal static void CleanOldTemporaryQuotePdfs()
    {
        try
        {
            var tempDir = GetQuoteTempDirectory();
            if (!Directory.Exists(tempDir))
                return;

            var cutoff = DateTime.UtcNow.AddHours(-2);
            foreach (var directory in Directory.EnumerateDirectories(tempDir, "preview-*",
                                                                     SearchOption.TopDirectoryOnly))
            {
                try
                {
                    var directoryInfo = new DirectoryInfo(directory);
                    if ((directoryInfo.Attributes & FileAttributes.ReparsePoint) != 0)
                        continue;

                    foreach (var file in Directory.EnumerateFiles(directory, "*.pdf", SearchOption.TopDirectoryOnly))
                    {
                        if (TryResolveOwnedTemporaryQuotePdf(tempDir, file, out var ownedPdfPath, out _) &&
                            File.GetLastWriteTimeUtc(ownedPdfPath) < cutoff)
                        {
                            File.Delete(ownedPdfPath);
                        }
                    }

                    if (!Directory.EnumerateFileSystemEntries(directory).Any())
                        Directory.Delete(directory, recursive: false);
                }
                catch
                {
                    // Best-effort cleanup. Never block startup.
                }
            }
        }
        catch
        {
            // Best-effort cleanup. Never block startup.
        }
    }

    private static string GetQuoteTempDirectory()
    {
        return AppPaths.Temp;
    }

    private static bool TryResolveOwnedTemporaryQuotePdf(string tempRoot, string pdfPath, out string fullPdfPath,
                                                         out string previewDirectory)
    {
        fullPdfPath = string.Empty;
        previewDirectory = string.Empty;

        try
        {
            var fullTempRoot = Path.TrimEndingDirectorySeparator(Path.GetFullPath(tempRoot));
            var rootInfo = new DirectoryInfo(fullTempRoot);
            if (!rootInfo.Exists || (rootInfo.Attributes & FileAttributes.ReparsePoint) != 0)
                return false;

            var candidate = Path.GetFullPath(pdfPath);
            if (!string.Equals(Path.GetExtension(candidate), ".pdf", StringComparison.OrdinalIgnoreCase))
                return false;

            var parent = Directory.GetParent(candidate);
            if (parent is null || !parent.Name.StartsWith("preview-", StringComparison.OrdinalIgnoreCase) ||
                parent.Parent is null ||
                !string.Equals(Path.TrimEndingDirectorySeparator(parent.Parent.FullName), fullTempRoot,
                               StringComparison.OrdinalIgnoreCase) ||
                (parent.Attributes & FileAttributes.ReparsePoint) != 0)
            {
                return false;
            }

            var fileInfo = new FileInfo(candidate);
            if (fileInfo.Exists && (fileInfo.Attributes & FileAttributes.ReparsePoint) != 0)
                return false;

            fullPdfPath = candidate;
            previewDirectory = parent.FullName;
            return true;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or
                                          ArgumentException or NotSupportedException)
        {
            return false;
        }
    }

    private static string SafeForUser(string message)
    {
        var value = (message ?? string.Empty).Replace('\r', ' ').Replace('\n', ' ').Trim();

        var userProfile = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        if (!string.IsNullOrWhiteSpace(userProfile))
            value = value.Replace(userProfile, "%USERPROFILE%", StringComparison.OrdinalIgnoreCase);

        value = System.Text.RegularExpressions.Regex.Replace(value, @"[A-Z]:\\[^\s""]+", "%LOCAL_PATH%",
                                                             System.Text.RegularExpressions.RegexOptions.IgnoreCase);

        value = System.Text.RegularExpressions.Regex.Replace(value, @"[A-Z0-9._%+-]+@[A-Z0-9.-]+\.[A-Z]{2,}", "[email]",
                                                             System.Text.RegularExpressions.RegexOptions.IgnoreCase);

        return string.IsNullOrWhiteSpace(value) ? "Unexpected error." : value;
    }

    private static string InitialGmailStatusText()
    {
        try
        {
            var tokenDir = AppPaths.GmailTokenStore;
            if (Directory.Exists(tokenDir) &&
                Directory.EnumerateFiles(tokenDir, "*", SearchOption.AllDirectories).Any())
                return "Gmail: Connected";
        }
        catch
        {
            // Header status is informational only.
        }

        return "Gmail: Not connected";
    }

    private static string CanonicalModelForQuote(string? model, FireplaceType type, string? size, string? glassHeight)
    {
        var raw = (model ?? string.Empty).Trim();
        if (FireplaceModelClassifier.PricingIssue(raw).Length > 0)
            return raw;
        // preserve style-only OD/IO model code
        if (IsIndoorOutdoorSeeThroughModelCode(raw))
            return Regex.Replace(raw, @"[^A-Za-z0-9]+", string.Empty).ToUpperInvariant();
        var compact = Regex.Replace(raw.ToUpperInvariant(), @"[^A-Z0-9]", string.Empty);
        var sizeDigits = Regex.Match(size ?? string.Empty, @"\d{2,3}").Value;
        var modelSize = Regex.Match(compact, @"\d{2,3}").Value;

        if (IsPassageModel(raw))
            return PassageCanonicalModelCode(raw);

        if (string.IsNullOrWhiteSpace(sizeDigits) && !string.IsNullOrWhiteSpace(modelSize))
            sizeDigits = modelSize;

        if (type == FireplaceType.Traditional && TraditionalFireplaceModel.IsBonfire(raw) &&
            sizeDigits is "42" or "46")
            return $"TRA-BON-{sizeDigits}";

        var suffix = GlassSuffixForCanonicalModel(glassHeight);

        if (FireplaceModelClassifier.IsFourSided(raw))
            return "FS" + sizeDigits + (glassHeight == "16" ? "R" : suffix);

        // Outdoor vent-free full codes must remain outdoor vent-free.
        var existingVentFree = Regex.Match(
            compact,
            @"^(VFFF|VFST|VFLC|VFRC|VFDC|VFF|VST|VLC|VRC|VDC|VF)(\d{2,3})(EH|H|R)?$");
        if (existingVentFree.Success)
        {
            var prefix = existingVentFree.Groups[1].Value switch
            {
                "VFST" => "VST",
                "VFLC" => "VLC",
                "VFRC" => "VRC",
                "VFDC" => "VDC",
                "VFFF" or "VF" => "VFF",
                var value => value
            };
            var existingSize = existingVentFree.Groups[2].Value;
            var existingSuffix = existingVentFree.Groups[3].Value;

            return prefix + existingSize + FirstNonBlank(suffix, existingSuffix);
        }

        if (type is FireplaceType.Outdoor or FireplaceType.OutdoorSeeThrough)
        {
            var prefix = OutdoorVentFreePrefix(raw, compact, type);

            if (!string.IsNullOrWhiteSpace(prefix) && !string.IsNullOrWhiteSpace(sizeDigits))
                return prefix + sizeDigits + suffix;
        }

        var indoorPrefix = IndoorPrefix(raw, compact, type);

        if (!string.IsNullOrWhiteSpace(indoorPrefix) && !string.IsNullOrWhiteSpace(sizeDigits))
            return indoorPrefix + sizeDigits + suffix;

        return raw;
    }

    private static string GlassSuffixForCanonicalModel(string? glassHeight)
    {
        var glass = NormalizeGlassHeightAlias(glassHeight);

        return glass switch
        {
            "30" => "EH",
            "24" => "H",
            _ => string.Empty
        };
    }

    private static string OutdoorVentFreePrefix(string raw, string compact, FireplaceType type)
    {
        // Specific Vent Free styles must win before the generic VF/VFF fallback.
        if (compact.StartsWith("VFST") || compact.StartsWith("VST"))
            return "VST";
        if (compact.StartsWith("VFLC") || compact.StartsWith("VLC"))
            return "VLC";
        if (compact.StartsWith("VFRC") || compact.StartsWith("VRC"))
            return "VRC";
        if (compact.StartsWith("VFDC") || compact.StartsWith("VDC"))
            return "VDC";
        if (compact.StartsWith("VFFF") || compact.StartsWith("VFF") || compact.StartsWith("VF"))
            return "VFF";

        var text = NormalizeModelForRules(raw);

        if (type == FireplaceType.OutdoorSeeThrough || text.Contains("see through") || text.Contains("see-through"))
            return "VST";

        if (text.Contains("left corner"))
            return "VLC";
        if (text.Contains("right corner"))
            return "VRC";
        if (text.Contains("double corner"))
            return "VDC";

        return type == FireplaceType.Outdoor ? "VFF" : string.Empty;
    }

    private static string IndoorPrefix(string raw, string compact, FireplaceType type)
    {
        if (Regex.IsMatch(compact, @"^DV(?:FF|ST|LC|RC|DC|RD)(?:\d{2,3}(?:EH|E|H|R)?)?$"))
            compact = compact[2..];
        if (compact.StartsWith("ST"))
            return "ST";
        if (compact.StartsWith("FF"))
            return "FF";
        if (compact.StartsWith("LC"))
            return "LC";
        if (compact.StartsWith("RC"))
            return "RC";
        if (compact.StartsWith("DC"))
            return "DC";
        if (compact.StartsWith("RD"))
            return "RD";

        var text = NormalizeModelForRules(raw);

        return type switch
        {
            FireplaceType.IndoorSeeThrough or FireplaceType.IndoorOutdoorSeeThrough => "ST",
            FireplaceType.Indoor when text.Contains("left corner") => "LC",
            FireplaceType.Indoor when text.Contains("right corner") => "RC",
            FireplaceType.Indoor when text.Contains("double corner") => "DC",
            FireplaceType.Indoor when text.Contains("room definer") => "RD",
            FireplaceType.Indoor => "FF",
            _ => string.Empty
        };
    }
    private static FireplaceType DetectType(string model, string size = "") =>
        FireplaceModelClassifier.DetectType(model, size);
    private static FeatureSelection Clone(FeatureSelection x) => new()
    {
        Key = x.Key,
        DisplayName = x.DisplayName,
        PdfDescription = x.PdfDescription,
        Msrp = x.Msrp,
        SourceSku = x.SourceSku
    };
    private static MediaSelection Clone(MediaSelection x) => new()
    {
        Key = x.Key,
        DisplayName = x.DisplayName,
        IsPremium = x.IsPremium,
        Msrp = x.Msrp,
        Quantity = x.Quantity
    };

    private static FireplaceType ForceOutdoorVentFreeType(string? model, FireplaceType detectedType)
    {
        var compact = System.Text.RegularExpressions.Regex.Replace(model ?? string.Empty, @"[^A-Za-z0-9]", string.Empty)
                          .ToUpperInvariant();

        var text =
            System.Text.RegularExpressions.Regex.Replace(model ?? string.Empty, @"[\-_]+", " ").ToLowerInvariant();

        // Outdoor Vent Free must win before indoor ST/FF interpretation.
        // Example: VST contains ST, so broad indoor see-through logic can accidentally steal it.
        if (compact.StartsWith("VST") || compact.StartsWith("VFST") || text.Contains("vent free see through") ||
            text.Contains("ventless see through") ||
            (text.Contains("outdoor") && (text.Contains("see through") || text.Contains("see-through"))))
            return FireplaceType.OutdoorSeeThrough;

        if (compact.StartsWith("VFF") || compact.StartsWith("VFFF") || compact.StartsWith("VLC") ||
            compact.StartsWith("VRC") || compact.StartsWith("VDC") || compact.StartsWith("VF") ||
            text.Contains("vent free") || text.Contains("ventless"))
            return FireplaceType.Outdoor;

        return detectedType;
    }
    private static string RecallHistoryPath => AppPaths.RecentQuotesProtectedFile;
    private static string LegacyRecallHistoryPath => AppPaths.RecentQuotesFile;
    private static IReadOnlyList<string> LegacyRecallHistorySourcePaths =>
        AppPaths.LegacyRoots.Select(root => Path.Combine(root, "recent_quotes.json")).ToArray();
    private static readonly ProtectedJsonFileStore RecallHistoryStore =
        new("Recall Quote History");

    private static readonly JsonSerializerOptions RecallHistoryJsonOptions =
        new()
        {
            PropertyNameCaseInsensitive = true,
            WriteIndented = false
        };

    private void LoadRecallHistory()
    {
        try
        {
            RecentQuoteHistory.Clear();

            if (!File.Exists(RecallHistoryPath) && !File.Exists(LegacyRecallHistoryPath))
            {
                CanRecallLastQuote = false;
                return;
            }

            var items = RecallHistoryStore.LoadOrMigrate<List<LastQuoteSnapshot>>(
                            RecallHistoryPath, LegacyRecallHistoryPath, RecallHistoryJsonOptions,
                            LegacyRecallHistorySourcePaths) ?? [];

            foreach (var item in items.Where(item => item is not null)
                         .OrderByDescending(item => item.CreatedAt)
                         .Take(RecallQuoteHistoryLimit))
            {
                RecentQuoteHistory.Add(item);
            }

            _lastCompletedQuoteSnapshot = RecentQuoteHistory.FirstOrDefault();
            CanRecallLastQuote = RecentQuoteHistory.Count > 0;
        }
        catch (Exception ex)
        {
            RecentQuoteHistory.Clear();
            CanRecallLastQuote = false;
            _logger.Warning($"Recall history could not be loaded. ErrorType={ex.GetType().Name}.");
        }
    }

    private void SaveRecallHistory()
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(RecallHistoryPath)!);
            var items = RecentQuoteHistory.Take(RecallQuoteHistoryLimit).ToList();
            RecallHistoryStore.Save(RecallHistoryPath, items, RecallHistoryJsonOptions);

            if (File.Exists(LegacyRecallHistoryPath))
                File.Delete(LegacyRecallHistoryPath);
        }
        catch (Exception ex)
        {
            // Recall history is non-critical, but the failure remains diagnosable without logging customer data.
            _logger.Warning($"Recall history could not be saved. ErrorType={ex.GetType().Name}.");
        }
    }

    private void AddSnapshotToRecallHistory(LastQuoteSnapshot snapshot)
    {
        RecentQuoteHistory.Insert(0, snapshot);

        while (RecentQuoteHistory.Count > RecallQuoteHistoryLimit)
            RecentQuoteHistory.RemoveAt(RecentQuoteHistory.Count - 1);

        _lastCompletedQuoteSnapshot = RecentQuoteHistory.FirstOrDefault();
        CanRecallLastQuote = RecentQuoteHistory.Count > 0;
        SaveRecallHistory();
    }
    private void CaptureLastQuoteForRecall()
    {
        var snapshot = new LastQuoteSnapshot
        {
            Prices = _lastRequest is not null && _lastPricedQuote is { Success: true }
                ? QuotePriceSnapshot.Capture(_lastRequest, _lastPricedQuote) : null,
            RevisedFromQuoteNumber = _recallBaseline?.QuoteNumber ?? string.Empty,
            CreatedAt = DateTimeOffset.Now,
            RawRequest = RawRequest,
            ProjectName = ProjectName,
            ClientName = ClientName,
            Email = Email,
            Phone = Phone,
            Postal = Postal,
            ProjectAddress = Postal,
            InstallDate = InstallDate,
            Model = Model,
            Size = Size,
            GlassHeight = GlassHeight,
            FireplaceLocation = FireplaceLocation,
            FireplaceQuantity = FireplaceQuantity,
            DiscountPercentText = DiscountPercentText,
            DiscountTerms = DiscountTerms,
            LeadTime = LeadTime,
            ClassicMediaKey = ClassicMediaChoice?.Key ?? string.Empty,
            AdditionalClassicMediaKey =
                                                   JoinAdditionalClassicMediaKeys(SelectedAdditionalClassicMedia),
            FeatureKeys = SelectedFeatures.Select(x => x.Key)
                                                                 .Where(x => !string.IsNullOrWhiteSpace(x))
                                                                 .Distinct(StringComparer.OrdinalIgnoreCase)
                                                                 .ToList(),
            PremiumMediaKeys = SelectedPremiumMedia.Select(x => x.Key)
                                                                      .Where(x => !string.IsNullOrWhiteSpace(x))
                                                                      .Distinct(StringComparer.OrdinalIgnoreCase)
                                                                      .ToList(),
            Fireplaces = Fireplaces.Select(CloneFireplaceDraftForRecall).ToList(),
            GeneratedPdfPath = string.Empty
        };

        EnrichRecallSnapshot(snapshot);
        AddSnapshotToRecallHistory(snapshot);
        _useCompletedQuoteForMessages = true;
    }
    private void DeleteGeneratedPdfAfterSuccessfulDraft()
    {
        var pdfPath = GeneratedPdfPath;
        if (string.IsNullOrWhiteSpace(pdfPath))
            return;

        try
        {
            // Only delete a regular PDF directly inside an app-owned preview folder.
            if (!TryResolveOwnedTemporaryQuotePdf(AppPaths.Temp, pdfPath, out var fullPdfPath, out var parent))
                return;

            if (File.Exists(fullPdfPath))
                File.Delete(fullPdfPath);

            if (!string.IsNullOrWhiteSpace(parent) && Directory.Exists(parent) &&
                !Directory.EnumerateFileSystemEntries(parent).Any())
            {
                Directory.Delete(parent, recursive: false);
            }
        }
        catch (Exception ex)
        {
            _logger.Warning("Temporary quote PDF cleanup failed after Gmail draft creation: " +
                            SafeForUser(ex.Message));
        }
    }

    private void ClearQuoteAfterSuccessfulEmail()
    {
        ValidatePickerSelection(false);
        IsRequestCollapsed = false;
        IsRequestSideBySide = false;
        RequestHint = string.Empty;
        ResetStylePicker();
        SetRecallBaseline(null);
        EndFireplaceEdit();
        RawRequest = ProjectName = ClientName = Email = Phone = Postal = InstallDate = Model = Size = GlassHeight =
            FireplaceLocation = string.Empty;
        FireplaceQuantity = 1;
        DiscountPercentText = DiscountTerms = string.Empty;
        LeadTime = "3-5 Business Days";
        Fireplaces.Clear();
        ClearFeatureSelections();
        ClearPremiumMediaSelections();
        AdditionalClassicMediaChoice = null;
        ClassicMediaChoice = null;
        FeatureSearch = ClassicMediaSearch = AdditionalClassicMediaSearch = PremiumMediaSearch = CustomLeadTime =
            string.Empty;
        IsFeatureDropdownOpen = IsClassicMediaDropdownOpen = IsAdditionalClassicMediaDropdownOpen =
            IsPremiumMediaDropdownOpen = IsLeadTimeDropdownOpen = false;
        QuotePreviewRows.Clear();
        ResetSpecLinkReview();
        WorkflowStage = QuoteWorkflowStage.Review;
        GeneratedPdfPath = string.Empty;
        _lastRequest = null;
        _lastPricedQuote = null;
        NotifyFireplaceContextChanged();
        OnPropertyChanged(nameof(FireplaceQuoteSummary));
        UpdateStatusCards();
        FireplacePhotoPaths.Clear();
        ManualPhotoAttachmentPath = string.Empty;
        ManualUrlToolName = ManualUrlValue = string.Empty;
        SpecLinkValidationMessage = string.Empty;
        ClearUnfinishedQuote();
    }
    private void RecallLastQuote()
    {
        RecallQuote(RecentQuoteHistory.FirstOrDefault() ?? _lastCompletedQuoteSnapshot);
    }

    private void RecallQuote(object? value)
    {
        EndFireplaceEdit();
        var snapshot = value as LastQuoteSnapshot ?? _lastCompletedQuoteSnapshot;

        if (snapshot is null)
        {
            StatusMessage = "No completed quote is available to recall yet.";
            CanRecallLastQuote = false;
            return;
        }

        ValidatePickerSelection(false);
        IsStylePickerOpen = string.IsNullOrWhiteSpace(snapshot.Model);
        RawRequest = snapshot.RawRequest;
        ProjectName = snapshot.ProjectName;
        ClientName = snapshot.ClientName;
        Email = snapshot.Email;
        Phone = snapshot.Phone;
        Postal = FirstNonBlank(snapshot.ProjectAddress, snapshot.Postal);
        InstallDate = snapshot.InstallDate;
        Model = snapshot.Model;
        Size = snapshot.Size;
        GlassHeight = snapshot.GlassHeight;
        FireplaceLocation = snapshot.FireplaceLocation;
        FireplaceQuantity = Math.Max(1, snapshot.FireplaceQuantity);
        DiscountPercentText = snapshot.DiscountPercentText;
        DiscountTerms = snapshot.DiscountTerms;
        LeadTime = string.IsNullOrWhiteSpace(snapshot.LeadTime) ? "3-5 Business Days" : snapshot.LeadTime;

        RefreshSelectionOptions(preserveSelected: false);

        ClearFeatureSelections();
        foreach (var key in snapshot.FeatureKeys)
            SetFeatureSelected(key, true);

        ClearPremiumMediaSelections();
        foreach (var key in snapshot.PremiumMediaKeys)
            SetPremiumMediaSelected(key, true);

        ClassicMediaChoice =
            string.IsNullOrWhiteSpace(snapshot.ClassicMediaKey)
                ? null
                : ClassicMediaOptions.FirstOrDefault(
                      x => string.Equals(x.Key, snapshot.ClassicMediaKey, StringComparison.OrdinalIgnoreCase));

        RestoreAdditionalClassicMediaSelections(snapshot.AdditionalClassicMediaKey);

        Fireplaces.Clear();
        foreach (var fireplace in snapshot.Fireplaces)
            Fireplaces.Add(CloneFireplaceDraftForRecall(fireplace));

        QuotePreviewRows.Clear();
        ResetSpecLinkReview();
        WorkflowStage = QuoteWorkflowStage.Review;
        GeneratedPdfPath = File.Exists(snapshot.GeneratedPdfPath) ? snapshot.GeneratedPdfPath : string.Empty;
        _lastRequest = null;
        _lastPricedQuote = null;

        NotifyFireplaceContextChanged();
        OnPropertyChanged(nameof(FireplaceQuoteSummary));
        UpdateStatusCards();

        _lastCompletedQuoteSnapshot = snapshot;
        StatusMessage =
            $"Recalled quote for {snapshot.DisplayName}. Review it before previewing or creating another draft.";
        RestoreRecallWorkflow(snapshot);
        SetRecallBaseline(snapshot.Prices ?? new QuotePriceSnapshot { QuoteDate = snapshot.CreatedAt.ToLocalTime().ToString("d") });
        ScheduleUnfinishedQuoteSave();
    }

    private static FireplaceQuoteDraft CloneFireplaceDraftForRecall(FireplaceQuoteDraft fireplace)
    {
        return new FireplaceQuoteDraft
        {
            FireplaceLabel = fireplace.FireplaceLabel,
            Model = fireplace.Model,
            Size = fireplace.Size,
            GlassHeight = fireplace.GlassHeight,
            Location = fireplace.Location,
            Quantity = Math.Max(1, fireplace.Quantity),
            DiscountPercent = fireplace.DiscountPercent,
            ProjectName = fireplace.ProjectName,
            ProjectAddress = fireplace.ProjectAddress,
            LeadTime = fireplace.LeadTime,
            FeaturesSummary = fireplace.FeaturesSummary,
            ClassicMediaSummary = fireplace.ClassicMediaSummary,
            PremiumMediaSummary = fireplace.PremiumMediaSummary,
            ClassicMediaKey = fireplace.ClassicMediaKey,
            AdditionalClassicMediaKey = fireplace.AdditionalClassicMediaKey,
            Features = fireplace.Features.Select(Clone).ToList(),
            PremiumMedia = fireplace.PremiumMedia.Select(Clone).ToList()
        };
    }

    public sealed class LastQuoteSnapshot
    {
        public QuotePriceSnapshot? Prices { get; init; }
        public string RevisedFromQuoteNumber { get; init; } = string.Empty;
        public UnfinishedQuoteState? WorkflowState { get; set; }
        public DateTimeOffset CreatedAt { get; init; } = DateTimeOffset.Now;
        public string DisplayName => !string.IsNullOrWhiteSpace(ClientName) ? ClientName
                                     : !string.IsNullOrWhiteSpace(ProjectName)
                                         ? ProjectName
                                         : Fireplaces.FirstOrDefault()?.FireplaceLabel ?? "Last quote";
        public string DisplayDetail => string.IsNullOrEmpty(Prices?.QuoteNumber)
            ? CreatedAt.ToLocalTime().ToString("M/d/yyyy h:mm tt")
            : $"{CreatedAt.ToLocalTime():M/d/yyyy h:mm tt} · {Prices.QuoteNumber}";
        public string RawRequest { get; init; } = string.Empty;
        public string ProjectName { get; init; } = string.Empty;
        public string ClientName { get; init; } = string.Empty;
        public string Email { get; init; } = string.Empty;
        public string Phone { get; init; } = string.Empty;
        public string Postal { get; init; } = string.Empty;
        public string ProjectAddress { get; init; } = string.Empty;
        public string InstallDate { get; init; } = string.Empty;
        public string Model { get; init; } = string.Empty;
        public string Size { get; init; } = string.Empty;
        public string GlassHeight { get; init; } = string.Empty;
        public string FireplaceLocation { get; init; } = string.Empty;
        public int FireplaceQuantity { get; init; } = 1;
        public string DiscountPercentText { get; init; } = string.Empty;
        public string DiscountTerms { get; init; } = string.Empty;
        public string LeadTime { get; init; } = string.Empty;
        public string ClassicMediaKey { get; init; } = string.Empty;
        public string AdditionalClassicMediaKey { get; init; } = string.Empty;
        public List<string> FeatureKeys { get; init; } = [];
        public List<string> PremiumMediaKeys { get; init; } = [];
        public List<FireplaceQuoteDraft> Fireplaces { get; init; } = [];
        public string GeneratedPdfPath { get; init; } = string.Empty;
    }
}

public sealed class SelectableFeatureOption : ObservableObject
{
    private bool _isSelected;
    public SelectableFeatureOption(FeatureOption option)
    {
        Key = option.Key;
        DisplayName = option.DisplayName;
        PdfDescription = option.PdfDescription;
        SearchText = $"{Category} {DisplayName} {string.Join(" ", option.Aliases)}";
    }
    public string SearchText { get; }
    public string PickerLabel => DisplayName.Replace(" Traditional", string.Empty, StringComparison.Ordinal);
    public string Category => Key switch
    {
        "summit_burner" or "double_glass" or "safety_screen" => "Burner and safety barrier",
        "reflective_black_back" or "reflective_black_sides" or "rgb_leds" => "Panels and lighting",
        "passive_heat_flex" or "active_heat_flex" or "heat_release_louver" => "Heat release",
        "power_vent" or "air_intake_louver" or "summer_kit" => "Venting and airflow",
        "analog_wall_timer" => "Controls",
        "reflective_black_interior" => "Reflective interior",
        _ when Key.StartsWith("offset_", StringComparison.Ordinal) => "Offset brick",
        _ when Key.StartsWith("herringbone_", StringComparison.Ordinal) => "Herringbone brick",
        _ => "Other features"
    };
    public string Key
    {
        get;
    }
    public string DisplayName
    {
        get;
    }
    public string PdfDescription
    {
        get;
    }
    public bool IsSelected
    {
        get => _isSelected;
        set => SetProperty(ref _isSelected, value);
    }
}
public sealed class SelectableMediaOption : ObservableObject
{
    private bool _isSelected;
    public SelectableMediaOption(MediaOption option)
    {
        Key = option.Key;
        Label = option.Label;
        DisplayName = option.DisplayName;
        CalculationGroup = option.CalculationGroup;
        SearchText = $"{Category} {Label} {DisplayName} {string.Join(" ", option.Aliases)}";
    }
    public string SearchText { get; }
    public string PickerLabel => Label;
    public string Category => CalculationGroup switch
    {
        "fireglass" or "raindrop_diamonds" => "Glass and diamonds",
        "ceramic_pebbles" or "premium_stones" => "Stones and pebbles",
        "stone_uniform_2" or "stone_uniform_4" or "stone_mixed" => "Stone balls",
        _ => "Logs, branches and embers"
    };
    public string Key
    {
        get;
    }
    public string Label
    {
        get;
    }
    public string DisplayName
    {
        get;
    }
    public string CalculationGroup
    {
        get;
    }
    public bool IsSelected
    {
        get => _isSelected;
        set => SetProperty(ref _isSelected, value);
    }
}

public sealed class UrlVerificationFireplaceCard : ObservableObject
{
    private bool _isSelected;

    public int Index
    {
        get; init;
    }
    public string GroupId { get; init; } = string.Empty;
    public string ModelCode { get; init; } = string.Empty;
    public string FireplaceLocation { get; init; } = string.Empty;
    public string StyleKey { get; init; } = "FF";
    public string StyleLabel { get; init; } = "Front Facing";
    public string UrlHeading { get; init; } = "Fireplace URLs";
    public string ImagePath { get; init; } = "pack://application:,,,/Assets/UrlStyleCards/FF.png";
    public string StatusText { get; init; } = "Valid";
    public string StatusGlyph { get; init; } = "✓";
    public bool IsValid
    {
        get; init;
    }
    public IReadOnlyList<object> Rows { get; init; } = Array.Empty<object>();

    public bool IsSelected
    {
        get => _isSelected;
        set => SetProperty(ref _isSelected, value);
    }
}

public sealed class UrlVerificationRowVm : ObservableObject
{
    private bool _isEditing;
    private string _editingLabel = string.Empty;
    private string _editingUrl = string.Empty;
    private string _validationMessage = string.Empty;
    public bool IsEditing { get => _isEditing; set => SetProperty(ref _isEditing, value); }
    public string EditingLabel { get => _editingLabel; set => SetProperty(ref _editingLabel, value); }
    public string EditingUrl { get => _editingUrl; set => SetProperty(ref _editingUrl, value); }
    public string ValidationMessage { get => _validationMessage; set => SetProperty(ref _validationMessage, value); }
    public SpecLinkDraft? SourceLink { get; init; }
    public string Item { get; init; } = string.Empty;
    public string Url { get; init; } = string.Empty;
    public string StatusText { get; init; } = string.Empty;
    public string StatusGlyph { get; init; } = string.Empty;
    public bool IsValid
    {
        get; init;
    }
    public IReadOnlyList<object> Rows { get; init; } = Array.Empty<object>();
}
public sealed class FireplaceQuoteDraft : ObservableObject
{
    public string FireplaceLabel { get; set; } = string.Empty;
    public string ProjectName { get; set; } = string.Empty;
    public string ProjectAddress { get; set; } = string.Empty;
    public string Model { get; set; } = string.Empty;
    public string Size { get; set; } = string.Empty;
    public string GlassHeight { get; set; } = string.Empty;
    public string Location { get; set; } = string.Empty;
    public int Quantity { get; set; } = 1;
    public decimal DiscountPercent { get; set; }
    public string LeadTime { get; set; } = string.Empty;
    public string FeaturesSummary { get; set; } = string.Empty;
    public string ClassicMediaSummary { get; set; } = string.Empty;
    public string PremiumMediaSummary { get; set; } = string.Empty;
    public string ClassicMediaKey { get; set; } = string.Empty;
    public string AdditionalClassicMediaKey { get; set; } = string.Empty;
    public List<FeatureSelection> Features { get; set; } = [];
    public List<MediaSelection> PremiumMedia { get; set; } = [];
    public string DisplayName
    {
        get
        {
            if (!string.IsNullOrWhiteSpace(Location))
                return Location.Trim();
            if (!string.IsNullOrWhiteSpace(FireplaceLabel))
                return FireplaceLabel.Trim();
            return string.IsNullOrWhiteSpace(Model) ? "Fireplace" : Model.Trim();
        }
    }
    public string LeadTimeLine => $"Lead Time: {LeadTime}";
    public string FeaturesLine => $"Features: {FeaturesSummary}";
    public string ClassicMediaLine => $"Classic Media: {ClassicMediaSummary}";
    public string PremiumMediaLine => $"Premium Media: {PremiumMediaSummary}";
    public string QuantityDisplay => $"Qty {Math.Max(1, Quantity)}";
    public bool HasDiscount => DiscountPercent > 0m;
    public string DiscountDisplay => $"{DiscountPercent:G29}% off base fireplace";
    // Compact "Front Facing · 60 · 16 glass" style line for the summary cards.
    public string DetailLine
    {
        get
        {
            var parts = new List<string>();
            if (!string.IsNullOrWhiteSpace(Model))
                parts.Add(Model.Trim());
            if (!string.IsNullOrWhiteSpace(Size))
                parts.Add(Size.Trim());
            if (!string.IsNullOrWhiteSpace(GlassHeight))
                parts.Add($"{GlassHeight.Trim()} glass");
            return string.Join("  ·  ", parts);
        }
    }
    public bool HasClassicMedia => !string.IsNullOrWhiteSpace(ClassicMediaSummary) &&
                                   !string.Equals(ClassicMediaSummary, "None selected",
                                                  StringComparison.OrdinalIgnoreCase);
}
public sealed class QuotePreviewRow : ObservableObject
{
    public string FireplaceLabel { get; set; } = string.Empty;
    public string FireplaceLocation { get; set; } = string.Empty;
    public int Quantity { get; set; } = 1;
    public string LeadTime { get; set; } = string.Empty;
    public string Features { get; set; } = string.Empty;
    public string ClassicMedia { get; set; } = string.Empty;
    public string PremiumMedia { get; set; } = string.Empty;
    public string BasePrice { get; set; } = string.Empty;
    public string TotalPrice { get; set; } = string.Empty;
}
public sealed class SpecLinkDraft : ObservableObject
{
    private string _url = string.Empty;
    private string _label = string.Empty;
    public string FireplaceGroupId { get; set; } = string.Empty;
    public string FireplaceCode { get; set; } = string.Empty;
    public string FireplaceLocation { get; set; } = string.Empty;
    public string Label { get => _label; set => SetProperty(ref _label, value); }
    public string Url
    {
        get => _url;
        set => SetProperty(ref _url, value);
    }
    public string Status { get; set; } = string.Empty;
}
public enum QuoteWorkflowStage
{
    Review,
    PdfPreview,
    SpecLinks
}
public sealed class QuoteStatusCard : ObservableObject
{
    private string _name = string.Empty;
    private string _detail = string.Empty;
    private QuoteFlowStepState _state = QuoteFlowStepState.Pending;
    public string Name
    {
        get => _name;
        set => SetProperty(ref _name, value);
    }
    public string Detail
    {
        get => _detail;
        set => SetProperty(ref _detail, value);
    }
    public QuoteFlowStepState State
    {
        get => _state;
        set
        {
            if (SetProperty(ref _state, value))
            {
                OnPropertyChanged(nameof(IndicatorFill));
                OnPropertyChanged(nameof(StatusText));
            }
        }
    }
    public string IndicatorFill => State == QuoteFlowStepState.Complete ? "#99CC00" : "#E74B4B";
    public string StatusText => State == QuoteFlowStepState.Complete ? "Complete" : "Needs attention";
}
