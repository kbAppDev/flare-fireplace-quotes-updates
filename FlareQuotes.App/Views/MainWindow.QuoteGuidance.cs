using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Data;
using System.Windows.Input;
using FlareQuotes.App.ViewModels;

namespace FlareQuotes.App.Views;

// The same labels work in both layouts. A manual edit removes just its own import mark.
public sealed class QuoteFieldMarker : IMultiValueConverter
{
    public object Convert(object[] values, Type targetType, object parameter, CultureInfo culture)
    {
        if (values is not [string field, string next, IReadOnlyList<string> imported])
            return "";
        return next == field ? "Next" : imported.Contains(field) ? "Imported" : "";
    }

    public object[] ConvertBack(object value, Type[] targetTypes, object parameter, CultureInfo culture) =>
        throw new NotSupportedException();
}

public partial class MainWindow
{
    private void ManualTab_Click(object sender, RoutedEventArgs e) => SwitchBuilderView(QuoteBuilderView.Selector);
    private void AutoTab_Click(object sender, RoutedEventArgs e) => SwitchBuilderView(QuoteBuilderView.Request);
    private void SideBySideItem_Click(object sender, RoutedEventArgs e) => SwitchBuilderView(QuoteBuilderView.SideBySide);
    private void StackedItem_Click(object sender, RoutedEventArgs e) => SwitchBuilderView(QuoteBuilderView.Compact);

    private void CompareButton_Click(object sender, RoutedEventArgs e)
    {
        var menu = CompareButton.ContextMenu;
        menu.PlacementTarget = CompareButton;
        menu.IsOpen = true;
    }

    private void SwitchBuilderView(QuoteBuilderView view)
    {
        if (DataContext is not MainViewModel { CanEditQuote: true } vm)
            return;
        vm.BuilderView = view;
        BuilderScroll.ScrollToHome();
        QuoteWorkspacePane.UpdateLayout();
        if (vm.IsAutoView)
            RequestTextBox.Focus();
    }

    private void QuoteWindow_KeyDown(object sender, KeyEventArgs e)
    {
        if (DataContext is not MainViewModel { CanEditQuote: true, WorkflowStage: QuoteWorkflowStage.Review } vm ||
            e.IsRepeat || e.Handled || vm.NextToPreviewCommand.IsRunning || vm.AutoFillCommand.IsRunning)
            return;
        switch (Keyboard.Modifiers, e.Key)
        {
            case (ModifierKeys.Control, Key.V) when Keyboard.FocusedElement is not TextBoxBase &&
                                                   vm.IsQuoteEmpty && vm.RawRequest.Length == 0:
                // Preserve immediate paste on startup without taking Ctrl+V from editable fields.
                FocusQuoteField(vm, nameof(vm.RawRequest));
                if (RequestTextBox.IsKeyboardFocused)
                    RequestTextBox.Paste();
                break;
            case (ModifierKeys.Control, Key.R):
                FocusQuoteField(vm, nameof(vm.RawRequest));
                break;
            case (ModifierKeys.Control, Key.M):
                FocusQuoteField(vm, nameof(vm.Model));
                break;
            case (ModifierKeys.None, Key.F6):
                FocusQuoteField(vm, vm.NextQuoteField);
                break;
            case (ModifierKeys.Control | ModifierKeys.Shift, Key.P):
                // Commit the focused field before evaluating the existing preview command.
                GeneratePreviewButton.Focus();
                if (vm.NextToPreviewCommand.CanExecute(null))
                    vm.NextToPreviewCommand.Execute(null);
                else
                    FocusQuoteField(vm, vm.NextQuoteField);
                break;
            case (ModifierKeys.Control, Key.Z) when Keyboard.FocusedElement is not TextBoxBase &&
                                                   vm.UndoQuoteCommand.CanExecute(null):
                vm.UndoQuoteCommand.Execute(null);
                break;
            default:
                return;
        }
        e.Handled = true;
    }

    private void NextField_Click(object sender, RoutedEventArgs e)
    {
        if (DataContext is MainViewModel vm)
            FocusQuoteField(vm, vm.NextQuoteField);
    }

    private void RequestNotice_Click(object sender, RoutedEventArgs e)
    {
        if (DataContext is MainViewModel vm)
            FocusQuoteField(vm, nameof(vm.RawRequest));
    }

