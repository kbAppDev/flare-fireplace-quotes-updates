using System.Text.RegularExpressions;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using FlareQuotes.Core.Models;

namespace FlareQuotes.App.ViewModels;

public sealed partial class MainViewModel
{
    public sealed class IndoorStyleChoice(string model, string key, string? label = null) : ObservableObject
    {
        public string Model { get; } = model;
        public string Key { get; } = key;
        public string Name { get; } = label ?? model;
        public string ImagePath => $"pack://application:,,,/Assets/UrlStyleCards/{Key}.png";
        private bool _isSelected;
        public bool IsSelected
        {
            get => _isSelected;
            internal set => SetProperty(ref _isSelected, value);
        }
    }

    public sealed record StyleGroup(string Name, IReadOnlyList<IndoorStyleChoice> Styles);
    public sealed record DimensionChoice(string Value, bool IsSelected)
    {
        public string Name => Value + "\u2033";
    }

    public IReadOnlyList<StyleGroup> StyleGroups { get; } =
    [
        new("Indoor", [
            new("Front Facing", "FF"), new("See Through", "ST"), new("Left Corner", "LC"),
            new("Right Corner", "RC"), new("Double Corner", "DC"), new("Room Definer", "RD"),
            new("Four-Sided", "FS")
        ]),
        new("Passage", [new("FFPASS", "PASS", "Front Facing"), new("STPASS", "PASS", "See Through")]),
        new("Traditional", [new("Traditional Summit", "TR", "Summit"), new("Traditional Bonfire", "TR", "Bonfire")]),
        new("Indoor/Outdoor", [new("STOD", "ST", "See Through"), new("STPASSOD", "PASS", "See Through Passage")]),
        new("Vent Free", [
            new("Outdoor Vent Free Front Facing", "VFF", "Front Facing"),
            new("Outdoor Vent Free See Through", "VST", "See Through"),
            new("Outdoor Vent Free Left Corner", "VLC", "Left Corner"),
            new("Outdoor Vent Free Right Corner", "VRC", "Right Corner"),
            new("Outdoor Vent Free Double Corner", "VDC", "Double Corner")
        ]),
        new("Large", [
            new("Large Front Facing", "FF", "Front Facing"), new("Large Left Corner", "LC", "Left Corner"),
            new("Large Right Corner", "RC", "Right Corner"), new("Large Double Corner", "DC", "Double Corner")
        ])
    ];

    public IReadOnlyList<IndoorStyleChoice> IndoorStyles => StyleGroups[0].Styles;
    public RelayCommand<string> ChooseFourSidedWidthCommand { get; }
    public RelayCommand<string> ChooseFourSidedHeightCommand { get; }
    public RelayCommand<string> ChooseWidthCommand { get; }
    public RelayCommand<string> ChooseGlassCommand { get; }
    public RelayCommand<IndoorStyleChoice> ChooseIndoorStyleCommand { get; }

    private bool _isStylePickerOpen = true;
    private IndoorStyleChoice? _activeStyle;
    private StyleGroup? _activeGroup;
    private StyleGroup? _selectedStyleGroup;
    public StyleGroup SelectedStyleGroup
    {
        get => _selectedStyleGroup ?? StyleGroups[0];
        set
        {
            if (value is not null)
                SetProperty(ref _selectedStyleGroup, value);
        }
    }
    public bool IsStylePickerOpen
    {
        get => _isStylePickerOpen;
        set
        {
            if (value && !_isStylePickerOpen && _activeGroup is not null)
                SelectedStyleGroup = _activeGroup;
            SetProperty(ref _isStylePickerOpen, value);
        }
    }
    public bool HasSelectedStyle => _activeStyle is not null;
    public bool IsTraditionalStyle => _activeStyle?.Key == "TR";
    public string SelectedStyleName => _activeStyle is null ? "Choose a style"
        : _activeGroup == StyleGroups[0] ? _activeStyle.Name
        : $"{_activeGroup?.Name} {_activeStyle.Name}";
    public string SelectedStyleImagePath => _activeStyle?.Key == "FF" && Size == "25"
        ? "pack://application:,,,/Assets/UrlStyleCards/FF25EH.png"
        : _activeStyle?.ImagePath ?? string.Empty;

