# GameTimeGuard 游戏时间管家

> 只统计游戏窗口处于前台的时间；启动器、更新器、后台下载和挂机都不计入。

**当前版本：v0.2.15**（2026-12-05）

GameTimeGuard 是一个面向 Windows 10/11 x64 的本地游戏时间管理工具。它适合管理孩子的游戏时间，也适合希望控制自己游戏时长的玩家。

![中文界面](docs/screenshot-zh.png)

## 功能

### 只计算真正的游戏时间

- 仅当前台窗口属于已纳管游戏时计时；
- 游戏最小化、切到桌面、后台运行、挂机不计时；
- 同一时间只统计一个前台游戏；
- Steam、Epic、战网、Xbox、Game Bar 等启动器本身不计时；
- 更新器、安装器、补丁器、反作弊和运行库进程不计时；
- 窗口标题包含 `Updating / Downloading / Installing / Patching / 更新中 / 下载中 / 安装中` 等字样时不计时。

因此后台更新 30 分钟、启动器停在更新界面 30 分钟，都不会消耗游戏额度。

### 游戏发现

- Steam：注册表、`libraryfolders.vdf`、`appmanifest_*.acf`，并补充扫描各磁盘的 SteamLibrary；
- Epic：`LauncherInstalled.dat`、`Manifests/*.item`；
- 战网：`product.db` 与注册表安装路径；
- Xbox / Microsoft Store：`XboxGames` 目录与 Windows Game Bar 记录；
- Windows Game Bar：记录没有标题时，也会从 exe 版本信息、文件名和文件夹推导名称；
- 本机安装：读取注册表卸载信息中的游戏安装目录；
- 常见目录：`Games`、`Game`、`游戏`、`WeGameApps`、桌面/文档下的 `GAMES`；
- 支持手动添加任意 exe，也支持添加额外扫描目录与外接硬盘。

### 限额与执行

- 每日限额，默认 120 分钟，0 表示不限时；
- 可选每周限额，每周一 00:00 重置；
- 每日 00:00 重置；
- 可配置提前提醒（1–120 分钟）；
- 到点先请求游戏正常关闭，2.5 秒内未退出则结束进程树；
- 当天再次启动已纳管游戏时自动关闭并提示；
- 每周限额用完后，周一 00:00 前保持锁定。

### 限制游戏时段

- 可添加多条规则；
- 支持「每天 / 工作日 / 休息日」；
- 支持跨午夜，例如 22:00 到次日 06:00；
- 规则时段内禁止启动游戏，运行中的游戏会被关闭；
- 工作日/休息日可联网更新并缓存，失败时自动回退到本地周末规则；
- 可手动更新工作日/休息日。

### 家长控制

- 进入设置、退出程序、取消游戏监控、添加/移除游戏都使用同一个**设置密码**；
- 不再单独设置家长 PIN；
- 默认密码为 `1234`，首次进入设置后建议立即修改；
- 密码连续错误 5 次锁定 60 秒；
- 密码使用 PBKDF2-SHA256 加盐哈希保存在本地，不保存明文；
- 家长解锁 10 分钟后自动重新锁定；
- Windows 守护服务 `GameTimeGuardGuard`：安装后始终运行看门狗，程序被任务管理器结束后会自动重启；
- 所有用户登录时由服务启动程序；
- 服务以 LocalSystem 运行，普通用户无法停止；安装/卸载/正常退出需要管理员权限。

> 守护服务不是内核驱动，不能阻止管理员强杀。详见 [SECURITY.md](SECURITY.md)。

### 外观与使用体验

- 深色 / 浅色 / 跟随系统主题；
- 简体中文 / English / 跟随 Windows 显示语言；
- 深色模式下的滚动条、下拉框、复选框、密码框等完整适配；
- 游戏内剩余时间悬浮窗，支持拖到屏幕边缘自动吸附、折叠成小标签、鼠标靠近展开；
- 托盘图标、关闭按钮隐藏到托盘、单实例运行；
- 所有用户开机启动（HKLM，需要一次管理员授权）。

## 截图

| 深色中文 | 深色英文 |
|---|---|
| ![中文](docs/screenshot-zh.png) | ![English](docs/screenshot-en.png) |

## 快速开始