    private void QuoteChecks_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not Button button || DataContext is not MainViewModel vm ||
            !vm.CanEditQuote || vm.HasUnsavedSpecLinkEdits)
            return;

        void Review(MainViewModel.QuoteCheck item)
        {
            if (!vm.CanEditQuote || vm.HasUnsavedSpecLinkEdits || vm.IsEditingFireplace || vm.HasPendingNewFireplace)
                return;
            vm.BackToReviewCommand.Execute(null);
            if (item.SavedUnit is { } unit && vm.Fireplaces.Contains(unit))
                vm.EditFireplaceCommand.Execute(unit);
            FocusQuoteField(vm, item.Field);
        }

        if (vm.QuoteChecks.Count == 1)
        {
            Review(vm.QuoteChecks[0]);
            return;
        }
        var menu = NewMenu(button);
        foreach (var item in vm.QuoteChecks)
        {
            var entry = new MenuItem { Header = item.Message };
            entry.Click += (_, _) => Review(item);
            menu.Items.Add(entry);
        }
        menu.IsOpen = true;
    }

    private void FocusQuoteField(MainViewModel vm, string field)
    {
        if (!vm.CanEditQuote || vm.WorkflowStage != QuoteWorkflowStage.Review)
            return;
        if (field == nameof(vm.RawRequest))
            vm.IsRequestCollapsed = false;
        else if (vm.IsAutoView && field is not (nameof(vm.Email) or nameof(vm.ProjectName)))
            vm.BuilderView = QuoteBuilderView.Selector;
        QuoteWorkspacePane.UpdateLayout();
        FrameworkElement target = field switch
        {
            nameof(vm.RawRequest) => RequestTextBox,
            nameof(vm.Email) => CustomerEmailBox,
            nameof(vm.ProjectName) => ProjectBox,
            nameof(vm.FireplaceLocation) => LocationBox,
            nameof(vm.FireplaceQuantity) => IncreaseFireplaceQuantityButton.IsEnabled
                ? IncreaseFireplaceQuantityButton : DecreaseFireplaceQuantityButton,
            nameof(vm.DiscountPercentText) => DiscountPercentBox,
            nameof(vm.SelectedFeatures) => FeatureDropdownButton,
            nameof(vm.AddFireplaceCommand) => AddFireplaceButton,
            nameof(vm.Size) => FindFirstVisualChild<Button>(WidthOptions) ?? (FrameworkElement)WidthBox,
            nameof(vm.GlassHeight) => FindFirstVisualChild<Button>(GlassOptions) ?? (FrameworkElement)GlassBox,
            nameof(vm.Model) => ModelBox,
            _ => GeneratePreviewButton
        };
        target.BringIntoView();
        target.Focus();
    }

    private static ContextMenu NewMenu(Button owner) =>
        new() { PlacementTarget = owner, Placement = PlacementMode.Bottom, MinWidth = 235 };

    private int _favoriteFeedbackId;
    private async void ShowFavoriteResult(MainViewModel vm)
    {
        var id = ++_favoriteFeedbackId;
        FavoriteFeedback.Text = vm.StatusMessage;
        FavoriteFeedback.Visibility = Visibility.Visible;
        await Task.Delay(TimeSpan.FromSeconds(5));
        if (_favoriteFeedbackId == id)
            FavoriteFeedback.Visibility = Visibility.Collapsed;
    }

    private void Favorites_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not Button button || DataContext is not MainViewModel vm)
            return;
        var favorites = vm.Favorites;
        var menu = NewMenu(button);
        var save = new MenuItem { Header = "Save current configuration", IsEnabled = vm.CanSaveFavorite };
        save.Click += (_, _) =>
        {
            vm.SaveCurrentFavorite();
            ShowFavoriteResult(vm);
        };
        menu.Items.Add(save);
        if (vm.FavoriteHint.Length > 0 && (favorites.Count > 0 || !vm.CanSaveFavorite))
            menu.Items.Add(new MenuItem { Header = vm.FavoriteHint, IsEnabled = false });
        else if (favorites.Count == 0)
            menu.Items.Add(new MenuItem { Header = "No saved configurations yet", IsEnabled = false });

        if (favorites.Count > 0)
        {
            menu.Items.Add(new Separator());
            var remove = new MenuItem { Header = "Remove a favorite" };
            foreach (var favorite in favorites)
            {
                var apply = new MenuItem
                {
                    Header = favorite.DisplayName,
                    ToolTip = favorite.Details,
                    IsEnabled = vm.CanApplyFavorite
                };
                apply.Click += (_, _) =>
                {
                    if (vm.ApplyFavorite(favorite))
                        BuilderScroll.ScrollToHome();
                    ShowFavoriteResult(vm);
                };
                var delete = new MenuItem { Header = favorite.DisplayName, ToolTip = favorite.Details };
                delete.Click += (_, _) =>
                {
                    vm.RemoveFavorite(favorite);
                    ShowFavoriteResult(vm);
                };
                menu.Items.Add(apply);
                remove.Items.Add(delete);
            }
            menu.Items.Add(new Separator());
            menu.Items.Add(remove);
        }
        menu.IsOpen = true;
    }
}