    public IReadOnlyList<DimensionChoice> WidthChoices { get; private set; } = [];
    public IReadOnlyList<DimensionChoice> GlassChoices { get; private set; } = [];
    public bool HasWidthChoices => WidthChoices.Count > 0;
    public bool HasGlassChoices => GlassChoices.Count > 0;

    // Availability is from the 2027 residential, outdoor and large catalogs.
    // All money still comes from the selected workbook when pricing the quote.
    private static string[] AvailableWidths(IndoorStyleChoice style) => style.Model switch
    {
        "FFPASS" or "STPASS" or "STPASSOD" => ["30"],
        "Traditional Summit" or "Traditional Bonfire" => ["42", "46"],
        "Front Facing" => ["25", "30", "45", "50", "60", "70", "80", "100"],
        "See Through" or "STOD" or "Left Corner" or "Right Corner" or "Double Corner" =>
            ["30", "45", "50", "60", "70", "80", "100"],
        "Room Definer" => ["45", "50", "60", "70", "80", "100"],
        "Four-Sided" => ["50", "60", "70", "80", "100"],
        _ when style.Model.StartsWith("Outdoor ", StringComparison.Ordinal) => ["50", "60", "70", "80", "100"],
        _ when style.Model.StartsWith("Large ", StringComparison.Ordinal) =>
            ["120", "140", "160", "180", "200", "210", "240", "280", "300", "320", "340", "400"],
        _ => []
    };

    private static string[] AvailableHeights(IndoorStyleChoice style, string width)
    {
        if (style.Key == "TR")
            return [];
        if (style.Key == "PASS")
            return ["60"];
        if (style.Model.StartsWith("Large ", StringComparison.Ordinal) || style.Model.StartsWith("Outdoor ", StringComparison.Ordinal))
            return ["16", "24"];
        return width switch
        {
            "25" => ["30"],
            "30" when style.Key is "LC" or "RC" or "DC" => ["24"],
            "30" => ["16", "24"],
            _ => ["16", "24", "30"]
        };
    }

    private void ChooseStyle(IndoorStyleChoice? style)
    {
        if (style is null || !StyleGroups.Any(group => group.Styles.Contains(style)))
            return;
        ApplyPickerSelection(style, Size, GlassHeight);
        IsStylePickerOpen = false;
    }

    private void ChooseDimension(string? value, bool width)
    {
        if (_activeStyle is null || string.IsNullOrEmpty(value) ||
            !(width ? WidthChoices : GlassChoices).Any(item => item.Value == value))
            return;
        ApplyPickerSelection(_activeStyle, width ? value : Size, width ? GlassHeight : value);
    }

    private static string PickerWidth(string? value) =>
        Regex.Match(value ?? string.Empty, @"^\s*(\d+)\s*(?:""|\u2033|in\.?|inches)?\s*$",
            RegexOptions.IgnoreCase | RegexOptions.CultureInvariant).Groups[1].Value;

    private void ApplyPickerSelection(IndoorStyleChoice style, string width, string height)
    {
        // Keep compatible dimensions between styles and fill only fixed dimensions.
        // Set the style label before the dimensions to detach any previously pasted SKU.
        width = PickerWidth(width);
        var widths = AvailableWidths(style);
        width = widths.Length == 1 ? widths[0] : widths.Contains(width) ? width : string.Empty;
        var heights = AvailableHeights(style, width);
        height = heights.Length == 1 ? heights[0] : heights.Contains(height) ? height : string.Empty;
        Model = style.Model;
        Size = width;
        GlassHeight = height;
        ValidatePickerSelection(true);
    }

    private bool _validatePickerDimensions;
    private string _pickerDimensionIssue = string.Empty;

