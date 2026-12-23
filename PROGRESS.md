# Git Manager 开发进度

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
