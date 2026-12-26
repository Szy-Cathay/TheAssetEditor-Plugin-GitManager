using System.Windows;
using System.Windows.Controls;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using AssetEditor.Hosting.Plugins;
using Microsoft.Extensions.DependencyInjection;
using Moq;
using Shared.Core.Games;
using Shared.Core.PackFiles;
using Shared.Core.PackFiles.Models;
using Shared.Core.PackFiles.Models.Containers;
using Shared.Core.PackFiles.Utility;
using Shared.Core.Plugins;
using Shared.Core.Services;
using Shared.Core.Settings;
using Shared.Core.ToolCreation;
using Shared.Ui.Common;
using System.Diagnostics;
using System.Reflection;
using System.Windows.Input;
using System.Collections;

namespace Test.GitManager.Host;

// Use the same folder loader and core services as AE. Never open a desktop window or read the user's AE settings.
internal sealed class PreviewApp : Application, IAssetEditorMain
{
    public required IServiceProvider ServiceProvider { get; init; }
}

internal static class Program
{
    [STAThread]
    public static void Main(string[] args)
    {
        if (args.Length != 2) throw new ArgumentException("Pass a plugin directory and an empty preview directory.");
        var output = Path.GetFullPath(args[1]);
        if (Directory.Exists(output) && Directory.EnumerateFileSystemEntries(output).Any()) throw new IOException("Use an empty output folder.");
        Directory.CreateDirectory(output);
        var services = new ServiceCollection();
        var core = new Shared.Core.DependencyInjectionContainer();
        core.ConfigureServices(services);
        new Shared.Ui.DependencyInjectionContainer().ConfigureServices(services);
        services.AddSingleton(new ApplicationSettingsService(Game.Warhammer3));
        var dialogs = new Mock<IMessageDialogs>(MockBehavior.Strict);
        services.AddSingleton(dialogs.Object);
        services.AddSingleton(new Mock<IToolSelectorUiProvider>(MockBehavior.Strict).Object);
        services.AddSingleton<IEditorManager, AssetEditor.Hosting.EditorManager>();
        var loader = new PluginLoader(services, "0.81.0", extensionPoints: core.ExtensionPoints);
        loader.RegisterFolderPlugins(PluginDiscovery.Find([Path.GetFullPath(args[0])]), new HashSet<string>());
        var plugin = loader.Records.Single();
        Console.WriteLine($"{plugin.Id} {plugin.Version} -> AE {plugin.BuiltForVersion}: {plugin.Status} {plugin.Message}");
        if (plugin.Status != PluginStatus.Loaded || plugin.Warnings.Any() || plugin.Id != "git-manager"
            || !plugin.HasSettingsPage || plugin.MenuItems.Count != 4 || plugin.MenuItems.Any(x => x.Menu != "Git")
            || !plugin.MenuItems.Any(x => x.LanguageKey == "GitManager.RemoteTitle")) throw new Exception(string.Join(", ", plugin.Warnings));
        using var provider = services.BuildServiceProvider(new ServiceProviderOptions { ValidateScopes = true });
        var app = new PreviewApp { ServiceProvider = provider };
        SynchronizationContext.SetSynchronizationContext(new DispatcherSynchronizationContext());
        var loc = provider.GetRequiredService<LocalizationManager>();
        loc.LoadLanguage("cn");
        var panel = plugin.Panels.Single();
        var model = provider.GetRequiredService(panel.ViewModelType);
        object? Value(string key) => model.GetType().GetProperty(key)!.GetValue(model);
        void Check(bool condition)
        {
            if (!condition) throw new Exception($"{Value("ProjectName")} {Value("Hint")} {Value("GitTitle")} {Value("Warning")}");
        }
        void Pump(Func<bool> waiting)
        {
            var watch = Stopwatch.StartNew();
            while (waiting())
            {
                if (watch.Elapsed.TotalSeconds > 60) throw new TimeoutException();
                Dispatcher.CurrentDispatcher.Invoke(DispatcherPriority.Background, new Action(() => { }));
                Thread.Sleep(5);
            }
        }
        void Wait()
        {
            Pump(() => Value("Busy") is true);
            Check(Value("Ready") is true);
        }
        void Theme(string name)
        {
            app.Resources.MergedDictionaries.Clear();
            foreach (var file in new[] { name + "Theme", "ControlColours" })
            {
                using var stream = File.OpenRead(Path.Combine(AppContext.BaseDirectory, "Themes", file + ".xaml"));
                app.Resources.MergedDictionaries.Add((ResourceDictionary)XamlReader.Load(stream));
            }
        }
        FrameworkElement View()
        {
            var view = (FrameworkElement)Activator.CreateInstance(panel.ViewType)!;
            view.DataContext = model;
            return view;
        }
        Theme("Dark");
        Check(StartupTasks.RunAll(provider).Count == 0);
        Wait();
        Console.WriteLine($"{Value("GitTitle")}  {Value("GitPath")}  LFS={Value("Lfs")}  GCM={Value("Manager")}");
        Check(Value("HasProject") is false && loc.Get(panel.LanguageKey) == "Git 管理器");
        var view = View();
        IEnumerable<Button> Buttons(DependencyObject parent)
        {
            for (var i = 0; i < VisualTreeHelper.GetChildrenCount(parent); i++)
            {
                var child = VisualTreeHelper.GetChild(parent, i);
                if (child is Button button) yield return button;
                foreach (var nested in Buttons(child)) yield return nested;
            }
        }
        BitmapSource Shot(FrameworkElement content, string name, int width = 310, int height = 275, bool waitForIdle = true)
        {
            var box = new Border { Background = (Brush)app.FindResource("App.Background"), Child = content, Width = width, Height = height };
            box.Measure(new Size(width, height));
            box.Arrange(new Rect(0, 0, width, height));
            box.UpdateLayout();
            if (waitForIdle) Dispatcher.CurrentDispatcher.Invoke(DispatcherPriority.ApplicationIdle, new Action(() => { }));
            box.UpdateLayout();
            if (name is "remote" or "remote-light")
            {
                var actions = Buttons(content).Where(b => b.CommandParameter is "Fetch" or "Pull" or "Push" or "Edit" or "Remove").ToArray();
                Check(actions.Length == 5 && actions[0].ActualWidth > 0 && actions.All(b => b.ActualWidth == actions[0].ActualWidth));
            }
            if (name == "changes")
            {
                var buttons = Buttons(content).Where(b => b.IsEnabled).ToArray();
                Check(buttons.Count(b => b.Command == Value("ToggleCommand") && b.CommandParameter != null) == 3);
                Check(buttons.Count(b => b.Command == Value("DiffCommand") && b.CommandParameter != null) == 3);
                Check(buttons.Any(b => b.Command == Value("CommitCommand")) && buttons.Any(b => b.Command == Value("HistoryCommand")));
            }
            var bitmap = new RenderTargetBitmap(width * 2, height * 2, 192, 192, PixelFormats.Pbgra32);
            bitmap.Render(box);
            var encoder = new PngBitmapEncoder();
            encoder.Frames.Add(BitmapFrame.Create(bitmap));
            using var file = File.Create(Path.Combine(output, name + ".png"));
            encoder.Save(file);
            box.Child = null;
            return bitmap;
        }
        void CheckSidebarTabs(string theme)
        {
            var type = panel.ViewType.Assembly.GetType("Editors.GitManager.SidebarTabs", true)!;
            var tabs = (TabControl)Activator.CreateInstance(type, nonPublic: true)!;
            var items = tabs.Items.Cast<TabItem>().ToArray();
            Check(items.Length == 2 && tabs.SelectedIndex == 0);
            for (int selected = 0; selected < items.Length; selected++)
            {
                tabs.SelectedIndex = selected;
                var image = Shot(tabs, $"sidebar-{theme}-{selected}", 320, 32);
                Check(items[selected].IsSelected && !items[1 - selected].IsSelected);
                Check(items[0].ActualWidth == items[1].ActualWidth && items[0].ActualWidth > 0);
                foreach (var item in items)
                {
                    Check(item.Focusable && item.FocusVisualStyle == null);
                    // Sample the full height away from the label, including the last row of pixels.
                    var key = item.IsSelected ? "ABrush.Tone7.Background.Selected" : "TabItem.Static.Background";
                    var color = ((SolidColorBrush)app.FindResource(key)).Color;
                    uint argb = (uint)(color.A << 24 | color.R << 16 | color.G << 8 | color.B);
                    var point = item.TranslatePoint(new Point(4, 0), tabs);
                    var scale = image.DpiX / 96;
                    var stripe = new Int32Rect((int)(point.X * scale), (int)((point.Y + tabs.Margin.Top) * scale),
                        1, (int)(item.ActualHeight * scale));
                    var pixels = new uint[stripe.Height];
                    image.CopyPixels(stripe, pixels, 4, 0);
                    if (!pixels.All(p => p == argb)) throw new Exception($"Unexpected sidebar tab border or fill in {theme}, selected tab {selected}.");
                }
            }
        }
        CheckSidebarTabs("dark");
        Shot(view, "idle", 275, 220);
        // Layout-only fixture for an unavailable executable. Install behavior is tested with a fake installer.
        var missing = View();
        missing.DataContext = new
        {
            ProjectName = loc.Get("GitManager.NoProject"), Hint = loc.Get("GitManager.Open"),
            HasChangesView = false, CanInitialize = false, HasNotice = false, InitializeCommand = (object?)null, Notice = "",
            Busy = false, CanRefresh = true, HasProject = false, HasRepo = false, ShowRepoPath = false,
            Ready = false, CanInstall = true, CanUseSetup = true, HasWarning = true, OpenRemoteCommand = (object?)null,
            Warning = string.Format(loc.Get("GitManager.InstallFailed"), "0x80070005"),
            GitTitle = loc.Get("GitManager.NotFound"), InstallText = loc.Get("GitManager.Install"),
            ProjectPath = "", ProjectLabel = "", RepoPath = "", RepoLabel = "", GitPath = "",
            Lfs = "", Manager = "", Branch = "", Revision = "", RemoteInfo = "",
            RefreshCommand = (object?)null, InstallCommand = (object?)null, SetupCommand = (object?)null
        };
        Shot(missing, "missing", 290, 315);

        var root = Directory.CreateDirectory(Path.Combine(output, "Cathay")).FullName;
        var folder = Directory.CreateDirectory(Path.Combine(root, "玉龙卫")).FullName;
        var init = new ProcessStartInfo((string)Value("GitPath")!) { CreateNoWindow = true, UseShellExecute = false,
            ArgumentList = { "init", "-q", "-b", "main", root } };
        foreach (var name in init.Environment.Keys.Where(x => x.StartsWith("GIT_")).ToList()) init.Environment.Remove(name);
        using var process = Process.Start(init)!;
        process.WaitForExit();
        Check(process.ExitCode == 0);
        var packs = provider.GetRequiredService<IPackFileService>();
        var editors = (AssetEditor.Hosting.EditorManager)provider.GetRequiredService<IEditorManager>();
        using var project = new SystemFolderContainer(folder, Game.Warhammer3, new FileSystemAccess());
        packs.SetEditablePack(project);
        Wait();
        Check((string?)Value("RepoPath") == root && (string?)Value("Branch") == "main" && (string?)Value("ProjectName") == "玉龙卫");
        plugin.MenuItems.Single(x => x.LanguageKey == "GitManager.RefreshAll").Execute(provider.GetRequiredService<IScopeRepository>().GetRequiredServiceRootScope<Shared.Core.Events.IUiCommandFactory>());
        Wait();
        Shot(view, "project", 325, 495);
        // Credentials, hooks and signing settings are isolated to this new fixture.
        foreach (var pair in new[] { ("user.name","AE Test"), ("user.email","test@example.invalid"),
                     ("commit.gpgsign","false"), ("core.hooksPath",".git/test-disabled"), ("core.autocrlf","false") })
        {
            init.ArgumentList.Clear();
            foreach (var arg in new[] { "-C", root, "config", "--local", pair.Item1, pair.Item2 }) init.ArgumentList.Add(arg);
            using var config = Process.Start(init)!;
            config.WaitForExit();
            Check(config.ExitCode == 0);
        }
        object[] Rows(object source, string key) => ((IEnumerable)source.GetType().GetProperty(key)!.GetValue(source)!).Cast<object>().ToArray();
        object? Prop(object source, string key) => source.GetType().GetProperty(key)!.GetValue(source);
        void CheckSelection(FrameworkElement content, string name, object? expected)
        {
            Dispatcher.CurrentDispatcher.Invoke(DispatcherPriority.ApplicationIdle, new Action(() => { }));
            content.UpdateLayout();
            var list = (ListBox)content.FindName(name);
            if (!Equals(list.SelectedItem, expected) || list.SelectedItems.Count != (expected == null ? 0 : 1) ||
                list.SelectedIndex != (expected == null ? -1 : list.Items.IndexOf(expected)))
                throw new Exception("Selection did not reach " + name);
            if (expected != null && list.ItemContainerGenerator.ContainerFromItem(expected) is ListBoxItem row)
            {
                Check(row.IsSelected);
                Check(row.Template.FindName("Marker", row) == null && row.BorderThickness == new Thickness(0) && row.FocusVisualStyle == null);
            }
        }
        void Command(string key, object? arg = null)
        {
            var command = (ICommand)Value(key)!;
            Check(command.CanExecute(arg));
            command.Execute(arg);
            Wait();
        }
        object? AwaitModel(string method, params object[] parameters)
        {
            var task = (Task)model.GetType().GetMethod(method, BindingFlags.NonPublic | BindingFlags.Instance)!.Invoke(model, parameters)!;
            Pump(() => !task.IsCompleted);
            task.GetAwaiter().GetResult();
            return task.GetType().GetProperty("Result")?.GetValue(task);
        }
        FrameworkElement Content(string name, object vm)
        {
            var element = (FrameworkElement)Activator.CreateInstance(panel.ViewType.Assembly.GetType("Editors.GitManager." + name, true)!)!;
            element.DataContext = vm;
            return element;
        }
        // Outside the source tree so the project cannot accidentally inherit the plugin repository.
        var newPath = Directory.CreateDirectory(Path.Combine(Directory.CreateTempSubdirectory("AE-Git-").FullName, "云舟")).FullName;
        using var fresh = new SystemFolderContainer(newPath, Game.Warhammer3, new FileSystemAccess());
        packs.SetEditablePack(fresh);
        Wait();
        Check(Value("CanInitialize") is true && Value("HasRepo") is false);
        Shot(view, "initialize", 295, 305);
        var prompt = loc.Get("GitManager.InitConfirm") + "\n\n" + newPath;
        dialogs.Setup(x => x.ShowYesNoBox(prompt, loc.Get("GitManager.Title"))).Returns(ShowMessageBoxResult.OK);
        Command("InitializeCommand");
        Check((string?)Value("RepoPath") == newPath && Value("CanHistory") is false && Rows(model, "Staged").Length == 0);
        Check(Rows(model, "Work").Length == 1 && Directory.Exists(Path.Combine(newPath, ".git")));
        packs.SetEditablePack(project);
        Wait();
        var dataFolder = Directory.CreateDirectory(Path.Combine(folder, "db")).FullName;
        var file = Path.Combine(dataFolder, "units.tsv");
        File.WriteAllText(file, "unit\tarmour\tspeed\njade_warrior\t70\t30\n");
        Command("RefreshCommand");
        Check(Rows(model, "Work").Length == 2);
        Command("ToggleCommand", null);
        Check(Rows(model, "Staged").Length == 0);
        Command("StageVisibleCommand");
        Check(Rows(model, "Staged").Length == 2);
        Command("UnstageCommand");
        Check(Rows(model, "Staged").Length == 0);
        Command("StageVisibleCommand");
        void Commit(string message, bool render)
        {
            model.GetType().GetProperty("Message")!.SetValue(model, message);
            Check(Value("CanCommit") is true);
            var review = AwaitModel("CreateReview")!;
            if (render) Shot(Content("CommitReviewView", review), "review", 580, 490);
            AwaitModel("Submit", review);
            Command("RefreshCommand");
            Check(Value("CanHistory") is true && Rows(model, "Staged").Length == 0);
        }
        Commit("创建玉龙卫项目", true);
        File.WriteAllText(file, "unit\tarmour\tspeed\njade_warrior\t85\t30\n");
        File.WriteAllText(Path.Combine(folder, "unit_names.tsv"), "jade_warrior\t玉龙卫\n");
        Command("RefreshCommand");
        Command("ToggleCommand", Rows(model, "Work").Single(c => (string?)Prop(c, "Code") == "M"));
        File.WriteAllText(file, "unit\tarmour\tspeed\njade_warrior\t85\t32\n");
        Command("RefreshCommand");
        Check(Rows(model, "Staged").Length == 1 && Rows(model, "Work").Length == 2);
        model.GetType().GetProperty("Message")!.SetValue(model, "提高玉龙卫的护甲");
        Shot(view, "changes", 335, 695);
        // Hold the same busy state used by the local manager without showing a desktop window.
        var close = new TaskCompletionSource();
        var operation = (Task)model.GetType().GetMethod("Perform", BindingFlags.NonPublic | BindingFlags.Instance)!
            .Invoke(model, new object[] { (Func<Task>)(() => close.Task) })!;
        Shot(view, "changes-busy", 335, 695);
        var rowButtons = Buttons(view).Where(b => b.Command == Value("ToggleCommand") || b.Command == Value("DiffCommand")).ToArray();
        Check(rowButtons.Length == 6 && rowButtons.All(b => !b.IsEnabled &&
            b.FindResource("Button.Disabled.Background") is SolidColorBrush { Color.A: 0 }));
        close.SetResult();
        Pump(() => !operation.IsCompleted);
        operation.GetAwaiter().GetResult();
        Check(Value("CanRead") is true && Value("CanWrite") is true);
        void Diff(object? fileChange, string name)
        {
            var type = panel.ViewType.Assembly.GetType("Editors.GitManager.DiffModel", true)!;
            var local = model.GetType().GetField("_local", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(model);
            var changes = model.GetType().GetField("_changes", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(model)!;
            using var diff = (IDisposable)Activator.CreateInstance(type, local, Prop(changes, "Head"), loc, fileChange)!;
            var element = Content("DiffView", diff);
            type.GetMethod("Start")!.Invoke(diff, null);
            Pump(() => Prop(diff, "Busy") is true);
            Check(Rows(diff, "Lines").Length > 0);
            if (fileChange == null) Check(Rows(diff, "Commits").Length == 2);
            Shot(element, name, fileChange == null ? 930 : 630, 475);
            if (fileChange == null)
            {
                CheckSelection(element, "CommitList", Prop(diff, "SelectedCommit"));
                CheckSelection(element, "ChangedFiles", Prop(diff, "SelectedFile"));
                var commits = Rows(diff, "Commits");
                type.GetProperty("SelectedCommit")!.SetValue(diff, commits[1]);
                Pump(() => Prop(diff, "Busy") is true);
                Check(Rows(diff, "Files").Length == 2 && (string?)Prop(diff, "Message") == "创建玉龙卫项目");
                type.GetProperty("SelectedFile")!.SetValue(diff, Rows(diff, "Files")[1]);
                Pump(() => Prop(diff, "Busy") is true);
                CheckSelection(element, "CommitList", commits[1]);
                CheckSelection(element, "ChangedFiles", Rows(diff, "Files")[1]);
                Check(Rows(diff, "Lines").Any(row => ((string)Prop(row, "Text")!).Contains("70\t30")));
            }
        }
        Diff(Rows(model, "Staged").Single(), "diff");
        Commit("提高玉龙卫的护甲", false);
        Diff(null, "history");
        Check(File.ReadAllText(file).Contains("85\t32") && Rows(model, "Work").Length == 2);
        model.GetType().GetProperty("Message")!.SetValue(model, "仅供玉龙卫的草稿");
        File.WriteAllText(Path.Combine(root, ".gitignore"), "out/");
        Command("RefreshCommand");
        Check(Rows(model, "Work").Length == 2);
        var entire = model.GetType().GetProperty("Entire")!;
        entire.SetValue(model, true);
        Check(Rows(model, "Work").Length == 3);
        var outsidePrompt = string.Format(loc.Get("GitManager.OutsideConfirm"), 1) + "\n\n" + root;
        dialogs.SetupSequence(x => x.ShowYesNoBox(outsidePrompt, loc.Get("GitManager.Title")))
            .Returns(ShowMessageBoxResult.Cancel).Returns(ShowMessageBoxResult.OK).Returns(ShowMessageBoxResult.OK);
        object OutsideRow() => Rows(model, "Work").Single(row => Prop(row, "Outside") is true);
        Command("ToggleCommand", OutsideRow());
        Check(Rows(model, "Staged").Length == 0 && Value("HasWarning") is false);
        Command("ToggleCommand", OutsideRow());
        entire.SetValue(model, false);
        Check(Rows(model, "Staged").Length == 1 && Value("HasOutside") is true);
        var sharedReview = AwaitModel("CreateReview")!;
        Check(((string)Prop(sharedReview, "Alert")!).Contains("项目之外"));
        Shot(view, "shared", 310, 550);
        Command("UnstageCommand");
        Check(Rows(model, "Staged").Length == 0 && File.ReadAllText(Path.Combine(root, ".gitignore")) == "out/");
        dialogs.Verify(x => x.ShowYesNoBox(outsidePrompt, loc.Get("GitManager.Title")), Times.Exactly(3));
        using var top = new SystemFolderContainer(root, Game.Warhammer3, new FileSystemAccess());
        var tab = new Mock<IEditorInterface>();
        tab.As<ISaveableEditor>().SetupGet(x => x.HasUnsavedChanges).Returns(true);
        editors.CurrentEditorsList.Add(tab.Object);
        packs.SetEditablePack(top);
        Wait();
        Check((string?)Value("Message") == "");
        Check((string?)Value("RepoPath") == root && ((string)Value("Warning")!).Contains("未保存") && ((string)Value("Warning")!).Contains("打入"));
        Shot(view, "warning", 275, 560);
        Theme("Light");
        loc.LoadLanguage("en");
        CheckSidebarTabs("light");
        editors.CurrentEditorsList.Clear();
        for (int i = 0; i < 3; i++)
        {
            packs.SetEditablePack(project);
            packs.SetEditablePack(null);
            packs.SetEditablePack(top);
        }
        packs.SetEditablePack(project);
        Wait();
        Check((string?)Value("ProjectName") == "玉龙卫" && Value("ShowRepoPath") is true && Value("HasWarning") is false);
        Check((string?)Value("Message") == "仅供玉龙卫的草稿");
        model.GetType().GetProperty("Message")!.SetValue(model, "");
        Shot(View(), "light", 300, 510);
        loc.LoadLanguage("fr");
        packs.SetEditablePack(null);
        Wait();
        Shot(View(), "fr", 245, 240);
        Theme("Dark");
        loc.LoadLanguage("cn");
        // Use AE's real watcher and dispatcher for an isolated branch switch, stash and conflicting merge.
        var watchedDir = Directory.CreateDirectory(Path.Combine(output, "长垣守军")).FullName;
        void FixtureGit(params string[] arguments)
        {
            init.ArgumentList.Clear();
            foreach (var arg in new[] { "-C", watchedDir, "-c", "user.name=AE Test", "-c", "user.email=test@example.invalid",
                         "-c", "core.hooksPath=.git/disabled", "-c", "commit.gpgsign=false", "-c", "core.autocrlf=false" }.Concat(arguments))
                init.ArgumentList.Add(arg);
            using var child = Process.Start(init)!;
            child.WaitForExit();
            if (child.ExitCode != 0) throw new Exception("Fixture Git failed");
        }
        FixtureGit("init", "-q", "-b", "main");
        FixtureGit("config", "user.name", "AE Test");
        FixtureGit("config", "user.email", "test@example.invalid");
        FixtureGit("config", "core.hooksPath", ".git/disabled");
        FixtureGit("config", "commit.gpgsign", "false");
        using var watched = new SystemFolderContainer(watchedDir, Game.Warhammer3, new FileSystemAccess(),
            new FileSystemWatcherWrapper(), SynchronizationContext.Current);
        var armour = Path.Combine(watchedDir, "armour.tsv");
        var shield = Path.Combine(watchedDir, "shield.tsv");
        File.WriteAllText(armour, "jade\t70\n");
        File.WriteAllText(shield, "jade\t20\n");
        FixtureGit("add", "--", "aeproject.json", "armour.tsv", "shield.tsv");
        FixtureGit("commit", "-qm", "长垣守军初版");
        FixtureGit("switch", "-qc", "balance/jade");
        File.WriteAllText(armour, "jade\t100\n");
        File.WriteAllText(shield, "jade\t40\n");
        File.WriteAllText(Path.Combine(watchedDir, "guards.lua"), "return true\n");
        FixtureGit("add", "--", "armour.tsv", "guards.lua", "shield.tsv");
        FixtureGit("commit", "-qm", "增加守卫脚本并调整护甲");
        FixtureGit("switch", "-q", "main");
        File.WriteAllText(armour, "jade\t80\n");
        File.WriteAllText(shield, "jade\t30\n");
        FixtureGit("commit", "-qam", "调整初始护甲");
        packs.SetEditablePack(watched);
        Wait();
        Pump(() => !watched.GetAllFiles().ContainsKey("armour.tsv") || watched.GetAllFiles().ContainsKey("guards.lua"));
        dialogs.Setup(x => x.ShowYesNoBox(It.Is<string>(s => s.Contains(watchedDir)), loc.Get("GitManager.Title"))).Returns(ShowMessageBoxResult.OK);
        // Local tracking refs only. Neither the host test nor opening the view contacts GitHub.
        using (var remote = (IDisposable)model.GetType().GetMethod("CreateRemote", BindingFlags.NonPublic | BindingFlags.Instance)!.Invoke(model, null)!)
        {
            var remoteView = Content("RemoteView", remote);
            void RemoteAction(string action)
            {
                ((ICommand)Prop(remote, "ActionCommand")!).Execute(action);
                Pump(() => Prop(remote, "Busy") is true);
                if (Prop(remote, "Error") is true) throw new Exception("Remote: " + Prop(remote, "Feedback"));
            }
            RemoteAction("Refresh");
            Check(Prop(remote, "Empty") is true);
            var remoteList = (ListBox)remoteView.FindName("RemoteList");
            ((ICommand)Prop(remote, "ActionCommand")!).Execute("Refresh");
            Shot(remoteView, "remote-refresh", 840, 490, waitForIdle: false);
            Check(!remoteList.IsEnabled && remoteList.FindResource("ListBox.Disabled.Background") is SolidColorBrush { Color.A: 0 });
            Pump(() => Prop(remote, "Busy") is true);
            Check(remoteList.IsEnabled && Prop(remote, "Error") is false);
            Console.WriteLine("PASS: file actions and remote list stay disabled with transparent backgrounds while busy.");
            RemoteAction("Add");
            remote.GetType().GetProperty("Address")!.SetValue(remote, "https://github.com/example/JadeGuard");
            Shot(remoteView, "remote-add", 840, 490);
            RemoteAction("Save");
            FixtureGit("update-ref", "refs/remotes/origin/main", "balance/jade");
            FixtureGit("update-ref", "refs/remotes/origin/balance/jade", "balance/jade");
            FixtureGit("branch", "--set-upstream-to=origin/main", "main");
            RemoteAction("Refresh");
            Check(Rows(remote, "Remotes").Length == 1 && Prop(remote, "Overview") is true);
            Command("RefreshCommand");
            Check(((string)Value("RemoteInfo")!).Contains("origin/main"));
            Shot(View(), "remote-sidebar", 350, 560);
            Shot(remoteView, "remote", 840, 490);
            CheckSelection(remoteView, "RemoteList", Prop(remote, "Selected"));
            CheckSelection(remoteView, "BranchList", Prop(remote, "Branch"));
            Check(Prop(remote, "CanPull") is true && Prop(remote, "CanPush") is true);
            RemoteAction("Untrack");
            Check(Prop(remote, "CanTrack") is true && Prop(remote, "CanPull") is false);
            RemoteAction("Track");
            Check(Prop(remote, "CanUntrack") is true);
            // Real local commit graph, no network. Exercise the same review model after an offline fetch fixture.
            void ShowIncoming(object vm)
            {
                const BindingFlags hidden = BindingFlags.Instance | BindingFlags.NonPublic;
                object Field(string key) => vm.GetType().GetField(key, hidden)!.GetValue(vm)!;
                var api = Field("_remote");
                var task = (Task)api.GetType().GetMethod("Inspect")!.Invoke(api,
                    [Field("_local"), Prop(Prop(vm, "Selected")!, "Endpoint"), Field("_changes"), false, CancellationToken.None])!;
                Pump(() => !task.IsCompleted);
                task.GetAwaiter().GetResult();
                var plan = Prop(task, "Result")!;
                Check(Rows(plan, "Commits").Length == 1 && Rows(plan, "Files").Length == 3);
                vm.GetType().GetMethod("ShowReview", hidden)!.Invoke(vm, [plan]);
                Check(Prop(vm, "Reviewing") is true && (string?)Prop(vm, "ApplyLabel") == "开始合并");
            }
            ShowIncoming(remote);
            var reviewCommits = (ListBox)remoteView.FindName("ReviewCommits");
            reviewCommits.SelectedIndex = 0;
            Shot(remoteView, "remote-review", 840, 490);
            CheckSelection(remoteView, "ReviewCommits", Rows(Prop(remote, "Plan")!, "Commits")[0]);
            CheckSelection(remoteView, "ReviewFiles", Prop(remote, "ReviewFile"));
            Check(Prop(remote, "ReviewFile") != null);
            RemoteAction("List");
            Check(Prop(remote, "Plan") == null);
            RemoteAction("NewRepo");
            Check(Prop(remote, "Creating") is true && Prop(remote, "PublicRepo") is false && Prop(remote, "LinkCreated") is true);
            Shot(remoteView, "new-repository", 840, 490);
            RemoteAction("Clone");
            Check(Prop(remote, "CloneForm") is true);
            Shot(remoteView, "clone", 840, 490);
            RemoteAction("Lfs");
            Check(Prop(remote, "LargeFiles") is true);
            Shot(remoteView, "lfs", 840, 490);
            Console.WriteLine("PASS: create, clone and Git LFS pages without a network connection.");
            RemoteAction("Account");
            Shot(remoteView, "remote-account", 840, 490);
            Theme("Light");
            RemoteAction("List");
            Shot(remoteView, "remote-light", 680, 454);
            Theme("Dark");
            RemoteAction("Remove");
            Check(Rows(remote, "Remotes").Length == 0);
            Command("RefreshCommand");
            Console.WriteLine("PASS: GitHub views, offline remote add/remove, tracking, review and account page.");
        }
        using var manager = (IDisposable)model.GetType().GetMethod("CreateManager", BindingFlags.NonPublic | BindingFlags.Instance)!.Invoke(model, null)!;
        var workspace = Content("RepositoryView", manager);
        void CheckWorkspace()
        {
            CheckSelection(workspace, "TargetList", Prop(manager, "Selected"));
            CheckSelection(workspace, "FileList", Prop(manager, "File"));
            Check(((ListBox)workspace.FindName("FileList")).Visibility ==
                (Rows(manager, "Files").Length == 0 ? Visibility.Collapsed : Visibility.Visible));
            var presented = Rows(manager, "TargetActions").Concat(Rows(manager, "InputActions")).ToArray();
            foreach (var action in Rows(manager, "Actions").Where(x => Prop(x, "Enabled") is true))
                Check(presented.Count(x => Equals(Prop(x, "Id"), Prop(action, "Id"))) == 1);
        }
        void Ready(bool failure = false)
        {
            Pump(() => Prop(manager, "Busy") is true);
            if ((bool)Prop(manager, "Failed")! != failure) throw new Exception($"Manager: {Prop(manager, "Feedback")}");
        }
        void Set(string key, object value)
        {
            manager.GetType().GetProperty(key)!.SetValue(manager, value);
            Ready();
        }
        void Perform(string commandName, object? parameter, bool failure = false)
        {
            var command = (ICommand)Prop(manager, commandName)!;
            Check(command.CanExecute(parameter));
            command.Execute(parameter);
            Ready(failure);
        }
        void Page(string id)
        {
            var command = (ICommand)Prop(manager, "PageCommand")!;
            var page = Rows(manager, "Pages").Single(item => Prop(item, "Id")!.ToString() == id);
            var tabs = Buttons(workspace).Where(b => b.Command == command).ToArray();
            var targets = Prop(manager, "Targets");
            var files = Prop(manager, "Files");
            Check(tabs.Length == 5 && command.CanExecute(page));
            command.Execute(page);
            // Check before pumping the dispatcher. No disabled palette, empty list or rebuilt tabs.
            Check(Prop(manager, "Busy") is true && tabs.All(b => b.IsEnabled));
            Check(ReferenceEquals(page, Rows(manager, "Pages").Single(p => Prop(p, "Active") is true)));
            var clicked = tabs.Single(b => ReferenceEquals(b.CommandParameter, page));
            var face = (Border)clicked.Template.FindName("Face", clicked);
            var selectedBrush = app.FindResource("TabItem.Selected.Background");
            Check(Equals(face.Background, selectedBrush));
            Check(ReferenceEquals(targets, Prop(manager, "Targets")) && ReferenceEquals(files, Prop(manager, "Files")));
            foreach (var name in new[] { "TargetList", "FileList" })
            {
                var list = (ListBox)workspace.FindName(name);
                Check(list.IsEnabled && !list.IsHitTestVisible);
            }
            Ready();
            workspace.UpdateLayout();
            CheckWorkspace();
            Check(tabs.SequenceEqual(Buttons(workspace).Where(b => b.Command == command)));
            Check(ReferenceEquals(page, Rows(manager, "Pages").Single(p => Prop(p, "Active") is true)));
            Check(Equals(face.Background, selectedBrush));
        }
        void Act(string id, bool failure = false) => Perform("ActionCommand", Rows(manager, "Actions").Single(item =>
            Prop(item, "Id")!.ToString() == id && Prop(item, "Enabled") is true), failure);
        void SelectTarget(string name) => Set("Selected", Rows(manager, "Targets").Single(item => (string?)Prop(item, "Name") == name));
        var cleanPanel = View();
        Shot(cleanPanel, "clean", 355, 525);
        void CheckManagerButton(int conflicts)
        {
            var button = Buttons(cleanPanel).Single(b => b.Command == Value("ManageCommand"));
            var content = (DockPanel)button.Content;
            var badge = content.Children.OfType<StackPanel>().Single();
            Check(button.IsEnabled && content.Children.OfType<TextBlock>().Single().Text == "本地仓库管理");
            Check(badge.Visibility == (conflicts > 0 ? Visibility.Visible : Visibility.Collapsed));
            Check(badge.Children.OfType<TextBlock>().Single().Text == conflicts.ToString());
            Check(Equals(button.ToolTip, conflicts == 0 ? null : string.Format(loc.Get("GitManager.ConflictCount"), conflicts)));
        }
        Check((string?)Value("Revision") == (string?)Prop(manager, "Revision"));
        var environment = (StackPanel)cleanPanel.FindName("EnvironmentDetails");
        var scroll = (ScrollViewer)cleanPanel.FindName("PanelScroll");
        var body = (Panel)cleanPanel.FindName("PanelBody");
        var panelHost = new Border { Child = cleanPanel, Width = 355, Height = 390 };
        void LayoutPanel()
        {
            for (var pass = 0; pass < 2; pass++)
            {
                panelHost.Measure(new Size(355, panelHost.Height));
                panelHost.Arrange(new Rect(0, 0, 355, panelHost.Height));
                panelHost.UpdateLayout();
                Dispatcher.CurrentDispatcher.Invoke(DispatcherPriority.ApplicationIdle, new Action(() => { }));
            }
        }
        LayoutPanel();
        var changeList = body.Children.OfType<UserControl>().Single(c => c.GetType().Name == "ChangeList");
        var subject = (TextBox)changeList.FindName("Subject");
        Check(environment.Visibility == Visibility.Visible && environment.ActualHeight > 0);
        Check(subject.Visibility == Visibility.Visible && subject.ActualHeight > 0 && subject.Text == "");
        Check(changeList.Content is Panel changesPanel && !changesPanel.Children.OfType<Expander>().Any());
        Console.WriteLine("PASS: commit message and Git details stay visible with a clean working tree.");
        panelHost.Height = Math.Ceiling(scroll.ExtentHeight) + 5;
        LayoutPanel();
        var width = body.ActualWidth;
        CheckManagerButton(0);
        Check(width > 0 && scroll.ScrollableHeight == 0);
        panelHost.Height -= 80;
        LayoutPanel();
        Check(scroll.ScrollableHeight > 0 && width == body.ActualWidth);
        scroll.ScrollToEnd();
        LayoutPanel();
        Check(scroll.VerticalOffset > 0);
        panelHost.Height += 80;
        LayoutPanel();
        Check(scroll.ScrollableHeight == 0 && width == body.ActualWidth);
        Console.WriteLine("PASS: constant content width when the vertical scrollbar appears and disappears.");
        // Real windows bind the empty list before the async first load finishes.
        workspace.Measure(new Size(900, 585));
        workspace.Arrange(new Rect(0, 0, 900, 585));
        manager.GetType().GetMethod("Start")!.Invoke(manager, null);
        Ready();
        Shot(workspace, "current", 900, 585);
        CheckWorkspace();
        Check(Prop(manager, "ViewingCurrentBranch") is true && Rows(manager, "TargetActions").Length == 0);
        SelectTarget("balance/jade");
        Shot(workspace, "branches", 900, 585);
        CheckWorkspace();
        Check(Prop(manager, "ViewingCurrentBranch") is false && Rows(manager, "TargetActions").Length == 3);
        Check(Buttons(workspace).Any(b => b.Command == Prop(manager, "ActionCommand") && b.IsEnabled));
        editors.CurrentEditorsList.Add(tab.Object);
        Act("Switch", true);
        Check((string?)Prop(manager, "Feedback") == loc.Get("GitManager.SaveFirst") && (string?)Prop(manager, "Branch") == "main");
        editors.CurrentEditorsList.Clear();
        Act("Switch");
        Pump(() => !watched.GetAllFiles().ContainsKey("guards.lua"));
        Check(System.Text.Encoding.UTF8.GetString(watched.GetAllFiles()["armour.tsv"].DataSource.ReadData()).Contains("100"));
        SelectTarget("main");
        Act("Switch");
        Pump(() => watched.GetAllFiles().ContainsKey("guards.lua"));
        Page("Tags");
        Set("Input", "守军-v1");
        Act("NewTag");
        Check(Rows(manager, "Targets").Length == 1);
        Shot(workspace, "tags", 900, 585);
        File.WriteAllText(armour, "jade\t95\n");
        Page("Stashes");
        Set("Input", "备用护甲数值");
        Act("Stash");
        Check(Rows(manager, "Targets").Length == 1 && File.ReadAllText(armour).Contains("80"));
        Shot(workspace, "stashes", 900, 585);
        Page("Versions");
        SelectTarget("长垣守军初版");
        Shot(workspace, "versions", 900, 585);
        Page("Conflicts");
        Shot(workspace, "no-conflict", 900, 585);
        Page("Branches");
        SelectTarget("balance/jade");
        Act("Merge");
        Check((string?)Prop(manager, "PageTitle") == loc.Get("GitManager.Conflicts") && Rows(manager, "Targets").Length == 2);
        Command("RefreshCommand");
        LayoutPanel();
        CheckManagerButton(2);
        File.WriteAllText(shield, "jade\t35\n");
        FixtureGit("add", "--", "shield.tsv");
        Perform("RefreshCommand", null);
        Check(Rows(manager, "Targets").Length == 1);
        Command("RefreshCommand");
        LayoutPanel();
        CheckManagerButton(1);
        Shot(workspace, "conflicts", 900, 585);
        CheckWorkspace();
        var docType = panel.ViewType.Assembly.GetType("Editors.GitManager.ConflictDocument", true)!;
        var conflict = Prop(Rows(manager, "Targets").Single(), "File");
        var document = docType.GetMethod("Read", BindingFlags.NonPublic | BindingFlags.Static)!.Invoke(null, [conflict, armour])!;
        Check(Prop(document, "HasMarkers") is true);
        Shot(Content("ConflictView", document), "resolve", 720, 395);
        File.WriteAllText(armour, "jade\t90\n");
        Act("Resolved");
        Check(Rows(manager, "Targets").Length == 0 && Rows(manager, "Files").Length == 3);
        Command("RefreshCommand");
        LayoutPanel();
        CheckManagerButton(0);
        Console.WriteLine("PASS: fixed manager label and conflict count before, during and after resolution, before merge commit.");
        Shot(workspace, "merge", 900, 585);
        CheckWorkspace();
        Console.WriteLine("PASS: AE watcher, unsaved guard, switches, tag, stash, versions, merge and manual resolution.");
        var settings = provider.GetRequiredService<PluginSettingsPageRegistration>();
        var settingsView = (FrameworkElement)Activator.CreateInstance(settings.ViewType)!;
        var service = provider.GetRequiredService<ApplicationSettingsService>();
        var copy = service.CreatePluginSettingsCopy(plugin.Id, settings.SettingsType);
        settingsView.DataContext = copy;
        Shot(settingsView, "settings", 425, 155);
        settings.SettingsType.GetProperty("PreferredGit")!.SetValue(copy, @"X:\missing\git.exe");
        Check(service.ApplyPluginSettings(plugin.Id, copy));
        Wait();
        Check(((string)Value("Warning")!).Contains("自动选择"));
        packs.SetEditablePack(null);
        Wait();
        Check(Value("HasRepo") is false && Value("HasProject") is false);
        // Real v0.81 project factory with an accepting pack service. This host loads no game data.
        var collection = new Mock<IPackFileService>();
        collection.Setup(p => p.GetAllPackfileContainers()).Returns([]);
        collection.Setup(p => p.AddContainer(It.IsAny<IPackFileContainer>(), false)).Returns((IPackFileContainer c, bool _) => c);
        IPackFileContainer? opened = null;
        collection.Setup(p => p.SetEditablePack(It.IsAny<IPackFileContainer>())).Callback<IPackFileContainer>(c => opened = c);
        var opener = panel.ViewType.Assembly.GetType("Editors.GitManager.CloneProject", true)!;
        opener.GetMethod("Open", BindingFlags.NonPublic | BindingFlags.Static)!.Invoke(null,
            [Path.Combine(watchedDir, "aeproject.json"), collection.Object, provider.GetRequiredService<ISystemFolderContainerFactory>()]);
        Check(opened?.SystemFilePath == watchedDir && opened.GetAllFiles().ContainsKey("armour.tsv"));
        (opened as IDisposable)?.Dispose();
        Console.WriteLine("PASS: real v0.81 folder factory with simulated project registration.");
        Console.WriteLine("PASS: AE startup, project events, init, stage/undo, two local commits, diff/history, bindings, drafts, settings, render, unload.");
    }
}
