using CommunityToolkit.Mvvm.ComponentModel;
using Microsoft.Extensions.DependencyInjection;
using Shared.Core.Events;
using Shared.Core.Plugins;

[assembly: AssetEditorPlugin(typeof(Editors.GitManager.GitManagerPlugin))]

namespace Editors.GitManager;

public sealed class GitManagerPlugin : AssetEditorPlugin
{
    public const string Id = "git-manager";
    public override PluginInfo Info => new(Id, "Git Manager");

    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddSingleton<IGitProcess, GitProcess>();
        services.AddSingleton<IGitDiscovery, GitDiscovery>();
        services.AddSingleton<IGitInstaller, GitInstaller>();
        services.AddSingleton<ProjectProbe>();
        services.AddSingleton<GitPanelModel>();
    }

    public override void Register(IPluginRegistrar registrar)
    {
        registrar.AddPanel<GitPanelModel, GitPanel>(Id, "GitManager.Title");
        registrar.AddSettings<GitSettings, GitSettingsPage>();
        registrar.AddStartupTask<StartGit>();
        registrar.AddMenuItem<RefreshGit>("Git", "GitManager.RefreshAll");
        registrar.AddMenuItem<HistoryGit>("Git", "GitManager.History");
        registrar.AddMenuItem<ManageGit>("Git", "GitManager.Manage");
        registrar.AddMenuItem<RemoteCommand>("Git", "GitManager.RemoteTitle");
    }
}

internal sealed class RemoteCommand(GitPanelModel model) : IAeCommand
{
    public void Execute() => model.OpenRemote();
}

internal sealed class ManageGit(GitPanelModel model) : IAeCommand
{
    public void Execute() => model.OpenManager();
}

internal sealed class HistoryGit(GitPanelModel model) : IAeCommand
{
    public void Execute() => model.OpenHistory();
}

internal sealed class StartGit(GitPanelModel model) : IStartupTask
{
    public void Run()
    {
        model.Start();
        SidebarTabs.Attach(System.Windows.Application.Current?.MainWindow, model);
    }
}

internal sealed class RefreshGit(GitPanelModel model) : IAeCommand
{
    public void Execute() => model.Refresh();
}

public sealed class GitSettings : ObservableObject
{
    private string _preferred = "";
    public string PreferredGit
    {
        get => _preferred;
        set => SetProperty(ref _preferred, value?.Trim().Trim('"') ?? "");
    }
}
