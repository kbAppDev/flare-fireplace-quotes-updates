using System.IO;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Serialization;
using FlareQuotes.Core.Paths;
using FlareQuotes.Core.Security;

namespace FlareQuotes.App.ViewModels;

public sealed partial class MainViewModel
{
    // Only catalog identities belong in a favorite. Never serialize a quote, user-entered
    // model string, customer, location, quantity, discount or previously calculated price.
    public sealed record FireplaceFavorite(string Model, string Width, string Height,
        IReadOnlyList<string> Features, string Included, IReadOnlyList<string> Additional,
        IReadOnlyList<string> Premium)
    {
        [JsonIgnore] public string DisplayName { get; internal set; } = string.Empty;
        [JsonIgnore] public string Details { get; internal set; } = string.Empty;

        internal bool Matches(FireplaceFavorite other) =>
            Model == other.Model && Width == other.Width && Height == other.Height &&
            Included == other.Included &&
            Features.ToHashSet(StringComparer.Ordinal).SetEquals(other.Features) &&
            Additional.ToHashSet(StringComparer.Ordinal).SetEquals(other.Additional) &&
            Premium.ToHashSet(StringComparer.Ordinal).SetEquals(other.Premium);
    }

    private static readonly ProtectedJsonFileStore FavoriteStore = new("Fireplace favorites");
    private string? _favoritesPath;
    private string FavoritesPath => _favoritesPath ??= Path.Combine(AppPaths.Root, "fireplace_favorites.json.dpapi");
    private bool _favoritesUnavailable;

    // Read on menu open or edit only, including changes made in another open window.
    public IReadOnlyList<FireplaceFavorite> Favorites => ReadFavorites();
    private bool CanUseFavorites => CanEditQuote && WorkflowStage == QuoteWorkflowStage.Review &&
                                    !AutoFillCommand.IsRunning && !NextToPreviewCommand.IsRunning;
    public bool CanSaveFavorite => CanUseFavorites && !_favoritesUnavailable && HasCompleteSelection;
    public bool CanApplyFavorite => CanUseFavorites && !_favoritesUnavailable && !IsEditingFireplace &&
                                    !HasCurrentFireplaceDetails();
    public string FavoriteHint => _favoritesUnavailable ? "Could not read favorites. Your saved file was left unchanged."
        : !CanUseFavorites ? "Finish the current step before using favorites."
        : IsEditingFireplace ? "Save or cancel the current edit before using a favorite."
        : HasCurrentFireplaceDetails() ? "Add or clear the current fireplace before using a favorite."
        : string.Empty;

    public bool SaveCurrentFavorite()
    {
        var items = ReadFavorites();
        if (!CanSaveFavorite || _activeStyle is null)
            return FavoriteResult(false, !CanUseFavorites || _favoritesUnavailable ? FavoriteHint
                : "Choose a supported fireplace style and its dimensions first.");

        var item = new FireplaceFavorite(_activeStyle.Model, PickerWidth(Size), IsTraditionalStyle ? "" : GlassHeight,
            SelectedFeatures.Select(option => option.Key).ToArray(), ClassicMediaChoice?.Key ?? "",
            SelectedAdditionalClassicMedia.Select(option => option.Key).ToArray(),
            SelectedPremiumMedia.Select(option => option.Key).ToArray());
        if (items.Any(item.Matches))
            return FavoriteResult(false, "That configuration is already saved in Favorites.");

        items.Insert(0, item);
        return WriteFavorites(items, $"Saved {SelectedStyleName} to Favorites.");
    }

    public bool RemoveFavorite(FireplaceFavorite favorite)
    {
        var items = ReadFavorites();
        if (!CanUseFavorites || _favoritesUnavailable)
            return FavoriteResult(false, FavoriteHint);
        if (items.RemoveAll(favorite.Matches) == 0)
            return FavoriteResult(false, "This favorite has already been removed.");
        return WriteFavorites(items, "Favorite removed. Your quote is unchanged.");
    }

