using System.Reflection;
using System.Text.Json;
using FlareQuotes.App.ViewModels;
using FlareQuotes.Core.Features;
using FlareQuotes.Core.Media;
using FlareQuotes.Core.Parsing;
using FlareQuotes.Core.Security;
using Xunit;

namespace FlareQuotes.Tests.UiRefreshTests;

public sealed partial class MainViewModelUiRefreshTests
{
    [Fact]
    public void FavoritesRoundTripOnlyCatalogChoicesAndLeaveTheNewProjectAlone()
    {
        using var fixture = new FavoriteFixture();
        var original = fixture.Open();
        original.RawRequest = original.ProjectName = original.Email = original.FireplaceLocation = "private-marker";
        original.FireplaceQuantity = 4;
        original.DiscountPercentText = "12";
        original.LeadTime = "private-lead-time";
        original.Model = "DVFS70EH";
        original.AllFeatureOptions.Single(option => option.Key == "double_glass").IsSelected = true;
        original.AllFeatureOptions.Single(option => option.Key == "summit_burner").IsSelected = true;
        original.ClassicMediaChoice = original.ClassicMediaOptions.Single(option => option.Key == "fg_black");
        original.AdditionalClassicMediaChoice = original.AdditionalClassicMediaOptions.Single(option => option.Key == "cp_white");
        original.AllPremiumMediaOptions.Single(option => option.Key == "birchwood").IsSelected = true;

        Assert.True(original.SaveCurrentFavorite(), original.StatusMessage);
        Assert.False(original.SaveCurrentFavorite());
        var saved = new ProtectedJsonFileStore("Fireplace favorites").LoadOrMigrate<JsonElement>(fixture.Path);
        var config = Assert.Single(saved.EnumerateArray());
        Assert.Equal(new[] { "Additional", "Features", "Height", "Included", "Model", "Premium", "Width" },
            config.EnumerateObject().Select(property => property.Name).Order(StringComparer.Ordinal));
        Assert.DoesNotContain("private", config.GetRawText());

        var vm = fixture.Open();
        vm.ProjectName = "New project";
        vm.FireplaceLocation = "Study";
        vm.RawRequest = "A different request";
        var favorite = Assert.Single(vm.Favorites);
        Assert.Contains("Four-Sided", favorite.DisplayName);
        Assert.Contains("Summit Burner", favorite.Details);
        Assert.True(vm.ApplyFavorite(favorite), vm.StatusMessage);
        Assert.Equal("New project", vm.ProjectName);
        Assert.Equal("A different request", vm.RawRequest);
        Assert.Equal("Study", vm.FireplaceLocation);
        Assert.Equal(1, vm.FireplaceQuantity);
        Assert.Empty(vm.DiscountPercentText);
        Assert.NotEqual("private-lead-time", vm.LeadTime);
        Assert.True(vm.IsFourSided);
        Assert.False(vm.IsStylePickerOpen);
        Assert.Equal("70", vm.Size);
        Assert.Equal("30", vm.GlassHeight);
        Assert.Equal(new[] { "double_glass", "summit_burner" }, vm.SelectedFeatures.Select(item => item.Key));
        Assert.Equal("fg_black", vm.ClassicMediaChoice?.Key);
        Assert.Equal("cp_white", Assert.Single(vm.SelectedAdditionalClassicMedia).Key);
        Assert.Equal("birchwood", Assert.Single(vm.SelectedPremiumMedia).Key);
        Assert.True(vm.CanGeneratePreview);
        vm.AddFireplaceCommand.Execute(null);
        Assert.Equal("FS70EH", Assert.Single(vm.Fireplaces).Model);
        Assert.True(vm.RemoveFavorite(favorite));
        Assert.Empty(fixture.Open().Favorites);
        Assert.Single(vm.Fireplaces);
    }

