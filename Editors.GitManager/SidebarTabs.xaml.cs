using System.Collections;
using System.Collections.Specialized;
using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Input;
using System.Windows.Threading;
using Shared.Ui.BaseDialogs.PackFileTree;

namespace Editors.GitManager;

internal partial class SidebarTabs : TabControl
{
    private SidebarTabs() => InitializeComponent();

    // v0.81 only offers AddPanel below the tree. Keep that registration for AE's
    // View menu, persisted visibility and fallback on a different host layout.
    internal static void Attach(Window? window, GitPanelModel model)
    {
        if (window?.FindName("PluginPanels") is not TabControl
            { Parent: Grid sidebar, ItemsSource: IList source, DataContext: { } host } lower ||
            source is not INotifyCollectionChanged changes || sidebar.RowDefinitions.Count != 3 ||
            sidebar.Children.Count != 3 || Grid.GetRow(lower) != 2 ||
            sidebar.Children.OfType<GridSplitter>().FirstOrDefault() is not { } splitter || Grid.GetRow(splitter) != 1 ||
            sidebar.Children.OfType<UserControl>().FirstOrDefault() is not
                { Content: PackFileBrowserView { Content: Grid browser } } tree || Grid.GetRow(tree) != 0 ||
            browser.Children.OfType<TextBlock>().FirstOrDefault(t => Grid.GetRow(t) == 0) is not { } title ||
            TypeDescriptor.GetProperties(host)["Panels"]?.GetValue(host) is not IEnumerable panels)
            return;

        // PluginPanelViewModel belongs to AssetEditor.exe, not the shared plugin API.
        var git = panels.Cast<object>().FirstOrDefault(p =>
            TypeDescriptor.GetProperties(p)["Id"]?.GetValue(p) is GitManagerPlugin.Id);
        if (git == null) return;

        var tabs = new SidebarTabs();
        var panel = new GitPanel { DataContext = model, Visibility = Visibility.Collapsed };
        var others = new ListCollectionView(source) { Filter = entry => !ReferenceEquals(entry, git) };
        // Use a private view. Never remove or hide anything in AE's shared collection.
        lower.ItemsSource = others;
        foreach (var child in new FrameworkElement[] { lower, splitter })
            child.SetBinding(VisibilityProperty, new Binding(nameof(HasItems))
                { Source = lower, Converter = new BooleanToVisibilityConverter() });

        sidebar.RowDefinitions.Insert(0, new RowDefinition { Height = GridLength.Auto });
        Grid.SetRow(tree, 1);
        Grid.SetRow(panel, 1);
        Grid.SetRow(splitter, 2);
        Grid.SetRow(lower, 3);
        sidebar.Children.Add(tabs);
        sidebar.Children.Add(panel);

        void Switch()
        {
            bool showGit = tabs.SelectedIndex == 1 && tabs.Visibility == Visibility.Visible;
            tree.Visibility = showGit ? Visibility.Collapsed : Visibility.Visible;
            panel.Visibility = showGit ? Visibility.Visible : Visibility.Collapsed;
        }

        void UpdateLayoutForPanels()
        {
            bool enabled = source.Contains(git);
            bool showing = tabs.Visibility == Visibility.Visible;
            tabs.Visibility = enabled ? Visibility.Visible : Visibility.Collapsed;
            title.Visibility = enabled ? Visibility.Collapsed : Visibility.Visible;
            if (!enabled || !showing) tabs.SelectedIndex = enabled ? 1 : 0;
            // Spanning the empty lower area preserves AE's two-way splitter height
            // binding and the user's chosen size when other panels return.
            int span = lower.HasItems ? 1 : 3;
            Grid.SetRowSpan(tree, span);
            Grid.SetRowSpan(panel, span);
            if (lower.HasItems && lower.SelectedIndex < 0) lower.SelectedIndex = 0;
            Switch();
        }

        // The View menu rebuilds VisiblePanels with Clear followed by multiple Adds.
        // Apply only its final state, before the next layout pass.
        DispatcherOperation? pending = null;
        void OnPanelsChanged(object? sender, NotifyCollectionChangedEventArgs args)
        {
            if (pending?.Status != DispatcherOperationStatus.Pending)
                pending = tabs.Dispatcher.InvokeAsync(UpdateLayoutForPanels, DispatcherPriority.DataBind);
        }
        void OnPreviewKeyDown(object sender, KeyEventArgs e)
        {
            // Let AE's existing Ctrl+Shift+F handler focus and select the search field.
            if (e.Key == Key.F && Keyboard.Modifiers == (ModifierKeys.Control | ModifierKeys.Shift))
                tabs.SelectedIndex = 0;
        }
        tabs.SelectionChanged += (_, _) => Switch();
        changes.CollectionChanged += OnPanelsChanged;
        window.PreviewKeyDown += OnPreviewKeyDown;
        window.Closed += (_, _) =>
        {
            changes.CollectionChanged -= OnPanelsChanged;
            window.PreviewKeyDown -= OnPreviewKeyDown;
            pending?.Abort();
        };
        UpdateLayoutForPanels();
    }
}