    public bool ApplyFavorite(FireplaceFavorite favorite)
    {
        if (!CanApplyFavorite)
            return FavoriteResult(false, FavoriteHint);

        var style = StyleGroups.SelectMany(group => group.Styles).FirstOrDefault(s => s.Model == favorite.Model);
        if (style is null || !AvailableWidths(style).Contains(favorite.Width) ||
            (style.Key == "TR" ? favorite.Height.Length != 0 : !AvailableHeights(style, favorite.Width).Contains(favorite.Height)) ||
            ConfigurationIssue(style.Model, favorite.Width, favorite.Height).Length > 0)
            return FavoriteResult(false, "This fireplace size is no longer available. Choose a different favorite.");

        // Rebuild through the same picker, model-specific option filters and pricing path as a manual selection.
        ApplyPickerSelection(style, favorite.Width, favorite.Height);
        IsStylePickerOpen = false;
        foreach (var key in favorite.Features)
            SetFeatureSelected(key, true);
        ClassicMediaChoice = ClassicMediaOptions.FirstOrDefault(option => option.Key == favorite.Included);
        foreach (var key in favorite.Additional)
            SetAdditionalClassicMediaSelected(key, true);
        foreach (var key in favorite.Premium)
            SetPremiumMediaSelected(key, true);

        var complete = SelectedFeatures.Count == favorite.Features.Count &&
                       SelectedPremiumMedia.Count == favorite.Premium.Count &&
                       SelectedAdditionalClassicMedia.Count == favorite.Additional.Count &&
                       (ClassicMediaChoice?.Key ?? "") == favorite.Included;
        return FavoriteResult(true, complete
            ? $"Loaded {favorite.DisplayName}. Review options before previewing."
            : "Loaded the fireplace. Some saved options are no longer available. Review the selections.");
    }

    private List<FireplaceFavorite> ReadFavorites()
    {
        try
        {
            var items = FavoriteStore.LoadOrMigrate<List<FireplaceFavorite>>(FavoritesPath) ?? [];
            foreach (var item in items)
            {
                if (item is null || string.IsNullOrWhiteSpace(item.Model) || item.Width is null || item.Height is null ||
                    item.Features is null || item.Included is null || item.Additional is null || item.Premium is null)
                    throw new InvalidDataException("Incomplete fireplace favorite.");
                DescribeFavorite(item);
            }
            _favoritesUnavailable = false;
            return items;
        }
        catch (Exception error) when (IsFavoriteFileError(error))
        {
            _logger.Warning($"Could not read fireplace favorites. ErrorType={error.GetType().Name}.");
            _favoritesUnavailable = true;
            return [];
        }
    }

    private void DescribeFavorite(FireplaceFavorite item)
    {
        var group = StyleGroups.FirstOrDefault(group => group.Styles.Any(style => style.Model == item.Model));
        var name = group?.Styles.First(style => style.Model == item.Model).Name ?? item.Model;
        if (group is not null && group != StyleGroups[0])
            name = $"{group.Name} {name}";
        item.DisplayName = item.Height.Length == 0 ? $"{name} {item.Width}\u2033"
            : $"{name} {item.Width}\u2033 \u00d7 {item.Height}\u2033";

        var type = ForceOutdoorVentFreeType(item.Model, DetectType(item.Model, item.Width));
        var features = _featureSelectionService.GetAvailableOptions(type, item.Model);
        var classic = _mediaSelectionService.GetClassicMedia(type);
        var premium = _mediaSelectionService.GetPremiumMedia(type, item.Model);
        string ClassicLabel(string key) => classic.FirstOrDefault(option => option.Key == key)?.DisplayName ?? key;
        var descriptions = item.Features.Select(key => features.FirstOrDefault(option => option.Key == key)?.DisplayName ?? key).ToList();
        if (item.Included.Length > 0)
            descriptions.Add($"Included {ClassicLabel(item.Included)}");
        descriptions.AddRange(item.Additional.Select(key => $"Extra {ClassicLabel(key)}"));
        descriptions.AddRange(item.Premium.Select(key => premium.FirstOrDefault(option => option.Key == key)?.DisplayName ?? key));
        item.Details = descriptions.Count == 0 ? "Standard configuration" : string.Join(" \u00b7 ", descriptions);
    }

    private bool WriteFavorites(List<FireplaceFavorite> items, string confirmation)
    {
        try
        {
            FavoriteStore.Save(FavoritesPath, items);
            return FavoriteResult(true, confirmation);
        }
        catch (Exception error) when (IsFavoriteFileError(error))
        {
            _logger.Warning($"Could not save fireplace favorites. ErrorType={error.GetType().Name}.");
            return FavoriteResult(false, "Could not update favorites. Your quote is unchanged.");
        }
    }

    private static bool IsFavoriteFileError(Exception error) =>
        error is IOException or InvalidDataException or UnauthorizedAccessException or CryptographicException or JsonException;

    private bool FavoriteResult(bool success, string message)
    {
        StatusMessage = message;
        return success;
    }
}