    // Limit stricter checks to active picker selections. Some legacy pasted codes
    // omit the regular-height suffix and still use their original pricing defaults.
    private void ValidatePickerSelection(bool enabled)
    {
        if (_validatePickerDimensions != enabled)
        {
            _validatePickerDimensions = enabled;
            ScheduleUnfinishedQuoteSave();
        }
        var issue = !enabled || string.IsNullOrWhiteSpace(Model) ? string.Empty
            : !HasSelectedStyle ? "Choose a fireplace style"
            : !WidthChoices.Any(item => item.IsSelected) ? "Choose a fireplace width"
            : !IsTraditionalStyle && !GlassChoices.Any(item => item.IsSelected) ? "Choose a glass height"
            : string.Empty;
        if (_pickerDimensionIssue == issue)
            return;
        _pickerDimensionIssue = issue;
        OnPropertyChanged(nameof(CanGeneratePreview));
        OnPropertyChanged(nameof(ReadinessText));
        OnPropertyChanged(nameof(ReadyToGenerateDetail));
        AddFireplaceCommand?.NotifyCanExecuteChanged();
        NextToPreviewCommand?.NotifyCanExecuteChanged();
    }

    private void StylePickerPropertyChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs args)
    {
        if (args.PropertyName == nameof(CanEditQuote))
        {
            ChooseIndoorStyleCommand.NotifyCanExecuteChanged();
            ChooseWidthCommand.NotifyCanExecuteChanged();
            ChooseGlassCommand.NotifyCanExecuteChanged();
            return;
        }
        if (args.PropertyName is not (nameof(Model) or nameof(Size) or nameof(GlassHeight)))
            return;

        var width = PickerWidth(Size);
        var style = ResolvePickerStyle();
        if (style != _activeStyle)
        {
            if (_activeStyle is not null)
                _activeStyle.IsSelected = false;
            _activeStyle = style;
            if (style is not null)
                style.IsSelected = true;
            _activeGroup = StyleGroups.FirstOrDefault(group => style is not null && group.Styles.Contains(style));
            if (_activeGroup is not null)
                SelectedStyleGroup = _activeGroup;
            // Typed codes, restored edits and Auto-fill share the same editor as the cards.
            IsStylePickerOpen = style is null && string.IsNullOrWhiteSpace(Model);
            OnPropertyChanged(nameof(SelectedStyleName));
            OnPropertyChanged(nameof(HasSelectedStyle));
            OnPropertyChanged(nameof(IsTraditionalStyle));
        }
        OnPropertyChanged(nameof(SelectedStyleImagePath));
        var widths = style is null ? [] : AvailableWidths(style);
        var heights = style is null ? [] : AvailableHeights(style, widths.Contains(width) ? width : string.Empty);
        var choices = widths.Select(item => new DimensionChoice(item, width == item)).ToArray();
        if (!WidthChoices.SequenceEqual(choices))
        {
            WidthChoices = choices;
            OnPropertyChanged(nameof(WidthChoices));
            OnPropertyChanged(nameof(HasWidthChoices));
        }
        var glassChoices = heights.Select(item => new DimensionChoice(item, GlassHeight == item)).ToArray();
        if (!GlassChoices.SequenceEqual(glassChoices))
        {
            GlassChoices = glassChoices;
            OnPropertyChanged(nameof(GlassChoices));
            OnPropertyChanged(nameof(HasGlassChoices));
        }
        ValidatePickerSelection(_validatePickerDimensions);
        OnPropertyChanged(nameof(PickerSummary));
        OnPropertyChanged(nameof(ShowWidthRow));
        OnPropertyChanged(nameof(ShowGlassRow));
    }

    private void ResetStylePicker()
    {
        IsStylePickerOpen = true;
        SelectedStyleGroup = StyleGroups[0];
    }

    public bool ShowWidthRow => !string.IsNullOrWhiteSpace(Model) || !string.IsNullOrEmpty(Size) || !string.IsNullOrEmpty(GlassHeight);
    public bool ShowGlassRow => ShowWidthRow && !IsTraditionalStyle;

    private bool HasCompleteSelection => HasSelectedStyle && WidthChoices.Any(item => item.IsSelected) &&
        (IsTraditionalStyle || GlassChoices.Any(item => item.IsSelected)) &&
        ConfigurationIssue(Model, Size, GlassHeight).Length == 0;

    public string PickerSummary => !HasSelectedStyle ? string.Empty
        : !WidthChoices.Any(item => item.IsSelected) ? "Choose a width"
        : IsTraditionalStyle ? $"{PickerWidth(Size)}\u2033 wide"
        : !GlassChoices.Any(item => item.IsSelected) ? $"{PickerWidth(Size)}\u2033 wide  \u00b7  Choose a glass height"
        : $"{PickerWidth(Size)}\u2033 \u00d7 {GlassHeight}\u2033";

    // Read the base SKU and per-unit MSRP using the same workbook and model as preview.
    // No customer information, optional extras, discounts or quantities enter this lookup.
    public async Task<string> GetPickerBasePriceAsync(CancellationToken cancellationToken)
    {
        if (!HasCompleteSelection)
            return string.Empty;
        var request = new QuoteRequest
        {
            Fireplaces = [new FireplaceQuote
            {
                Type = ResolveTypeForQuote(Model, Size, SelectedFeatures),
                Model = ModelForQuotePreservingOdIo(Model, ForceOutdoorVentFreeType(Model, DetectType(Model, Size)),
                    Size, EffectiveGlassHeight(GlassHeight, Model)),
                Size = Size,
                GlassHeight = GlassHeight
            }]
        };
        var result = await _priceBookService.FindBaseModelAsync(request, _settings.PricingFile, cancellationToken);
        var line = result.Row;
        if (!result.Found || line?.Price is not decimal amount)
            return "Check price in preview";
        var price = amount.ToString(amount % 1 == 0 ? "C0" : "C2", System.Globalization.CultureInfo.GetCultureInfo("en-US"));
        return $"{line.Sku}  \u00b7  Base MSRP {price}";
    }

    private IndoorStyleChoice? ResolvePickerStyle()
    {
        if (string.IsNullOrWhiteSpace(Model) || FireplaceModelClassifier.PricingIssue(Model).Length > 0)
            return null;

        var model = FireplaceModelClassifier.NormalizeCatalogModel(Model);
        var compact = Regex.Replace(model, @"[^a-zA-Z0-9]", string.Empty).ToUpperInvariant();
        var type = DetectType(model, Size);
        var styles = StyleGroups.SelectMany(group => group.Styles);
        if (IsFourSided)
            return IndoorStyles.Single(style => style.Key == "FS");
        if (IsPassageModel(model))
        {
            var passage = IsIndoorOutdoorSeeThroughModelCode(model) ? "STPASSOD" : PassageCanonicalModelCode(model);
            return styles.Single(style => style.Model == passage);
        }
        if (type == FireplaceType.Traditional)
            return styles.Single(style => style.Model == (TraditionalFireplaceModel.IsBonfire(model) ? "Traditional Bonfire" : "Traditional Summit"));
        if (type == FireplaceType.IndoorOutdoorSeeThrough || Regex.IsMatch(compact, @"^(?:DV)?ST\d{2,3}(?:EH|E|H|R)?(?:OD|IO)$"))
            return styles.Single(style => style.Model == "STOD");
        if (type is FireplaceType.Outdoor or FireplaceType.OutdoorSeeThrough)
        {
            var outdoor = OutdoorVentFreePrefix(model, compact, type);
            return styles.FirstOrDefault(style => style.Key == outdoor);
        }
        var key = IndoorPrefix(model, compact.StartsWith("LDV", StringComparison.Ordinal) ? compact[3..] : compact,
            type == FireplaceType.Large ? FireplaceType.Indoor : type);
        if (type == FireplaceType.Large)
            return styles.FirstOrDefault(style => style.Model.StartsWith("Large ", StringComparison.Ordinal) && style.Key == key);
        return IndoorStyles.FirstOrDefault(style => style.Key == key);
    }
}
