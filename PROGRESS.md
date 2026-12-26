# Git Manager 开发进度

## v0.6.2 正式版 · AE 原生界面 · 2026-12-26

- [GitHub 正式版](https://github.com/Szy-Cathay/TheAssetEditor-Plugin-GitManager/releases/tag/v0.6.2)对应 `a1c8851`。[安装 ZIP](https://github.com/Szy-Cathay/TheAssetEditor-Plugin-GitManager/releases/download/v0.6.2/git-manager-0.6.2.zip) 共 254,657 字节，SHA-256 为 `E4ED49EAC3BDF221A39B001CA1AA507FD43A22A9C6099A5E767DCB2C25642AF5`。已核对附件摘要、清单和 GitHub 来源证明中的标签、提交及 AE 共享工作流。
- [主分支构建](https://github.com/Szy-Cathay/TheAssetEditor-Plugin-GitManager/actions/runs/51889873818)和[标签发布](https://github.com/Szy-Cathay/TheAssetEditor-Plugin-GitManager/actions/runs/51889873878)均成功。两个自动工作流各 82 项通过、2 项跳过。正式版已通过 AE v0.81 安装器替换本机测试包 04，安装目录 4 个文件与发布 ZIP 一致。未启动日用 AE 验收最后的远程列表改动。
- 发布后首次查询[插件市场清单](https://theasseteditorgroup.github.io/TheAssetEditor-Plugins/plugins.json)仍显示 0.6.1。其他设备可从发布页下载 ZIP，在 AE 中选择「从文件安装…」。市场由上游定期刷新。
- 本机正式 ZIP 和清单保存在 `packages/release/0.6.2/`，安装、发布和回收凭证保存在 `.local/release-062/`。测试包 04 的安装备份位于 `%USERPROFILE%\AssetEditor\PluginBackups\git-manager-0.6.2-test04-before-release-20261226-112705\previous`。已把旧包、临时预览和构建缓存等 90 项移入原盘回收站并确认可恢复。下方历史记录中的部分临时路径已清理，使用 `run.cmd` 前需重新构建开发副本。

- 适用于 Windows 版 AssetEditor v0.81。侧栏标签移除边框和蓝色下划线。打开管理窗口或刷新时，禁用中的文件行及远程仓库列表保持透明。提交说明和 Git 环境信息常显。插件沿用 AE 原生控件，已移除第三方主题适配。
- [远程管理](Editors.GitManager/RemoteView.xaml)中的仓库、分支、同步预览提交和文件列表都改用 AE 的选中底色，与[提交历史](Editors.GitManager/DiffView.xaml)和[本地管理](Editors.GitManager/RepositoryView.xaml)一致，移除选中行左侧蓝线。原有 Git 命令、仓库配置和同步逻辑保持不变。
- 用户指定最后的远程管理调整直接转正，未再制作测试包或运行本地测试。下列 02 至 04 的记录只对应各自的测试版本。安装与重建参见[中文指南](README.md)和[英文指南](README.en.md)。换设备时按指南初始化固定的 AE v0.81 子模块，使用 `git switch --detach v0.6.2` 查看发布源码。

## 本地仓库管理选中态 · v0.6.2 测试包 04 · 2026-12-26

- [本地仓库管理](Editors.GitManager/RepositoryView.xaml)的条目和文件列表与提交历史共用 [NativeSelectionList](Editors.GitManager/GitStyles.xaml)，选中时保留 AE 原生底色，去掉蓝色竖线。远程管理页保持原样。已扩展离屏宿主选中态检查，核对了中文深浅主题 150% 下的分支和版本恢复页。预览在本机 `.local/native-gui-9a3fc08e/test04-*/`。
- `packages/test/GitManager-0.6.2-AE0.81-test-04.zip` 的 SHA-256 为 `6753A9B1267559C31861D4DCCB135D00222759038BC8AB9B06F9D8233D185F73`。82 项测试通过，2 项可选联网测试跳过，解压件通过宿主回归。包 03 已备份到 `%USERPROFILE%\AssetEditor\PluginBackups\git-manager-0.6.2-test03-before-test04-20261226-111951\previous`。包 04 已安装并核对三个文件，DLL 哈希以 `CF499ACB` 开头。启动 AE v0.81 后日志确认插件注册，待用户验收，未发布。

## 原生 AE 界面反馈 · v0.6.2 测试包 03 · 2026-12-26

- [公共样式](Editors.GitManager/GitStyles.xaml)改为直接沿用 AE 原生控件。移除了面向 BetterUI 的样式合并、可选资源、条件模板和主题覆盖测试。管理窗口打开时，侧栏文件操作仍禁用，文件行保持透明。刷新本地状态时远程列表也保持透明，刷新完成后恢复交互。
- [提交历史](Editors.GitManager/DiffView.xaml)左侧的提交和文件列表使用原生选中底色，移除蓝色竖线和虚线框。其他管理页的列表标记保留。[提交说明](Editors.GitManager/ChangeList.xaml)及[Git 环境详情](Editors.GitManager/GitPanel.xaml)取消折叠。已更新中英文指南和四张示例图。包 02 的顶部标签及 Git 业务逻辑保持不变。
- 用 AE v0.81 原生控件和独立 Git 仓库复现包 02 的两处灰块。包 03 在中文深浅主题 150% 和英文深色主题 125% 下离屏核对了 66 个文件的侧栏、管理期间的禁用状态、远程刷新、提交历史、干净工作区及本地管理页。原生深浅主题均能解析 25 个动态资源键。预览在本机 `.local/native-gui-9a3fc08e/test03-*/`。[离屏宿主](Test.GitManager.Host/Program.cs)新增禁用底色、选中态和常显内容的回归检查。
- `packages/test/GitManager-0.6.2-AE0.81-test-03.zip` 的 SHA-256 为 `5A8C223F383C6A0AE616BFCCA14D6F469514D7E9F2F72D48C2795B64858D3EFE`。82 项自动化测试通过，2 项可选联网测试跳过。解压件通过离屏宿主回归。AE 退出后用 v0.81 安装器安装，3 个文件与测试包逐一匹配。包 02 备份在 `%USERPROFILE%\AssetEditor\PluginBackups\git-manager-0.6.2-test02-before-test03-20261226-110637\previous`。两个测试包均显示 0.6.2，包 03 的 DLL 哈希以 `CC5DCABF` 开头。未启动日用 AE，待用户验收，未发布。

## 原生 AE 侧栏标签 · v0.6.2 测试包 02 · 2026-12-26

- [侧栏标签](Editors.GitManager/SidebarTabs.xaml)共用无边框模板。选中项用 AE 主题底色区分，悬停时只改变未选中项底色，键盘焦点用标题加粗提示。已移除灰色外框、焦点虚线和底部蓝线。保留等宽布局、长标题省略及提示，未改动 AE、其他插件或 Git 逻辑。
- [离屏宿主](Test.GitManager.Host/Program.cs)新增深浅主题检查，切换两页后核对标签等宽，并逐行检查底色，覆盖最后一行像素。本机另用 v0.81 主窗口及模拟数据，在原生深浅主题下分别验证 100%、125%、150%、200% 缩放。切页、模拟悬停与焦点、搜索和展开状态保留、隐藏与重新显示均通过。解压件在 150% 下另验证了运行中切换深浅主题。预览在 `.local/native-tabs-799d301f/test02-*/`。
- `packages/test/GitManager-0.6.2-AE0.81-test-02.zip` 的 SHA-256 为 `8D5BDCBF32BF8B2969B6EE2009065DF5AE7F4893FCB3B04C7F6AFA838DA1DE95`。自动化测试 82 项通过，跳过 2 项可选联网测试。解压件通过宿主回归，3 个文件与开发副本一致。[run.cmd](run.cmd) 的 `--check` 已通过。
- 按用户要求通过 AE v0.81 安装器将测试包 02 装入日用环境。正常启动后核对 3 个文件的 SHA-256，日志确认已注册 Git Manager 0.6.2，BetterUI 仍禁用。原版 0.6.1 的 4 个文件已校验备份到 `%USERPROFILE%\AssetEditor\PluginBackups\git-manager-0.6.1-before-0.6.2-test02-20261226-104919\previous`。待用户验收，未发布。

## v0.6.1 正式版 · 2026-12-24

- **发布结果**　[正式 ZIP](https://github.com/Szy-Cathay/TheAssetEditor-Plugin-GitManager/releases/download/v0.6.1/git-manager-0.6.1.zip) 共 257,051 字节，SHA-256 为 `118A2DDFAFE7854C24F53620B69013E6FE1786882FD3E4B2BE99886EA88860E0`。标签 [v0.6.1](https://github.com/Szy-Cathay/TheAssetEditor-Plugin-GitManager/tree/v0.6.1) 对应 `0d3696c`。[主分支构建](https://github.com/Szy-Cathay/TheAssetEditor-Plugin-GitManager/actions/runs/51613582898)和[标签发布](https://github.com/Szy-Cathay/TheAssetEditor-Plugin-GitManager/actions/runs/51614396140)均成功，每次 82 项通过、2 项可选的匿名联网测试跳过。已验证附件来源证明、工作流、标签和提交。
- **正式包复核**　从 GitHub 下载的 DLL 与测试包 02 的 1,651 个方法签名及 IL、WPF 资源、四种语言资源均匹配，语言文本比较时统一换行。使用 v0.81 安装器验证全新安装与从 0.3.5 升级，逐一核对 4 个文件。正式包通过离屏加载、远程页面、本地 Git、冲突及按钮等宽检查。
- **安装与市场**　日用 Git Manager 0.3.5 已备份，并已安排 0.6.1 在下次完整启动时安装，未中断正在运行的 AE。核对时在「文件 → 设置 → 插件 → 已安装」检查版本和加载状态。[市场清单](https://theasseteditorgroup.github.io/TheAssetEditor-Plugins/plugins.json)由上游定期刷新，发布后首次检查仍列出 0.3.5。旧清单下可直接使用上述 ZIP。
- **本机接续**　正式包与清单位于 `packages/release/0.6.1/`，发布凭证、验收结果和回收记录位于本机 `.local/release-061/`。保留两个 JadeGuard 样例与私有验收仓库，均未纳入插件源码。清理后如需使用 `run.cmd`，请先按指南重新生成开发副本。
- 本版适配 Windows 上的 AE v0.81，插件 ID 为 `git-manager`。新增可选的 GitHub 账号核对、建仓、克隆、分支同步、Git LFS 和打包排除。原有本地操作无需账号。见[中文指南](README.md)、[英文指南](README.en.md)及[发布页](https://github.com/Szy-Cathay/TheAssetEditor-Plugin-GitManager/releases/tag/v0.6.1)。
- 用户验收了测试包 01 的主要界面。包 02 修复了反馈的「获取」按钮宽度，原版与 BetterUI 深浅色离屏复核通过。用户随后批准以包 02 转正。v0.81 基线通过 84 项测试，含可选的联网克隆。真实私有仓库的双向同步和 LFS 测试使用包 01。首次浏览器授权和系统安装流程未用真实账号重新操作。
- 换设备后，使用[重建和验证说明](README.md)初始化固定的 AE 子模块。用 `git switch --detach v0.6.1` 查看发布源码。开发调试可运行 [new-demo.ps1](scripts/new-demo.ps1) 生成不带远程地址的新 JadeGuard。只发布标签工作流生成的 ZIP 与清单。下方记录按当时的开发状态保留，临时目录可能已清理。

## GitHub 远程管理按钮宽度 · v0.6.1 测试包 02 · 2026-12-24

- 测试包 01 在 AE v0.81 中与正式版 MCP 2.6.0、BetterUI 1.0.0 同时加载，MCP 打开 JadeGuard 并读到分支和面板状态。用户验收时指出「获取」比同排按钮窄，其他 GUI 未发现问题。
- 包 02 让「获取」沿用强调样式，与同排按钮共用 82 的最小宽度，长译文仍能扩展。离屏宿主新增中文五个按钮实际等宽检查。原版 AE 和 BetterUI 深浅色均通过，150% 缩放下中文按钮均为 123 × 42 像素。v0.81 自动化测试 84/84，解压件宿主验证通过。对照记录在本机 `.local/gm061/width-02/`。
- `packages/test/GitManager-0.6.1-AE0.81-test-02.zip` 的 SHA-256 为 `44475412A71611FA75F6665AC64AFA82CC04E56ABAC26CD0B92E386866C4BF23`。开发目录已同步，尚未覆盖日用安装或发布。此前的真实 GitHub 验证使用包 01。

## GitHub 私有仓库后台验收 · v0.6.1 测试版 · 2026-12-24

- 使用同一份 v0.81 测试包 01 的 DLL，从后台调用 Git Manager 实际命令。已登录账号的在线核对、创建并关联私有空仓库、首次发布、私有克隆、获取、快进拉取、双向推送和 GitHub LFS 上传下载通过。测试只用了脚本生成的 JadeGuard 样例和小型二进制文件。
- 私有验收仓库已按约定保留。远端仅有 main、6 条样例提交、4 个文件，无标签。两端工作区干净，所有 3 个 LFS 版本的 SHA-256 均匹配。本机证据位于 `.local/gm061/accept-ec5f772b/GitHub验收记录.md`。
- 本轮没有启动新窗口或改动其他插件。已有登录状态下未测试首次浏览器授权。桌面 GUI 人工验收及正式版 MCP 2.6.0 与 Git Manager 0.6.1 的同进程联动尚未验证。仍为候选包，未发布。

## 远程管理联合回归 · v0.6.1 测试版 · 2026-12-24

- **LFS 换版**　同步核对检查待传输历史中的实际指针内容。拉取后如果仍有资源待还原，完成提示及侧栏会显示数量，用户到「GitHub 远程管理 → Git LFS」确认下载。不同大小换版及同尺寸只改 1 字节并混合提交 Lua 均通过双端哈希比对。
- **排除 Git 文件**　提示出现时点击「从 Pack 排除 Git 文件…」，核对文件后确认。只更新当前项目的打包排除设置，保留文件与 Git 跟踪。支持 v0.81 的 `aeproject.json` 和新版 `.aeproj`。设置变更时拒绝旧确认。
- **验证**　v0.81 与上游快照 `431537a28` 各 84/84，原版与 BetterUI 深浅色离屏检查通过。配套的 AE MCP 2.5.1 本地候选版通过常规 111 项及 Git Manager 0.3.5、0.6.0、0.6.1 三组专项。v0.81 实机用 MCP 在 JadeGuard 副本完成排除、构建、重开、同步、冲突中止和手动合并。公开模板匿名克隆成功。通过测试专用命令调用远程管理模型，写入仅到本机裸仓库。原件未变。真实账号、私有仓库、GitHub 写入、云端 LFS 和桌面交互仍待验收。
- **测试记录**　测试包 01 的 SHA-256 为 `AF755475A5D5FF08A2A847B2B95BC71E18623BFEAF899F01823EFDED75AD9AAF`。联合测试记录在本机 `.local/gm061/live-13b40d2c/测试记录.md`。构建入口同下。

## GitHub 远程管理第三阶段 · v0.6.0 测试版 · 2026-12-24

- **克隆和打开**　从「Git → GitHub 远程管理 → 克隆仓库」输入 GitHub.com HTTPS 地址，选择存放位置。只克隆到新文件夹，不覆盖已有目录。克隆完成后可以选择根目录或子目录中的 AE 项目，核对输出路径再打开。v0.81 打开 `aeproject.json`，对仅有 `.aeproj` 的项目提示版本要求。按上游源码构建时优先识别同目录的 `.aeproj`，打开旧项目时使用 AE 自带的升级流程。
- **建仓**　使用 GitHub CLI 登录的个人账号，默认新建私有空仓库，可明确选择公开。确认时显示账号、仓库名称、可见性和可选的本地关联。创建前再检查账号。建仓与上传分开，用户核对提交后使用「发布当前分支」上传。
- **大文件**　「Git LFS」可在当前仓库启用 LFS、按扩展名添加或移除标准跟踪规则、查看文件大小及下载状态。修改规则后需提交 `.gitattributes`，不会迁移旧历史。克隆和拉取时先保留指针，确认后下载实际文件。克隆后仍有指针时先下载再从该页打开。推送前检查待发送历史中的 LFS 指针及仓库配置。
- **验证**　AE v0.81（`55ccbcb58`）和上游源码快照（`431537a28`）各通过 82 项测试，无跳过。[新增测试](Test.GitManager/ProjectSetupTests.cs)包含匿名克隆 AE 官方公开模板到中文目录、模拟 GitHub CLI 建仓与账号切换，以及用真实 Git 和 Git LFS 在隔离仓库中完成发布、克隆、下载与内容比对。v0.81 离屏宿主加载解压件，通过原有本地流程和新增页面检查，使用真实文件夹加载器及模拟的项目注册服务。原版与 BetterUI 深浅色预览保存在本机 `.local/gm060/themes-f80ca5/`，四种语言各 358 个键及占位符已核对。
- **本机交付与接续**　`packages/test/GitManager-0.6.0-AE0.81-test-01.zip` 共 177,605 字节，SHA-256 为 `470285A11428F9D6DE544BE9B71C579E3085B0AF5A44DBDA9FF039C60DE09325`。根目录 `DevPlugins/git-manager` 中的三个交付文件与解压件一致。换机后使用 v0.81 子模块、Git for Windows 和 Git LFS，在项目根目录运行 `./scripts/package-test.ps1 -Isolated`，如需公开模板联网测试可先设置 `$env:AE_GM_TEST_PUBLIC_FETCH='1'`。日用 AE 仍为插件 v0.3.5，JadeGuard 原冲突保留。待统一验收桌面操作、真实账号授权、私有仓库建仓与同步、GitHub 上的 LFS 传输。三个阶段的改动均在本机工作区，未提交、推送或发布。

## GitHub 远程管理第二阶段 · v0.5.0 测试版 · 2026-12-24

- **入口与分支**　「Git → GitHub 远程管理」新增拉取、推送、发布当前分支和跟踪操作。可将当前分支改为跟踪选中的远程分支、取消跟踪，或新建同名本地跟踪分支。新建后仍留在原分支。同步目标由当前分支的上游决定，选中列表行不会改动跟踪关系。
- **核对与拉取**　先确认获取远程记录，再核对仓库、方向、提交总数及最近 100 条、文件净变化和逐文件差异。未保存的 AE 编辑、未提交或未跟踪文件、合并未完成、同名忽略文件碰撞、当前项目配置被移除会阻止拉取。可快进时更新项目文件，有分叉时另行确认合并，交给「本地仓库管理 → 合并与冲突」处理、提交或中止。分叉预览以共同祖先为基准显示远程一侧的改动。
- **推送**　未跟踪的当前分支可在已关联的仓库发布为同名新分支并设置跟踪。已有同名分支须先明确跟踪。程序会核对已提交历史中的大文件和项目配置，超过 100 MiB 的普通文件阻止推送。待确认的提交、远程地址和服务器分支会在发送前复核，使用固定的提交 ID 和单个目标分支，不强推、不附带标签。未提交内容留在本地。
- **测试**　AE v0.81（`55ccbcb58`）与上游源码快照（`431537a28`）各通过 76 项测试，无跳过。随后把历史大文件测试调整为用小文件替换大文件，两套基线单独复测该项均通过。 [专项测试](Test.GitManager/RemoteSyncTests.cs)将网络传输指向临时本地裸仓库，使用实际 Git 验证发布、推送、拉取、取消、改绑、分叉、冲突与中止，以及目标发生变化等情况。联网测试仅匿名读取官方模板。隔离的 v0.81 宿主验证解压件、跟踪与核对页及原有本地操作。原版及 BetterUI 深浅色离屏预览位于本机 `.local/gm050/themes-55fd04/`。四种语言各 288 个键及占位符已核对，v0.81 宿主缺少俄语基础包，未作俄语界面验收。
- **本机交付**　`packages/test/GitManager-0.5.0-AE0.81-test-01.zip` 共 151,767 字节，SHA-256 为 `D1ED0EB1735EC3B39F49734E1896BA0B9BE45179A71840CD1EE0875C2921E3CB`。独立重建的 DLL 哈希与隔离打包结果不同，故根目录 `DevPlugins` 改用已通过回归的隔离构建，三个交付文件与解压件逐个匹配。 日用 AE 仍加载 v0.3.5，原 JadeGuard 示例保留冲突。未提交源码、向 GitHub 写入或发布。接续开发继续使用 v0.81 子模块及第一阶段记录的上游基线。后续处理克隆、新建 GitHub 仓库及 Git LFS 工作流。真实账号授权、私有仓库、真实远程推送与桌面交互待远程功能完成后统一验收。

## GitHub 远程管理第一阶段 · v0.4.0 测试版 · 2026-12-24

- **试用入口**　从「Git → GitHub 远程管理」或 Git 侧栏进入。可以关联已有的 GitHub.com HTTPS 仓库、修改地址、解除关联、手动获取远程分支。已设置上游的分支会显示领先和落后数量。打开项目或刷新本地状态不会自动联网。本次会话内修改地址后，先获取新地址的分支才重新显示记录。重启后的本地记录可能过期。
- **操作范围**　只在仓库根项目允许管理远端。获取操作使用 Git 的原子更新，只更新对应的远程跟踪分支，清理已在远程删除的分支记录。工作文件、暂存区、本地分支及标签保持原样。特殊映射、地址改写和 SSH 等不支持的配置不能在本界面操作。拉取并合并、推送、设置上游、克隆及新建 GitHub 仓库留待后续。
- **账号与工具**　支持 Git Credential Manager 浏览器登录、本机账号列表、可选的 GitHub CLI 检测、登录和在线验证。两套账号分别显示。经确认可用 WinGet 安装 GitHub CLI，备用入口打开官网。插件不保存密码或令牌。界面已提供中、英、法、俄四种语言。
- **兼容性与测试**　固定的 AE v0.81 子模块 `55ccbcb58` 和本机上游源码快照 `431537a28` 分别编译测试，各通过 68 项，均无跳过。前者使用 `aeproject.json`，后者通过 `AE_PROJECT_FILE` 读取 AE 当前打开的 `.aeproj`。仅 v0.81 做了宿主加载和打包。上游版尚需等新宿主正式发布后实测。复测时可在独立源码副本中将 MSBuild 的 `AeRoot` 指向以目录分隔符结尾的上游源码目录，执行 `dotnet test Test.GitManager -c Release`。环境变量 `AE_GM_TEST_PUBLIC_FETCH=1` 会启用对 AE 官方插件模板的匿名获取测试，默认跳过该项。
- **实测**　真实 Git 验证了分支更新与删除、两边各领先一次提交、已有暂存和未暂存内容保持不变。解压件在 v0.81 隔离宿主通过远程配置、账号页、本地操作及合并冲突回归。原版和 BetterUI 的深浅主题已离屏检查，本机预览位于 `.local/gm040/themes-99e7ec/`。浏览器授权、私有仓库访问和 WinGet 安装仍待实机验证。
- **本机构建**　`packages/test/GitManager-0.4.0-AE0.81-test-01.zip` 共 132,813 字节，SHA-256 为 `538D79A6361AD22049E44339BD9F6A0491A50BEBB8928421484D364A4E06A22D`。按 [打包脚本](scripts/package-test.ps1) 生成的开发 ZIP 含一层目录。解压件与根目录开发副本的三个交付文件逐一匹配。未提交、发布或替换日用 v0.3.5。日用 AE 正在运行，另有 `asset-editor-mcp.install` 待处理，因此 `run.cmd --check` 按预期拦截了桌面试跑。待正常重启 AE 处理完插件变更并退出后，再按 [开发者说明](README.md) 试跑。原 JadeGuard 示例的 `armour.lua` 冲突仍保留。

## v0.3.5 收尾 · 2026-12-24

- **正式交付**　[发布标签 v0.3.5](https://github.com/Szy-Cathay/TheAssetEditor-Plugin-GitManager/releases/tag/v0.3.5) 对应提交 `ae024ed6e7936ff84fbb58fa9818a0d4d5257b43`。[正式构建](https://github.com/Szy-Cathay/TheAssetEditor-Plugin-GitManager/actions/runs/51296313813)通过 43 项测试，已核对 GitHub 构建来源证明。正式 ZIP 为 `git-manager-0.3.5.zip`，162,110 字节，SHA-256 为 `6016e6fe401af4da2cdb05a662eb6616eb0792f967ecd33894ce9f9935ea7936`。
- **市场与说明**　[官方收录 PR #8](https://github.com/TheAssetEditorGroup/TheAssetEditor-Plugins/pull/8) 已合并。[在线清单](https://theasseteditorgroup.github.io/TheAssetEditor-Plugins/plugins.json)中的 `git-manager` 版本、宿主、提交和下载地址与正式发布一致。按清单链接下载的 ZIP 与本地正式包大小和哈希一致。[中文指南](README.md)、[英文指南](README.en.md)和[个人插件目录](https://github.com/Szy-Cathay/TheAssetEditor-Plugin)已补充市场安装入口，保留 ZIP 安装方式。
- **验收与安装**　用户已验收 0.3.5 测试版，并批准下节所述的安装流程调整。正式包已在隔离的 AE v0.81 宿主验证安装、覆盖安装、加载和本地 Git 操作。日用 AE 的插件目录内 4 个文件与正式 ZIP 逐一匹配，启动日志确认注册 `git-manager` 0.3.5。收尾时未在桌面重复点击市场安装，也未实际通过 WinGet 安装 Git。
- **本机保留**　正式 ZIP 和清单位于 `packages/release/0.3.5/`。安装与发布核验记录、测试备份和原 JadeGuard 示例留在本机，示例的 `armour.lua` 合并冲突保持原样。下方旧记录中的测试包、临时预览、开发副本和构建缓存已移入回收站，旧路径仅供追溯。
- **换设备接续**　日常使用按[安装指南](README.md)操作。开发时克隆本仓库的 `main`，按指南末尾的「重建和验证」初始化固定到 v0.81 的子模块、构建并测试。需要复刻正式包源码时先检出 `v0.3.5`。用 [new-demo.ps1](scripts/new-demo.ps1) 生成独立示例。当前版本的本地 Git 功能已交付，远程拉取、推送及 GitHub 账号管理留待后续立项。

## v0.3.5 正式版 · 2026-12-23

版本标签 `v0.3.5`，插件 ID `git-manager`，适配正式版 AE v0.81（`55ccbcb58f4a58337b276973e9e2cffe086cc429`）。本版支持本地 Git 管理。远程拉取、推送和 GitHub 账号功能未包含在内。

- 用户已验收 0.3.5 测试版，并确认发布前的安装流程调整。保留经授权的系统 WinGet 安装。备用入口只打开 Git 官方下载页，安装由用户在 AE 外完成。删除直接下载及启动安装程序的代码，同步更新清单和四种语言的界面文案。Git 仓库操作逻辑不变。
- 修改后 Release 构建、43 项测试和解压件离屏宿主验证通过。安装流程使用模拟的安装器和浏览器，未实际安装 Git。已核对官网下载页及备用入口预览。当时的开发测试包 `GitManager-0.3.5-AE0.81-test-release.zip` 的 SHA-256 为 `2F0B8B72F3D53D4CC00B1595683C46EF0CDF66FD38B9568DE31CD7F10A0D48B8`。
- 从 [正式发布页](https://github.com/Szy-Cathay/TheAssetEditor-Plugin-GitManager/releases/tag/v0.3.5)下载 `git-manager-0.3.5.zip`，以正式附件的 GitHub 来源证明和校验值为准。正式附件由标签触发 [AE 共享工作流](.github/workflows/build.yml)重新构建，根目录直接含清单。市场收录状态以 [AE 在线目录](https://theasseteditorgroup.github.io/TheAssetEditor-Plugins/)为准。
- 换设备时克隆仓库并按 [README](README.md) 初始化子模块、构建和测试。开发验证请生成独立 JadeGuard 示例。本机配置、临时示例和测试 ZIP 不随源码同步。

## 第三阶段 BetterUI 圆角修正 · 2026-12-23

本轮交付 **0.3.5 测试版**，面向正式版 AE v0.81。用户已确认 0.3.4 的仓库管理入口和冲突提示，反馈 BetterUI 下部分控件仍为直角。

- 复现了 Git 侧栏先创建、BetterUI 后加载时按钮和输入框保留原版模板的问题。上版只验证了 BetterUI 先加载的顺序。[HostStyle](Editors.GitManager/HostStyle.cs) 跟随宿主当前的控件样式，再应用插件的布局和状态设置。[共享样式](Editors.GitManager/GitStyles.xaml)让列表悬浮、选中背景及标记跟随主题切换圆角。未更改 Git 操作逻辑、AE 或 BetterUI。
- Release 构建和 41 项测试通过。[解压件离屏测试](Test.GitManager.Host/Program.cs)新增在已创建的侧栏上两次加载和移除主题的回归检查。使用 BetterUI 1.0.0 验证两种加载顺序、运行时停用和重新启用，连同原版深浅主题共 6 组侧栏预览，见本机 `.local/cc35-final/`。另在原版和 BetterUI 的深浅主题下各验证 24 个界面状态，见 `.local/cg35/`。未启动日用 AE，实际桌面效果待验收。
- 测试包 `packages/test/GitManager-0.3.5-AE0.81-test-01.zip`，111,100 字节，SHA-256 为 `A209845D9CBDE076BA9933A9B5A195B6EA3F5B64AC036399F707EB2AF1EBFA76`。开发副本的三个交付文件与解压件一致。`run.cmd` 和 `.local/verify-e9ef8482/run-JadeGuard.cmd` 通过 `--check`。原示例 `.local/demo-87ef3e24/JadeGuard` 的 `armour.lua` 冲突仍保留。

## 第三阶段固定仓库管理入口 · 2026-12-23

本轮交付 **0.3.4 测试版**，面向正式版 AE v0.81。用户已确认 0.3.3 的侧栏与切页修正通过，随后反馈冲突时难以找到仓库管理入口。

- [侧栏](Editors.GitManager/ChangeList.xaml)固定使用「本地仓库管理」，[面板模型](Editors.GitManager/PanelActions.cs)统计整个仓库的未解决冲突文件。数量大于零时显示橙色警告图标和数字，悬停提示与辅助说明同步。四种语言的引导文案均指向固定入口。保留原有命令、合并流程和打开时的页签选择。
- Release 构建和 41 项测试通过。[解压件离屏测试](Test.GitManager.Host/Program.cs)验证实际 Git 合并时冲突文件从 0 增至 2、逐个解决降至 1 和 0，在合并提交前隐藏标记。原版 AE 和 BetterUI 1.0.0 的深浅主题均验证了 0、1、2 个冲突时的侧栏，常规和窄版预览位于本机 `.local/badge34a/`。未启动日用 AE，实际桌面效果待验收。
- 测试包 `packages/test/GitManager-0.3.4-AE0.81-test-01.zip`，109,746 字节，SHA-256 为 `4BF4F7EE571AC269011651B4FF87A5CA4D9B1AE454B022FE693293DB7AC22322`。开发副本的三个交付文件与解压件一致。`run.cmd` 和 `.local/verify-44cdf7f3/run-JadeGuard.cmd` 通过 `--check`。原示例 `.local/demo-87ef3e24/JadeGuard` 的 `armour.lua` 冲突仍保留。

## 第三阶段侧栏布局与切页反馈 · 2026-12-23

本轮交付 **0.3.3 测试版**，基线为正式版 AE v0.81。未更改 AE、BetterUI 或 Git 操作逻辑。

- [侧栏标签](Editors.GitManager/SidebarTabs.xaml)与[宿主适配](Editors.GitManager/SidebarTabs.xaml.cs)在主窗口为「Pack 文件浏览器」和「Git 管理器」添加同一排标签。默认显示文件树，两个视图保留各自状态。「视图」菜单继续使用 AE 的可见性设置。只在下方控件的独立集合视图中过滤 Git，不移除其他插件或重写面板高度。找不到预期布局时沿用原生下方面板。
- [Git 侧栏](Editors.GitManager/GitPanel.xaml)固定滚动条占宽，无溢出时隐藏滚动条。[仓库管理](Editors.GitManager/RepositoryModel.cs)在点击时立即切换高亮，加载完成后更新列表和详情，失败时恢复原高亮。Git 执行、恢复、冲突处理、侧栏模型等 12 个文件的 SHA-256 与改动前一致。
- 测试包 `packages/test/GitManager-0.3.3-AE0.81-test-01.zip`，109,322 字节，SHA-256 为 `CCD3364894A7B8DB8843417F42535FE7F4944EBE93FD9A7E8A1C74C03681A499`。Release 打包、41 项测试和解压后的[离屏宿主流程](Test.GitManager.Host/Program.cs)通过，包括滚动条显隐、内容宽度、滚动到底及加载前后的页签底色。另行重编译时 AE Shared.Ui 有 150 条警告，生成的 DLL 校验值不同。开发入口已对齐打包时的副本，三个交付文件与解压件逐一匹配。
- 本机 `.local/SidebarCheck/` 使用 v0.81 主窗口、原版 AE 和 BetterUI 1.0.0 的深浅主题，配合独立冲突示例 `.local/demo-5cb0cb8a/JadeGuard` 进行离屏验证。每种主题验证 10 次切页、模拟悬浮消失、读取失败回退、文件树展开与搜索保留、侧栏宽度及其他插件面板共存。预览见 `.local/ui33-final/界面对照.md`。实际桌面键鼠、Ctrl+Shift+F 焦点及连续切页观感待用户验收。
- `run.cmd` 和 `.local/verify-18097cf0/run-JadeGuard.cmd` 通过 `--check`。后者打开原示例 `.local/demo-87ef3e24/JadeGuard`，本轮检查时 `main` 上有 `armour.lua` 冲突，原样保留。未操作前台窗口，未安装、提交或发布。其他电脑按 [README](README.md) 重新构建并生成示例。

## 第三阶段双主题界面优化 · 2026-12-23

本轮交付 **0.3.2 测试版**，基线为 AE v0.81。插件复用原版 AE 和 BetterUI 的主题资源，无需单独安装 BetterUI。

- [共享样式](Editors.GitManager/GitStyles.xaml)统一侧栏、仓库管理、历史、差异、提交核对、冲突编辑和设置页的交互反馈。侧栏按工作区状态收起空内容，提交短编号统一为 10 位。仓库管理将分支操作和名称输入分组，区分实际检出分支与所选行。
- [视图](Editors.GitManager/Views.cs)修正列表重载后详情已有值但选中行索引仍为 -1 的问题。[离屏宿主](Test.GitManager.Host/Program.cs)新增选中项、索引、可见标识、空状态、分组和切页检查。Git 执行、恢复、冲突处理等 12 个核心文件的 SHA-256 与本轮改动前一致。
- 测试包 `packages/test/GitManager-0.3.2-AE0.81-test-01.zip`，105,912 字节，SHA-256 为 `C5A7847EF5B7C522D7EE40E21673F4C65C6F6F9284A1828F572C5093879D2AA6`。Release 构建无警告、无错误，41 项测试全部通过。ZIP 解压后用 v0.81 文件夹插件加载器验证启动、提交、分支、贮藏、标签、恢复和合并冲突流程。根目录开发副本的三个交付文件与解压件一致。
- 本机用 AE v0.81 原版资源及 BetterUI 1.0.0 分别运行深浅主题离屏流程，每种生成 24 张预览。对照索引位于 `.local/ui32-final/界面对照.md`，含标题栏的预览位于 `.local/ThemeCheck/`。悬浮由测试控件模拟，实际桌面连续切页、焦点与鼠标反馈待验收。
- 根目录 `run.cmd` 和本机 `.local/verify-7b0c11dd/run-JadeGuard.cmd` 均通过 `--check`。后者临时加载解压件并打开原有示例，无需安装。未启动或关闭日用 AE，未安装、提交、推送或发布。其他电脑可按 [README](README.md) 重建插件并生成新的示例项目。

## 第三阶段界面修正 · 2026-12-23

本轮交付 **0.3.1 测试版**，基线仍为 AE v0.81。根据桌面反馈修正本地仓库管理的标题栏、切换页签时的白闪和交互配色。

- [窗口创建](Editors.GitManager/PanelActions.cs)使用宿主的 `CustomWindowStyle`，BetterUI 可识别标题栏与窗口按钮。[页签及操作按钮](Editors.GitManager/RepositoryView.xaml)和[列表行](Editors.GitManager/GitStyles.xaml)使用宿主动态资源，不引入 BetterUI 依赖。
- [仓库模型](Editors.GitManager/RepositoryModel.cs)保留五个页签实例，新数据就绪后一起更新选中项、列表和详情。读取期间保留旧内容，拦截重复输入，避免禁用整页。[离屏宿主](Test.GitManager.Host/Program.cs)增加了切页过程、列表启用状态和页签实例复用检查。
- 测试包 `packages/test/GitManager-0.3.1-AE0.81-test-01.zip`，103,065 字节，SHA-256 为 `4A9B754AA4D1826C36248624E49DD6B2BD44589DFDD5A66EFBFB27A626AAD065`。Release 构建、41 项测试及 ZIP 解压后的离屏宿主流程通过。验证目录为 `.local/verify-516e0f4b/`，开发副本的三个交付文件与解压件一致。
- 额外用 v0.81 源码构建的真实主题资源及本机 BetterUI 1.0.0 DLL 离屏渲染，核对原生深色、BetterUI 深浅色、列表与页签悬浮、选中、读取中和切页完成状态。使用测试控件模拟悬浮。预览和本机检查程序位于 `.local/ThemeCheck/`。未在前台打开新版，实际连续切页观感待桌面确认。
- 根目录 `run.cmd` 和本机 `.local/verify-516e0f4b/run-JadeGuard.cmd` 均已通过 `--check`。后者只在本次启动时附加示例打开助手。上一版后台测试记录在 `.local/JadePilotA/测试记录.md`。原示例已完成合并和恢复，main 为 `7e8f8ff`，护甲 70。若需重测初始冲突，按 README 生成新示例。

## 第三阶段 · 2026-12-23

本轮交付 **0.3.0 本地测试版**，AE v0.81 基线保持不变。前三阶段计划内的本地管理功能已实现，等待桌面联合验收。尚未接入 GitHub 远程管理。

### 功能入口和保护

- [仓库窗口](Editors.GitManager/RepositoryView.xaml)与[操作模型](Editors.GitManager/RepositoryModel.cs)从顶部 Git 菜单或侧栏打开，提供本地分支、轻量标签、贮藏、版本恢复和合并冲突五页。写文件前检查原项目、AE 未保存编辑及排除规则，工作区变动交给宿主原生监听器。项目配置变动会提示重开。
- [仓库操作](Editors.GitManager/RepositoryActions.cs)在写入前复核目标引用和仓库状态。删除分支检查祖先关系并使用安全删除。普通分叉合并停在提交前等待核对。贮藏应用失败或冲突时保留记录。Git for Windows 2.55 的全局字面路径选项会干扰贮藏未跟踪文件后的清理，仅不接收文件路径的贮藏写入命令关闭该选项。
- [版本恢复](Editors.GitManager/Recovery.cs)支持从标签或历史提交恢复单文件、整版及撤销未暂存变化，保留原历史。选择一方、撤销和中止等操作会在仓库外备份。内置 [冲突编辑器](Editors.GitManager/ConflictDocument.cs)校验 UTF-8、文件大小、冲突标记和原始内容。具体边界、备份目录和测试步骤见 [使用说明](README.md)。

### 交付与验证

`packages/test/GitManager-0.3.0-AE0.81-test-01.zip`，102,181 字节，SHA-256 为 `1A7699611EE16D47982D60A5D9BB9DA0BDC400F2D445E169CAE1CCBE05B9F4E6`。保留 0.1.0 和 0.2.0 的原始测试包。

- Release 构建和 41 项自动测试全部通过。[新增测试](Test.GitManager/RepositoryActionTests.cs)包含快进与双父提交、冲突两方选择、修改与删除冲突、手动处理、中止、并发改写、标签恢复、未跟踪与忽略文件碰撞、贮藏顺序变化等。
- ZIP 回读的三个文件与开发插件逐个比对一致。[离屏宿主](Test.GitManager.Host/Program.cs)从解压后的目录加载成功。用 AE 真实文件监听器和 Git 2.55.0.windows.5 验证分支切换后的文件增删与内容刷新、未保存编辑拦截、标签、贮藏、合并和手动解决。确认框由程序模拟。20 张界面预览存于 `.local/verify-dee83e02/preview/`。
- [示例生成脚本](scripts/new-demo.ps1)已生成 `.local/demo-87ef3e24/JadeGuard`。本机使用 `run.cmd` 临时加载，按 README 打开此目录。已核对主分支、试验分支、标签、贮藏、合并预览及仓库完整性。示例初始状态为干净的 `main`，没有远端。
- `run.cmd --check` 通过。本轮没有启动或修改日用 AE，没有实际安装 Git 或插件。实际桌面交互、BetterUI 共存、无 Git 系统安装及用户验收仍待验证。插件源码工作区未提交、未推送、未发布。

换设备后按 [README](README.md) 恢复 v0.81 子模块，构建并打包，需要示例时再生成。先根据本地实测反馈修正，再按后续安排接入 GitHub。

## 第二阶段 · 2026-12-23

第二阶段为 **0.2.0 测试版**，目标仍是官方 AE v0.81。按用户安排，待本地 Git 管理功能完成后再一起进行桌面实测。本版未安装到日用 AE，也未发布。

### 完成的功能

- [本地 Git 操作](Editors.GitManager/LocalGit.cs)支持初始化当前文件夹项目、状态、按路径暂存和取消暂存、提交、历史和文件差异。写入前重新检查项目归属和 Git 状态，遇到冲突或进行中的合并、变基等操作会阻止写入。初始化需确认路径，不自动修改排除规则。
- [文件列表](Editors.GitManager/ChangeList.xaml)区分已暂存与未暂存。同一文件可同时出现在两处。使用上级仓库时默认只显示项目内的未暂存文件，始终展示整个仓库的暂存区。项目外文件有箭头标记，暂存和取消暂存需额外确认。
- [提交核对](Editors.GitManager/PanelActions.cs)展示完整暂存列表、仓库、分支和身份，提醒未落盘编辑、项目外文件、分离 HEAD 及项目配置中的本机路径。身份变更仅用于本项目会话，草稿按项目在内存中保留。
- [历史与差异](Editors.GitManager/DiffModel.cs)按当前 HEAD 分页，每页 50 条。支持工作区、暂存区和历史提交的文本差异，限制大型文本的显示长度并单独提示二进制变化。

### 构建与验证

`packages/test/GitManager-0.2.0-AE0.81-test-01.zip`，68,598 字节。SHA-256 为 `05933E2AFA00D91DEACF2FFF64B99FDAC8C32FF1237B26971F963C9E5852224C`。保留第一阶段测试包，校验值与原记录一致。

- Release 构建及 27 项测试通过。[本地仓库测试](Test.GitManager/LocalGitTests.cs)覆盖首次提交、暂存后继续编辑、中文和特殊文件名、重命名、忽略文件、嵌套仓库、外部分支和暂存区变动、冲突保护、二进制、大文本和跨页历史等。
- ZIP 解压后逐项比对清单、DLL 和依赖清单。用 [离屏宿主](Test.GitManager.Host/Program.cs)和 v0.81 原生插件加载器验证启动、菜单、项目事件、按钮绑定、初始化、暂存和取消暂存、两次提交、历史切换、共享仓库确认及草稿恢复。Git 2.55.0.windows.5 操作真实隔离仓库，对话框决定由程序模拟。已查看 13 张离屏图，本机位于 `.local/verify-679fd8b7/preview/`。
- `run.cmd --check` 通过。尚未实测 AE 桌面交互、BetterUI 共存和无 Git 环境的真实安装。源代码工作区未提交，未配置远端，未推送。

### 接续

按 [README](README.md) 恢复 v0.81 子模块、构建、测试并生成新测试包。下一阶段计划实现本地分支、合并与冲突处理、恢复、标签和贮藏。涉及切换或覆盖文件时需先处理 AE 尚未保存的内容，并验证文件夹项目的刷新行为。GitHub 远程功能留在后续阶段。

## 第一阶段 · 2026-12-23

第一阶段版本为 0.1.0。工程为 `GitManager.slnx`，插件 ID 为 `git-manager`，目标为 Windows 上的 AE v0.81。子模块 `TheAssetEditor` 和本机已安装的官方 EXE 对应提交 `55ccbcb58f4a58337b276973e9e2cffe086cc429`。外部 AE 仓库的 master 使用另一套项目接口，不能直接替代该基线。

### 本轮实现

- [插件入口](Editors.GitManager/GitManagerPlugin.cs)注册侧栏、Git 菜单、启动检测和插件设置。宿主内置中英法语，另有俄文资源，需宿主提供俄语入口才能选用。
- [程序检测](Editors.GitManager/GitDiscovery.cs)检查首选路径、环境变量、注册表和常用安装目录，实际调用 `git.exe --version`。LFS 和凭据管理器只检查随 Git 安装的文件。
- [安装流程](Editors.GitManager/GitInstaller.cs)需用户确认，先用 WinGet。独立安装程序使用官方 GitHub 发行信息中的下载地址、大小和摘要，校验失败时停止。安装结束后再次检测。
- [仓库查询](Editors.GitManager/ProjectProbe.cs)仅处理 AE 当前可编辑文件夹，识别独立项目、上级仓库、分离 HEAD、空仓库和不可用状态。只读检查项目排除规则，提示可能进入 Pack 的 Git 文件。
- [状态更新](Editors.GitManager/GitPanelModel.cs)在 AE 线程截取项目状态，在后台调用 Git。切换主项目使旧查询失效。监听文件变动，面板可见时检查未保存编辑，重新激活 AE 时刷新。

### 测试交付

`packages/test/GitManager-0.1.0-AE0.81-test-01.zip`，33,514 字节。

SHA-256 为 `451C78D32193DF3C40FF3FD7ED49B2ADA8B97C2F7198B8D34CF3DD384C0A7BD9`。

- Release 构建通过。17 项自动测试全部通过，包括 Git 实际临时仓库、中文分支、嵌套项目、链接工作树、安装分支模拟和语言键检查。
- 从 ZIP 回读三个文件并逐个比对 SHA-256。使用 [离屏宿主](Test.GitManager.Host/Program.cs)加载解压后的插件，检查启动、菜单、项目切换、未保存标签页、设置生效和设置路径失效回退。已查看七张离屏预览。安装失败画面使用测试数据。
- 本机 Git 2.55.0.windows.5 检测通过。已验证 `run.cmd --check`。没有启动或接管日用 AE，未对用户环境安装 Git 或插件。未执行实际 WinGet、官方下载及安装。未提交、未推送、未发布。

### 待验收与接续

在 AE v0.81 中查看中文侧栏，切换普通 Pack、无仓库项目和上级仓库项目，试用刷新、插件设置及 BetterUI 共存。缺少 Git 的环境需要在独立 Windows 测试环境验证安装、取消、UAC 和重检。

换设备后按 [README](README.md) 恢复子模块、构建和重跑验证。个人路径、测试 ZIP、预览和编译输出不纳入源码。当前没有远端同步副本。
