# Git Manager

[简体中文](README.md) · **English** · [Download the plugin ZIP](https://github.com/Szy-Cathay/TheAssetEditor-Plugin-GitManager/releases/download/v0.6.2/git-manager-0.6.2.zip)

Imagine you change a unit’s armour from **80** to **90**. You try it in the game and decide you liked 80 better. How do you get it back?

Keep a copy of the 80 version before you change it. Then keep the 90 version too. Each time you ask Git to remember a version, you make a **commit**.

This guide is for **AssetEditor v0.81 on Windows**. We’ll call it AE. Git Manager uses AE’s native interface and works locally without an account. You can also use GitHub to work on another computer or with a friend. A **commit** saves a version on this computer. A **push** sends commits to GitHub.

**Try this on a copy of your own project first.** Saving in AE writes your edits to a file. Making a commit in Git lets you come back to that version later.

## Step 1 · Install the plugin in AE

1. Open AE. Click **File → Settings** at the top left. Choose **Plugins**, then **Browse**.
2. Type **Git Manager** in the search box. Select it and click **Install**. If you already have it, click **Update**. If the list doesn’t show 0.6.2 yet, use the ZIP below.
3. Wait for the download to finish. When you see **Needs a restart**, click **Save**.
4. Save your work, close AE and open it again.

**Did it work?** Go to **File → Settings → Plugins → Installed**. Look for **Git Manager** with the word **Loaded**. You should also see a **Git Manager** tab next to **File Explorer** at the top left of the main window.

**Can’t find it?** Click **Refresh**. If it still doesn’t appear, follow the steps below. If it’s already installed, skip to Step 2.

1. [Download git-manager-0.6.2.zip](https://github.com/Szy-Cathay/TheAssetEditor-Plugin-GitManager/releases/download/v0.6.2/git-manager-0.6.2.zip). **Leave it zipped.** This is the only file you need from the [release page](https://github.com/Szy-Cathay/TheAssetEditor-Plugin-GitManager/releases/tag/v0.6.2).
2. Go back to **File → Settings → Plugins → Browse**. Click **Install from file…** at the top right and pick the ZIP.
3. Wait for AE to finish reading the file, then click **Save**. Save your work, restart AE and check for **Loaded** as described above.

## Step 2 · Check for Git

Click **Git Manager**. The plugin gives you the buttons. Git remembers your versions.

| What you see | What to do |
| --- | --- |
| A version like `Git 2.55.0` | You already have Git. Go to step 3. |
| **Install Git with WinGet** | Click it. Read the prompt and accept the agreements if you agree. Windows will use WinGet to install Git online. Follow any Windows prompts. The plugin checks again when WinGet finishes. |
| **Open the Git download page** | WinGet is missing or the install failed. Click the button and confirm. Download Git from the [official site](https://git-scm.com/install/windows) and run the installer yourself. Return to AE and click **↻** at the top right of the Git panel. |

## Step 3 · Open a project

Git Manager needs a **project folder**. Pick the line that matches what you have.

- **I have a project folder.** Choose **File → Open Project**. Pick the folder that contains `aeproject.json`.
- **I only have a `.pack` file.** Choose **File → Create project from Packfile**. Pick your `.pack`. For **Project folder**, choose an **empty folder** such as `MyMod`. For **Generated packfile folder**, choose a separate folder beside it, such as `Builds`. Click **OK**. Next time, open `MyMod`.
- **I want to start from scratch.** Choose **File → New Project**. Pick two separate folders as above and click **OK**.

Check the name at the top of **Git Manager**. If it’s the wrong project, go back to **File Explorer**, right-click the project you want and choose **Set as active project**.

## Step 4 · Keep a copy before you edit

**Save the 80 version first.** Git can only bring back a version it has recorded. If it’s already in **Commit history**, go to step 5.

1. Save your files in AE. Open **Git Manager**. If you started with an empty project, add a file first.
2. If you see **Initialize repository**, click it and check the folder before you confirm. A repository is where Git keeps the history. If you already see a branch name such as `main`, skip this step.
3. Find your file under **Changes**. Click **+** at its right. The file moves to **Staged**, which means “include this in the next version.” Repeat for each file you want to keep. Picked the wrong file? Click **−** to take it off the list. Your edits stay on disk.
4. Type something you’ll recognize in **Commit message**, like `Armour 80`. Then click **Review commit…**.
5. **Check the file list.** Everything under **Staged** goes into the commit. An arrow ↗ marks a file outside this project. If you don’t recognize a file, click **Cancel** and find out who it belongs to first.
6. Fill in **Name** and **Email** if they’re blank. They become part of this record. When the list looks right, click **Commit locally**.

**Did it work?** Open **Commit history** and look for `Armour 80`. Git records the changes you picked. Files already in Git carry over unchanged unless you include an update.

## Step 5 · Save the next version

Change the armour to 90 and save the file in AE. Return to Git Manager and follow these two pictures. Our example file is called `armour.lua`. Yours can have a different name. The commit message box stays visible.

| ① Click + next to the file | ② Write a message and click Review commit… |
| --- | --- |
| ![armour.lua under Changes with a plus button at the right](docs/guide/choose-en.png) | ![armour.lua under Staged with a message describing the change from 80 to 90](docs/guide/review-en.png) |

Click **Commit locally** in the next window. You should now see both entries in **Commit history**. Pick a commit, then a file to see what changed.

For everyday use, remember **Save → Click + → Write a message → Review and commit**.

## How do I get 80 back?

**Commit any edits you want to keep first.** Restoring changes files on disk. If you only want to look, use **Commit history**.

1. Click **Local repository** to the right of **Commit history**. Choose **Restore**.
2. Pick the older `Armour 80` entry on the left. Select the one file you want on the right and click **View diff**.
3. **Stop if you see `D` next to the file.** Restoring would delete it. If the preview shows the contents you want, click **Restore selected file** and check the path before confirming. Leave **Restore whole version** alone for this example.
4. Close the repository window and reopen the file. Check that the armour is 80 again. If you’re happy with it, click **+** beside the file under **Changes**, write `Back to 80`, then review and commit.

Now you have 80 back, and you still have the record of 90.

## Optional · Put a project on GitHub

If you only work on this computer, the first five steps are enough. To use GitHub, open **Git → GitHub remotes**. Opening the window or clicking **Refresh local state** won’t contact GitHub.

### Send your first version

1. Open your project and make at least one commit as in Step 4. Check the repository you plan to share. It might contain other projects too.
2. Open **Accounts and tools**. Use **Sign in to GitHub** for Git access. To create a repository inside AE, also choose **Sign in with CLI**. If needed, use **Install GitHub CLI** or the official download page. Already signed in? Try **List saved accounts** and **Verify account online**. Git and the CLI can use different accounts.
3. Click **New GitHub repository**. Pick a name, keep the default private setting and select **Link to the current project**.
4. Click **Verify account and create…**. Check the account, name and visibility. You now have an empty repository on GitHub.
5. Click **Publish branch**. Check the destination, files and history. Earlier versions go too, so look for secrets, personal paths and assets you shouldn’t share. When ready, click **Publish and track**.
6. Open the repository on GitHub. You should see your files and commits.

Already have an empty repository? Skip creation. Click **Add remote**, enter a URL like `https://github.com/owner/repository` and click **Save URL**. If the project is already on GitHub, clone it instead.

### Work on two computers

| What you want to do | What to click in GitHub remotes |
| --- | --- |
| Check for new versions | **Fetch** updates the remote branch information and leaves your project files alone. |
| Bring changes to this computer | Commit or stash your work first. Click **Pull**, review the changes and choose **Fast-forward**. If both sides changed, review the merge. Handle conflicts in **Local repository → Merge & conflicts**. |
| Send your changes | Commit first. Click **Push**, review the list and click **Confirm push**. |
| Get a copy on a new computer | Choose **Clone repository**. Enter the GitHub HTTPS URL, choose a location outside existing repositories and click **Start clone…**. Select the project with `aeproject.json`, check the Pack output path and choose **Open in AE…**. |

Before pulling or pushing, check which branch you track, such as `origin/main`. Clicking a row only selects it. To switch the target, choose a branch and click **Track selected**.

### Large files and building a Pack

- To track new textures with Git LFS, choose **Git LFS → Enable Git LFS here**. Enter `dds` and click **Track**. Commit the new `.gitattributes` file along with the textures. Existing commits stay as they are.
- If files are missing, choose **Download LFS files** or **Download from origin**. Wait until no files need restoring before using or building the project.
- If the sidebar warns about Git files in your Pack, click **Exclude Git files from Pack…**. Review the list and confirm. The files stay on disk and Git can still track them. Before committing `aeproject.json`, check whether its output path will work on other computers.

## Something look wrong?

| What happened | What to try |
| --- | --- |
| No Git Manager tab | Use **View → Git Manager**. Also check the lower left of the window. If it’s still missing, return to step 1, check the plugin is on and restart AE. |
| I installed Git but AE can’t find it | Try **Git → Refresh Git and active project**. If needed, open **File → Settings → Plugin settings → Git Manager → Browse for git.exe…**, pick your installed copy and save. |
| No **Initialize repository** button | Check that you opened a project folder. A message about a parent repository means Git already manages this folder and may also manage other projects. Check the path first. |
| AE says `.git` is not excluded | Wait before building a pack. New projects exclude it by default. For an older project, back up `aeproject.json`, close the project and check that the `ExcludedPaths` list includes `".git"`. Keep any other entries, then reopen the project. |
| My file is missing from **Changes** | Save it and click **↻**. Check the active project, the **Staged** list and the Git ignore rules. Empty lists are hidden. |
| My file appears twice | You edited it again after clicking +. To include the latest edits, save again and click + beside that file under **Changes**. |
| **Review commit…** is grey | Wait for the refresh to finish. Check that you staged a file and wrote a message. If you see an orange warning, resolve the conflicts first. |
| **Commit history** and **Local repository** are grey | Finish the first commit in this repository. |
| I only see **Discard unstaged changes to file** | You selected the current version. Pick an older entry on the left to restore an earlier version. |

## Learn more when you need it

<details>
<summary>How do I try an idea and keep the original?</summary>

Save and commit your changes first. Open **Local repository → Branches**. Remember the branch marked **Current**.

1. Type `try-armour` in **New branch name** and click **Create branch**.
2. Select `try-armour`, click **Switch** and wait for **Current** to appear beside it. Clicking the name alone just shows its details.
3. Try your idea and commit it. To go back, select the original branch and click **Switch**.
4. Want to bring the changes back? Check that the original branch is **Current**, select `try-armour` and click **Merge into current**. Some merges take effect immediately. Others pause for review.

**Tags** let you give the current commit a memorable name such as `v1.0`. You can later restore files or create a branch from that tag.

**Stashes** let you put unfinished changes aside for the entire repository. Choose **Include untracked files** to include new files. Try **Apply** first to keep the stash. **Pop** removes it if the operation succeeds without conflicts.

</details>

<details>
<summary>What does the orange warning beside Local repository mean?</summary>

The number counts files you still need to resolve across the repository, including other projects. Open **Local repository → Merge & conflicts**. Select one file at a time and click **View conflict**.

- **Keep current** takes the file from your current side. **Take incoming** takes the other side. Choosing a side that deleted the file will remove it.
- To keep parts of both, click **Edit conflict**. Keep the lines you want, remove the conflict markers and click **Save and stage**. The editor handles UTF-8 text up to 1 MiB. If you use another editor, save there first and then click **Mark resolved**.
- Once the number disappears, look for **Commit merge**. If it’s there, check the files and message before clicking it. For a conflict caused by applying a stash, finish with a normal commit in the sidebar. To cancel a regular merge in progress, review the affected files before choosing **Abort merge**.

</details>

<details>
<summary>What else could change? Where are the backups?</summary>

- Several projects can share a repository. **Changes** starts with the active project, while **Staged** includes files across the repository. Switching, merging, stashing and restoring a whole version can affect other projects. Avoid making changes with another Git client at the same time.
- **Discard unstaged changes to file** replaces the file with its staged copy. If you haven’t staged edits to it, this takes it back to the last commit. To remove a file from your selection while keeping your edits, use **−**.
- Before discarding unstaged edits, saving a conflict resolution, choosing a side or aborting a merge, Git Manager backs up the affected files that exist. Paste `%LOCALAPPDATA%\AssetEditor\GitManager\Recovery\` into the Windows File Explorer address bar and press Enter. The `files` folder keeps the original paths. The `recovery.json` file lists them. Keep these copies private.
- Git history and these backups live on this computer. Keep a separate copy of important projects on another device. Use trusted projects only. Git hooks, filters and signing tools may run.

</details>

<details>
<summary>File labels, history and shortcuts</summary>

- `?` means new and untracked, `A` added, `M` modified, `D` deleted and `R` renamed. Manage nested repositories and submodules separately. Check `aeproject.json` for local paths before committing it.
- **Commit history** shows 50 entries per page. Binary files show a change notice. Long text previews may be shortened. Merge commits are compared with their first parent.
- Press `Ctrl+Shift+F` to return to file search. The bottom of the sidebar shows the Git version, executable path and checks for Git LFS and Git Credential Manager. Message drafts stay with each project until AE closes. Editing your name or email during review leaves your global Git settings alone.
- If AE reports a change to project settings, close and reopen the project and check the game and output paths. Git ignore rules affect which new files Git lists. AE exclusions control what goes into a pack.

</details>

<details>
<summary>Developer setup and the JadeGuard practice project</summary>

### Build and test

On Windows with .NET 10 SDK, Git for Windows and PowerShell, run the following in the repository root.

```powershell
git submodule update --init TheAssetEditor
dotnet restore TheAssetEditor/AssetEditor/AssetEditor.csproj
dotnet build GitManager.slnx -c Release
dotnet test Test.GitManager -c Release --no-build
.\scripts\package-test.ps1 -Isolated
```

The submodule pins AE v0.81. The solution includes the plugin and unit tests. The packaging script separately builds the offline host on a single build node to prevent concurrent writes to MonoGame content. The local test ZIP has an extra folder for development. The [release workflow](.github/workflows/build.yml) builds a ZIP with a root manifest and a provenance attestation from the matching version tag. See the [MIT license](LICENSE).

To make a practice project, run [`.\scripts\new-demo.ps1`](scripts/new-demo.ps1) in PowerShell 7 from the repository root. In AE with the Warhammer III profile, use **File → Open Project** and select the generated `JadeGuard` folder. Each run creates a separate project with no remote. On `main`, `armour.lua` starts at 80. The `balance/jade` branch has 100 and the `v1.0` tag has 70. Start fresh before following a different example.

To load a development build for one session, set `ASSETEDITOR_EXE` to the full path to the official v0.81 executable. Save your work and close AE, then use [run.cmd](run.cmd). Avoid loading a development copy alongside an installed copy of the same plugin.

</details>

[Development notes in Chinese](PROGRESS.md) · [MIT license](LICENSE)
