using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Input;
using System.Windows.Threading;
using Microsoft.Win32;

namespace Editors.GitManager;

// Mark the checked-out branch independently of the row selected for comparison.
public sealed class SameTarget : IMultiValueConverter
{
    public object Convert(object[] values, Type targetType, object parameter, CultureInfo culture) =>
        values.Length == 2 && values[0] is Target target && target.Equals(values[1]);

    public object[] ConvertBack(object value, Type[] targetTypes, object parameter, CultureInfo culture) =>
        throw new NotSupportedException();
}

// Updating ItemsSource can coerce SelectedItem before WPF has finished resetting
// the list. Reconcile the visible index once binding has settled, using the live value.
internal static class ListSelection
{
    public static void SyncRow(object? sender, DataTransferEventArgs e)
    {
        if (sender is not ListBox list || e.TargetObject != list || e.Property != ListBox.SelectedItemProperty) return;
        if (list.SelectedIndex >= 0 || list.SelectedItem == null) return;
        list.Dispatcher.InvokeAsync(() =>
        {
            if (list.SelectedIndex >= 0 || list.SelectedItem is not { } row) return;
            var index = list.Items.IndexOf(row);
            if (index >= 0) list.SetCurrentValue(ListBox.SelectedIndexProperty, index);
        }, DispatcherPriority.DataBind);
    }
}

public partial class RepositoryView : UserControl
{
    public RepositoryView()
    {
        InitializeComponent();
        TargetList.TargetUpdated += ListSelection.SyncRow;
        FileList.TargetUpdated += ListSelection.SyncRow;
        // Hit testing stops pointer input during load. Keep the focused editor from changing
        // via keyboard or IME without switching the entire view to WPF's disabled palette.
        PreviewKeyDown += (_, e) =>
        {
            if (e.Key != Key.Escape && DataContext is RepositoryModel { Busy: true }) e.Handled = true;
        };
        PreviewTextInput += (_, e) =>
        {
            if (DataContext is RepositoryModel { Busy: true }) e.Handled = true;
        };
    }
}

public partial class ProjectToolsView : UserControl
{
    public ProjectToolsView()
    {
        InitializeComponent();
        ProjectList.TargetUpdated += ListSelection.SyncRow;
    }
}

public partial class RemoteView : UserControl
{
    public RemoteView()
    {
        InitializeComponent();
        RemoteList.TargetUpdated += ListSelection.SyncRow;
        BranchList.TargetUpdated += ListSelection.SyncRow;
        ReviewFiles.TargetUpdated += ListSelection.SyncRow;
    }
}

public partial class ConflictView : UserControl
{
    public ConflictView() => InitializeComponent();
    private void Save(object sender, RoutedEventArgs e)
    {
        if (DataContext is not ConflictDocument doc) return;
        if (doc.HasMarkers)
        {
            Warning.Visibility = Visibility.Visible;
            return;
        }
        Window.GetWindow(this).DialogResult = true;
    }
}

public partial class ChangeList : UserControl
{
    public ChangeList() => InitializeComponent();
}

public partial class CommitReviewView : UserControl
{
    public CommitReviewView() => InitializeComponent();
    private void Confirm(object sender, RoutedEventArgs e)
    {
        if (DataContext is CommitReviewModel review && new Identity(review.Name, review.Email).Valid)
            Window.GetWindow(this).DialogResult = true;
        else
            NeedAuthor.Visibility = Visibility.Visible;
    }
}

public partial class DiffView : UserControl
{
    public DiffView()
    {
        InitializeComponent();
        CommitList.TargetUpdated += ListSelection.SyncRow;
        ChangedFiles.TargetUpdated += ListSelection.SyncRow;
    }
}

public partial class GitPanel : UserControl
{
    // Unsaved tab edits raise no pack event until Save. Only check the editor flag while the panel is visible.
    private readonly DispatcherTimer _editorTimer = new() { Interval = TimeSpan.FromSeconds(1) };

    public GitPanel()
    {
        InitializeComponent();
        _editorTimer.Tick += (_, _) => (DataContext as GitPanelModel)?.UpdateEditorState();
        IsVisibleChanged += (_, _) =>
        {
            _editorTimer.IsEnabled = IsVisible;
            if (Application.Current is not { } app) return;
            app.Activated -= OnActivated;
            if (IsVisible) app.Activated += OnActivated;
        };
    }

    private void OnActivated(object? sender, EventArgs e) => (DataContext as GitPanelModel)?.Refresh();
}

public partial class GitSettingsPage : UserControl
{
    public GitSettingsPage() => InitializeComponent();

    private void Browse(object sender, RoutedEventArgs e)
    {
        var file = new OpenFileDialog { Filter = "Git (git.exe)|git.exe", CheckFileExists = true };
        if (file.ShowDialog(Window.GetWindow(this)) == true && DataContext is GitSettings draft)
            draft.PreferredGit = file.FileName;
    }

    private void Clear(object sender, RoutedEventArgs e)
    {
        if (DataContext is GitSettings draft) draft.PreferredGit = "";
    }
}