    [Fact]
    public void FavoritesRequireValidDimensionsAndNeverReplaceAPendingOrEditedFireplace()
    {
        using var fixture = new FavoriteFixture();
        var vm = fixture.Open();
        vm.Model = "Front Facing";
        vm.Size = "60";
        Assert.False(vm.SaveCurrentFavorite());
        Assert.False(File.Exists(fixture.Path));
        vm.GlassHeight = "24";
        Assert.True(vm.SaveCurrentFavorite(), vm.StatusMessage);
        var favorite = Assert.Single(vm.Favorites);
        vm.Model = "Left Corner";
        Assert.False(vm.CanApplyFavorite);
        Assert.False(vm.ApplyFavorite(favorite));
        Assert.Equal("Left Corner", vm.Model);
        vm.AddFireplaceCommand.Execute(null);
        var committed = Assert.Single(vm.Fireplaces);
        vm.EditFireplaceCommand.Execute(committed);
        Assert.False(vm.ApplyFavorite(favorite));
        Assert.True(vm.IsEditingFireplace);
        vm.ClearCurrentFireplaceCommand.Execute(null);
        Assert.True(vm.ApplyFavorite(favorite), vm.StatusMessage);
        Assert.Equal("Front Facing", vm.Model);
        Assert.Same(committed, Assert.Single(vm.Fireplaces));
        Assert.True(vm.HasPendingNewFireplace);
    }

    [Theory]
    [InlineData("Traditional Bonfire", "46", "")]
    [InlineData("STPASSOD", "30", "60")]
    [InlineData("Large Double Corner", "160", "24")]
    [InlineData("Outdoor Vent Free Left Corner", "70", "16")]
    public void FavoritesRestoreTheOriginalProductFamily(string model, string width, string glass)
    {
        using var fixture = new FavoriteFixture();
        var vm = fixture.Open();
        var style = vm.StyleGroups.SelectMany(group => group.Styles).Single(choice => choice.Model == model);
        vm.ChooseIndoorStyleCommand.Execute(style);
        vm.ChooseWidthCommand.Execute(width);
        if (glass.Length > 0)
            vm.ChooseGlassCommand.Execute(glass);

        Assert.True(vm.SaveCurrentFavorite(), vm.StatusMessage);
        vm.ClearCurrentFireplaceCommand.Execute(null);
        Assert.True(vm.ApplyFavorite(Assert.Single(vm.Favorites)), vm.StatusMessage);
        Assert.True(style.IsSelected);
        Assert.Equal(width, vm.Size);
        Assert.Equal(glass, vm.GlassHeight);
        Assert.True(vm.CanGeneratePreview);
    }

    [Fact]
    public void UnreadableFavoritesAreNotOverwritten()
    {
        using var fixture = new FavoriteFixture();
        File.WriteAllText(fixture.Path, "unreadable");
        var vm = fixture.Open();
        vm.Model = "DVFS70EH";
        Assert.Empty(vm.Favorites);
        Assert.False(vm.CanSaveFavorite);
        Assert.False(vm.SaveCurrentFavorite());
        Assert.Contains("Could not read", vm.StatusMessage);
        Assert.Equal("unreadable", File.ReadAllText(fixture.Path));
        Assert.True(vm.CanGeneratePreview);
    }

    private sealed class FavoriteFixture : IDisposable
    {
        private readonly DirectoryInfo _directory = Directory.CreateTempSubdirectory("FlareFavorites-");
        public string Path => System.IO.Path.Combine(_directory.FullName, "favorites.dpapi");

        public MainViewModel Open()
        {
            var vm = CreateViewModel(new DefaultQuoteRequestParser(), new FeatureSelectionService(),
                mediaService: new MediaSelectionService());
            typeof(MainViewModel).GetField("_favoritesPath", BindingFlags.NonPublic | BindingFlags.Instance)!
                .SetValue(vm, Path);
            return vm;
        }

        public void Dispose() => _directory.Delete(recursive: true);
    }
}
