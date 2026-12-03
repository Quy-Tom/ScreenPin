
using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using ScreenPin.Models;
using ScreenPin.Services;

using KeyEventArgs =
    System.Windows.Input.KeyEventArgs;

using MouseButtonEventArgs =
    System.Windows.Input.MouseButtonEventArgs;

using TextChangedEventArgs =
    System.Windows.Controls.TextChangedEventArgs;

using SelectionChangedEventArgs =
    System.Windows.Controls.SelectionChangedEventArgs;

using ListBoxItem =
    System.Windows.Controls.ListBoxItem;

using ItemsControl =
    System.Windows.Controls.ItemsControl;

using Key = System.Windows.Input.Key;

namespace ScreenPin.Views;

public partial class SourcePickerWindow : Window
{
    private List<CaptureSource> _sources = new();

    public CaptureSource? SelectedSource
    {
        get;
        private set;
    }

    public SourcePickerWindow()
    {
        InitializeComponent();

        LoadSources();

        Loaded += (_, _) =>
        {
            SearchBox.Focus();
        };
    }

    #region Source discovery

    private void LoadSources()
    {
        try
        {
            _sources =
                WindowDiscoveryService.GetWindows();

            ApplyFilter();
        }
        catch (Exception ex)
        {
            System.Windows.MessageBox.Show(
                this,
                ex.Message,
                "Cannot load windows",
                MessageBoxButton.OK,
                MessageBoxImage.Warning);
        }
    }

    #endregion

    #region Search and filtering

    private void ApplyFilter()
    {
        if (WindowList == null ||
            SearchBox == null ||
            SourceCountText == null ||
            EmptyState == null ||
            SelectButton == null)
        {
            return;
        }

        var previousSelection =
            WindowList.SelectedItem as CaptureSource;

        string keyword =
            SearchBox.Text.Trim();

        var filteredSources = _sources
            .Where(source =>
                source.Title.Contains(
                    keyword,
                    StringComparison.OrdinalIgnoreCase)
                ||
                source.ProcessName.Contains(
                    keyword,
                    StringComparison.OrdinalIgnoreCase))
            .ToList();

        WindowList.ItemsSource =
            filteredSources;

        if (previousSelection != null &&
            filteredSources.Contains(previousSelection))
        {
            WindowList.SelectedItem =
                previousSelection;
        }
        else if (filteredSources.Count > 0)
        {
            WindowList.SelectedIndex = 0;
        }

        int count = filteredSources.Count;

        SourceCountText.Text =
            count == 1
                ? "1 available window"
                : $"{count} available windows";

        EmptyState.Visibility =
            count == 0
                ? Visibility.Visible
                : Visibility.Collapsed;

        SelectButton.IsEnabled =
            WindowList.SelectedItem is CaptureSource;
    }

    private void SearchBox_TextChanged(
        object sender,
        TextChangedEventArgs e)
    {
        ApplyFilter();
    }

    private void Refresh_Click(
        object sender,
        RoutedEventArgs e)
    {
        LoadSources();
    }

    #endregion

    #region Selection

    private void WindowList_SelectionChanged(
        object sender,
        SelectionChangedEventArgs e)
    {
        if (SelectButton == null)
            return;

        SelectButton.IsEnabled =
            WindowList.SelectedItem is CaptureSource;
    }

    private void SelectSource()
    {
        if (WindowList.SelectedItem
            is not CaptureSource source)
        {
            return;
        }

        SelectedSource = source;

        DialogResult = true;
    }

    private void Select_Click(
        object sender,
        RoutedEventArgs e)
    {
        SelectSource();
    }

    private void WindowList_MouseDoubleClick(
        object sender,
        MouseButtonEventArgs e)
    {
        if (e.ChangedButton !=
            System.Windows.Input.MouseButton.Left)
        {
            return;
        }

        if (e.OriginalSource is not DependencyObject origin)
            return;

        var item = ItemsControl.ContainerFromElement(
            WindowList,
            origin) as ListBoxItem;

        if (item?.Content is not CaptureSource source)
            return;

        WindowList.SelectedItem = source;

        SelectSource();

        e.Handled = true;
    }

    private void Window_KeyDown(
        object sender,
        KeyEventArgs e)
    {
        if (e.Key == Key.Escape)
        {
            e.Handled = true;

            DialogResult = false;
        }
    }

    #endregion
}