1. 从 [Releases](https://github.com/veboy0512/GameTimeGuard/releases/latest) 下载 `GameTimeGuard-portable-v0.2.15.zip`；
2. 解压到普通用户可写目录，例如 `D:\Tools\GameTimeGuard`；
3. 双击 `GameTimeGuard.exe`；
4. 首次启动会自动扫描游戏，在「游戏库」确认需要管理的游戏已勾选；
5. 进入「设置」需要密码，默认 `1234`；首次进入后请在「设置密码」卡片修改；
6. 在「设置」中配置每日限额、提醒和行为。

便携版需要**整个文件夹一起复制**，不能只复制 exe。

### 系统要求

- Windows 10 / 11，x64；
- 便携版自带 .NET 6 运行时；
- 精简版需要安装 [.NET 6 Desktop Runtime](https://dotnet.microsoft.com/download/dotnet/6.0)；
- 建议使用普通用户账户运行；关闭以管理员身份运行的游戏时，程序会请求 UAC。

## 家长控制：安装守护服务

1. 建议把整个程序文件夹放到普通用户不能修改的位置，例如 `C:\Program Files\GameTimeGuard`；
2. 打开「设置 → 家长控制」；
3. 点击「安装 / 修复守护服务」，同意 UAC；
4. 点击「启用家长控制」；
5. 之后修改设置、停用游戏、添加/移除游戏和退出都使用设置密码。

正常退出：

- 在托盘菜单点「退出」或界面左下角「退出程序」；
- 输入设置密码；
- 如果守护服务正在运行，再同意 UAC 停止服务；
- 如果只结束主程序而不停服务，服务会在约 5 秒后重新启动程序。

卸载守护服务：

1. 先在设置中关闭家长控制；
2. 以管理员身份运行程序目录下的 `uninstall-guard-service.ps1`。

如果忘记密码，可以以管理员身份删除 `%ProgramData%\GameTimeGuard\guard.json`，然后重启服务和程序；这会重置家长控制状态。

## 数据与隐私

默认数据目录：

```text
%LocalAppData%\GameTimeGuard\
├─ config.json    设置与游戏库
├─ usage.json     每日/每游戏时长
└─ logs\app.log   运行日志
```

便携版会在程序目录创建 `GameTimeGuardData`；精简版优先使用 `%LocalAppData%`，不可写时自动回退到程序目录或临时目录。

- 不收集遥测，不上传游戏列表或使用时长；
- 仅在工作日/休息日更新时访问 `timor.tech` 或 `date.nager.at` 公共节假日接口；
- 所有配置和记录保存在本机；
- 写入采用临时文件 + `.bak` 备份，损坏时尝试恢复；
- 发布仓库不包含个人 `GameTimeGuardData`、日志、游戏路径或账号信息。

## 从源码构建

需要 .NET SDK 6.0 与 Windows PowerShell。

```powershell
# 构建 + 运行单元测试 + 输出精简版到 dist/GameTimeGuard
.\build.ps1

# 构建 + 测试 + 组装自带运行时的便携版
.\build.ps1 -Portable

# 跳过测试
.\build.ps1 -SkipTests

# 只运行测试
dotnet run --project tests/GameTimeGuard.Tests/GameTimeGuard.Tests.csproj -c Release
```

项目结构：

```text
src/GameTimeGuard.App/       WPF 主程序
src/GameTimeGuard.Core/      计时、发现、限额、配置
src/GameTimeGuard.Service/   net48 Windows 守护服务
tests/GameTimeGuard.Tests/   控制台断言测试
tools/                       图标/便携版依赖生成脚本
docs/                        README 截图
```

测试不依赖 xUnit 等外部包，直接运行控制台断言，覆盖限额、跨天重置、游戏匹配、更新排除、Steam/Epic/战网/Xbox 解析和配置损坏恢复。

## 已知限制

- 独占全屏 DirectX 游戏可能无法显示悬浮窗；
- Microsoft Store / Xbox 游戏受系统目录权限限制，自动发现可能是“尽力识别”，可用「添加游戏」手动指定 exe；
- 极少数游戏使用 `Launcher.exe` 作为真正主程序，可能被更新器规则误判，可手动添加该 exe；
- Windows 用户态程序无法阻止管理员停止服务、结束进程或编辑用户可写的 JSON；
- 本工具用于家庭时间管理，不是反作弊或不可绕过的安全产品。

## 安全边界

- 普通用户无法通过任务管理器阻止守护服务重启程序；
- 管理员可以停止/卸载服务、结束进程、禁用启动项或修改用户可写配置；
- 建议给孩子使用**非管理员 Windows 账户**，并把程序安装到管理员保护目录；
- 如果游戏本身以管理员身份运行，程序可能无法强制关闭，需要以管理员身份运行本工具或手动退出游戏。

更多说明见 [SECURITY.md](SECURITY.md)。

## License

[MIT](LICENSE)

任何人可以免费使用、修改、分发，并可用于**个人或商业项目**，只需保留版权声明和许可证文本。

---

## English summary

GameTimeGuard is a Windows 10/11 x64 desktop utility that limits **foreground game time only**. Launchers, updaters, background downloads, and idle sessions are excluded.

Highlights:

- Steam / Epic / Battle.net / Xbox / Game Bar / registry / common-folder discovery;
- Daily and weekly limits, warning, force close, relaunch blocking;
- Scheduled game-time windows with overnight rules;
- Parental controls using the same settings password, plus a Windows service watchdog;
- Dark/light/system theme and Chinese/English/system language;
- Edge-snapping, collapsible in-game overlay;
- Portable build with bundled .NET 6 runtime.

See the Chinese sections above for setup, build, privacy, and security boundaries. Download the latest portable build from **Releases**.
