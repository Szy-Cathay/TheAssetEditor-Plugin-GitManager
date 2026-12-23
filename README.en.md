# Git Manager

[简体中文](README.md) · **English**

Review and commit changes to an AssetEditor folder project without leaving the editor. Git Manager uses your local Git installation. Version 0.3.5 works offline once Git is installed. It does not push, pull or require a GitHub account.

## Install on Windows

1. Use **AssetEditor v0.81**. Download `git-manager-0.3.5.zip` from [Releases](https://github.com/Szy-Cathay/TheAssetEditor-Plugin-GitManager/releases/latest). Keep it zipped.
2. In **Settings → Plugins → Install from file**, select the release ZIP and restart AssetEditor. Once listed, you can also find Git Manager under **Browse**.
3. Check **Installed** for `git-manager`. No other plugins are required. The UI follows AssetEditor or BetterUI in light and dark mode.

The plugin detects Git automatically. If needed, select a trusted `git.exe` in the Git Manager plugin settings. To install Git, confirm the package and source agreements in the prompt. Windows Package Manager (WinGet) then installs `Git.Git` from the online `winget` source. Git Manager checks again when WinGet exits.

If WinGet is unavailable or fails, a separate confirmation opens the [official Git for Windows page](https://git-scm.com/install/windows) in your browser. Download and run the installer yourself, then refresh the panel. The plugin does not fetch or launch the installer itself.

## Your first commit

1. Open a folder project with `aeproject.json` and make it active. Select **Git Manager** next to the Pack File Browser. The plugin skips read-only content and packs opened as individual files.
2. Check the repository path and branch. If there is no repository, exclude `.git` from the AE project before initializing one. AE packaging exclusions and Git ignore rules work independently.
3. Save your edits in AE. Select a changed file to review its diff, then use **+** to stage or **−** to unstage. Type a commit message and review the identity and file list before confirming. Check `aeproject.json` for local paths.
4. The commit includes **the entire staging area**, including files staged outside the project if a parent repository contains several packs. An arrow marks those files. The working changes list defaults to this project.
5. Use **Commit history** to inspect previous versions. The **Local repository** button opens branch, tag, stash, recovery and merge tools. An orange warning shows the number of unresolved files across the repository.

## Branches and recovery

Create and switch branches, rename or safely delete merged branches, create lightweight tags, or stash changes. A stash applies to the whole repository. Save unsaved AE edits and commit or stash tracked changes before switching, merging or restoring a version. Avoid simultaneous writes from another client.

Fast-forward merges update the branch immediately. Review other merges before committing. In **Merge & conflicts**, choose one side, edit supported UTF-8 files up to 1 MiB, or resolve externally and mark the file resolved. Selecting a deleted side removes the file. Once the last conflict is resolved, check whether the merge still needs a commit.

Restore one file or a tracked snapshot from a previous revision, then inspect and stage the result. This leaves existing history intact. Some destructive operations create local recovery copies under `%LOCALAPPDATA%\AssetEditor\GitManager\Recovery\`. Treat those files as private. Work only with trusted repositories because Git hooks, filters and signing tools may run.

## Build and test

On Windows with .NET 10 SDK, Git for Windows and PowerShell, run the following in the repository root.

```powershell
git submodule update --init TheAssetEditor
dotnet restore TheAssetEditor/AssetEditor/AssetEditor.csproj
dotnet build GitManager.slnx -c Release
dotnet test Test.GitManager -c Release --no-build
.\scripts\package-test.ps1 -Isolated
```

The submodule pins AE v0.81. The solution includes the plugin and unit tests. The packaging script separately builds the offline host on a single build node to prevent concurrent writes to MonoGame content. The local test ZIP has an extra folder for development. The [release workflow](.github/workflows/build.yml) builds a ZIP with a root manifest and a provenance attestation from the matching version tag. See the [MIT license](LICENSE).
