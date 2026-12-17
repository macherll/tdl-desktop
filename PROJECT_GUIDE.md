# TDL Desktop (`tdl-desktop`) 项目交接与开发指南

> 本文档面向**使用者**与 **AI 编程助手**：回家拉取仓库后，只需阅读本文件即可完整了解「本次改了什么」「怎么用」「工程约束与踩坑备忘」以及「后续还能改什么」。

---

## 一、本次改了什么（升级全览）

原项目为单文件 `src/TdlGui.cs`（仅封装旧版 Go `iyear/tdl` 的基础下载）。本次参考 [beautifulrem/tdl-next](https://github.com/beautifulrem/tdl-next)（Rust 重写版 `tdln.exe`）完成全面重构并正式命名为 **TDL Desktop**，拆分为 **15 个零依赖 C# 源文件**，仍由 Windows 自带 `.NET Framework 4.x` `csc.exe` 一键编译为单文件 `TDL-Desktop.exe`。

### 1. 架构拆分（`src/` 15 个文件）
| 文件 | 职责 |
| --- | --- |
| `src/Models.cs` | 全部数据模型（`AppSettings`、`VpsProfile`、`DownloadTaskRow`、`PreviewResult`、`HistoryRecord`、`ChatDialogItem`、`AccountItem`、`ServeMediaItem`）、内置 `JavaScriptSerializer` JSON 工具、代理链接规范化（`tg://socks` → `socks5://`）、媒体分类、受保护频道链接生成、Windows 文件名非法字符清理 |
| `src/ConfigAndHistory.cs` | 原子读写 `tdl-desktop.ini`（自动兼容旧版 `tdl-gui.ini`）与 `tdl-desktop-history.json`（保留最近 200 条） |
| `src/EngineAdapter.cs` | 双引擎自动探测（优先 `tdln.exe`，兼容回退旧版 `tdl.exe`）、CLI 参数构建、`--dry-run` / `chat ls` / `chat export` / `account ls` / `dl --serve` 解析、代理 TCP 延迟测速 |
| `src/ProgressParser.cs` | 双进度解析器：`tdln --progress-jsonl`（stderr 实时分块/线程/速度/ETA/FloodWait 限流事件 + stdout 单文件与汇总 JSON）+ 旧版 `tdl` 正则兼容 |
| `src/VpsRelayEngine.cs` | VPS 中转核心：调用 Windows 内置 `ssh.exe`、远端环境探测（架构/磁盘/内存/`tdln`/`python3`）、一次性 `127.0.0.1` + Bearer 鉴权 + SHA-256 校验 Python 3 HTTP Range 微服务与远端空目录清理 |
| `src/RelayTransfer.cs` | 原子保存（`MoveFileEx`）、1 MiB 块级断点续传（`.part`/`.part.map`）多线程 HTTP Range 拉取器、SHA-256 端到端校验、同名安全发布与校验一致删远端 |
| `src/DownloadQueue.cs` | 持久化任务队列引擎（`%LOCALAPPDATA%\TDL-Desktop\queue.json`）：本地/VPS 双通道独立调度、重启中断恢复、按账号 `FLOOD_WAIT` 冷却、错误分类与阶梯退避自动重试（5/15/30/60/120s） |
| `src/ModernTheme.cs` | Fluent Light / Slate Dark 双主题配色系统、Windows 11 DWM 沉浸式标题栏、自绘圆角微阴影卡片 `CardPanel`、抗锯齿圆角按钮 `ModernButton`、无边框分段导航栏 `NavTabBar`、矢量纸飞机徽标与状态胶囊 |
| `src/CustomControls.cs` | 高 DPI 缩放器 `Dpi`（100%~200% 适配）、自绘现代列表 `ModernListView` / `ProgressListView`（渐变进度条 + 彩色状态胶囊 + 自绘圆角复选框）、`PreviewDialog`（`--dry-run` 勾选弹窗）、`DesktopImportDialog`（`tdata` 导入弹窗） |
| `src/MainForm.cs` | 主窗体、顶栏（引擎徽章 / `-n` 命名空间 / 一键更新引擎 / 原生 TUI / 深浅色切换）、7 页导航宿主与 **Tab 1「下载中心」** |
| `src/MainForm.Chats.cs` | **Tab 2「会话浏览 (Chats)」**（受保护频道免链接拉取、4 种导出范围、按类型筛选、勾选下载/串流/复制链接/导出 JSON） |
| `src/MainForm.Serve.cs` | **Tab 3「边下边播 (Serve)」**（`127.0.0.1` + Bearer Token 串流、一键拉起 `mpv`/`PotPlayer`） |
| `src/MainForm.HistoryAndAdmin.cs` | **Tab 4「传输历史」** 与 **Tab 5「账号与体检 (Accounts & Doctor)」** |
| `src/MainForm.Vps.cs` | **Tab 6「VPS 中转 (Remote)」**（多节点管理、一键免密/装 `tdln`/登录、`RelayPump` 边下边传流水线回传 + 校验即刻删远端、零落盘流式直拉/边下边播） |
| `src/MainForm.Queue.cs` | **Tab 7「任务队列」**（跨重启持久化队列、单实例锁、继续/暂停/取消/置顶/重试失败/清理已结束、最大重试次数配置） |

### 2. 核心新增能力清单
- **现代双主题 UI**：浅色 Fluent Light / 深色 Slate Dark 实时切换，高 DPI（150% 实测）零裁切。
- **下载加速调优**：一键速度档位（`普通满速` / `Premium 满速` / `批量防限流` / `自定义`）、`-s 524288`（512 KiB 最大分块）、`--delay`、多代理节点预设 + `tg://socks` 自动解析 + 一键 TCP 测连通。
- **禁止转发/保存（受保护频道）下载**：`tdln` 天然绕过客户端 `noforwards` 限制；在「会话浏览」里无需去官方客户端复制链接，即可按 `最近 N 条` / `消息 ID 区间` / `时间范围` / `全部历史` 拉取受保护频道媒体并按视频/图片/压缩包/音频/文档筛选下载。
- **VPS 流水线中转（适配小内存/小硬盘 CN2 GIA VPS）**：支持 **流水线回传（边下边传）**（4 链接滑窗 + 2 并发回传线程 + 1 MiB 块级断点续传 + SHA-256 校验一致即刻删除 VPS 文件）和 **零落盘流式直拉/边下边播**，全程加密 SSH 隧道无需开公网防火墙端口。
- **持久化任务队列 & 失败自动重试**：所有本地与 VPS 下载任务均持久化到 `queue.json`，关闭软件或重启电脑后自动恢复；网络波动按 5/15/30/60/120s 退避自动重试，`FLOOD_WAIT` 按账号冷却，磁盘满/登录失效自动暂停。

---

## 二、怎么用（快速上手）

### 1. 环境准备与编译
1. **安装引擎 `tdln.exe`**（Windows PowerShell）：
   ```powershell
   irm https://raw.githubusercontent.com/beautifulrem/tdl-next/main/scripts/install.ps1 | iex
   ```
2. **本地编译单文件 `.exe`**（无需装 Visual Studio / .NET SDK）：
   ```powershell
   powershell -ExecutionPolicy Bypass -File .\build.ps1
   ```
   产物在 `dist\TDL-Desktop.exe`（可拷贝到任意目录独立运行）。

### 2. 日常使用流程
1. **首次登录 Telegram**：打开程序 → 切到 **「账号与体检」** → 点「扫码登录 (-T qr)」或「验证码登录 (-T code)」或「导入 Desktop (tdata)」。可点「运行全面体检 (doctor)」查看账号所在 **Home DC**、代理连通与 SQLite WAL 状态。
2. **下载中心（普通 / 批量）**：
   - 先在「代理节点」里填好本地代理（如 `socks5://127.0.0.1:7897`），可保存多个地区节点（例如新加坡节点对应 DC5、荷兰节点对应 DC4、美国节点对应 DC1/DC3）并点「测连通」。
   - 提速参数默认 `普通满速 (推荐)`（`-t 8 -l 2 --pool 16 -s 512 KiB`）；如果是 Premium 账号选 `Premium 满速`；批量下几百个小文件选 `批量防限流` 并可勾选 `Takeout 通道`。
   - 粘贴链接（或开剪贴板监听），点「解析预览 (`--dry-run`)」可先看清单再勾选下载；中断后点「断点续传」直接从 SQLite 已落盘分块续传。
3. **下载禁止转发/保存的频道内容**：
   - 切到 **「会话浏览 (Chats)」** → 点「加载会话列表」→ 选中目标受保护频道/群组 → 选择拉取模式（最近 N 条 / 消息 ID 区间 / 时间范围 / 全部历史）→ 点「加载媒体」→ 按类型（视频/图片/压缩包等）筛选勾选 → 点「下载勾选媒体」或「串流播放 (`--serve`)」或「复制勾选链接」。
4. **VPS 中转极速下载（推荐配合海外 CN2 GIA VPS）**：
   - 切到 **「VPS 中转 (Remote)」** → 填入 VPS 备注、IP、SSH 端口（如 `22`）、用户（如 `root`）并点「保存」（仅保存在本机 `tdl-desktop.ini`，不会进 Git）。
   - 首次初始化按顺序点 3 个按钮：
     1. **「一键配免密公钥」**（在弹出终端输入一次 VPS 密码，看到 `DONE_KEY_SETUP` 即可关闭，之后全自动免密）
     2. **「安装/更新 tdln」**（未装自动安装 Rust 版 `tdln`，已装执行 `tdln update --yes` 校验升级，适合 512MB~768MB 小内存）
     3. **「远端扫码登录」**（或「远端验证码登录」）
   - 点「检测 VPS 环境」确认显示盘余、内存、`tdln` 版本与 `py3✓`。
   - 选模式并开下：
     - **流水线回传（边下边传·推荐）**：勾选「下完删VPS临时文件」，TG→VPS 采用 4 链接滑窗下载，每完成一个文件立刻通过加密 SSH 隧道 + 8/16 线程 HTTP Range 并行拉回本地（支持 1 MiB 块级断点续传），SHA-256 校验一致后立即删掉 VPS 文件，大幅减少等待时间和硬盘占用。
     - **零落盘流式 / VPS 零落盘边下边播**：不占 VPS 硬盘，适合 10GB 级别超大文件或直接用 `mpv`/`PotPlayer` 看视频。
5. **任务队列与自动重试**：
   - 下载中继续点「加入队列」即可排队；切到 **「任务队列」** 可随时暂停、继续、取消、置顶、调整最大重试次数（默认 5 次）或清理已结束任务。
   - 关闭软件或重启电脑后再次打开，未完成的本地/VPS 任务会自动恢复；遇到网络波动按 5/15/30/60/120 秒自动退避重试。

---

## 三、开发约束与踩坑备忘（给家里 AI 助手快速避坑）

继续在此项目上开发时，请务必遵守以下已验证约束：

1. **编译器是 C# 5.0（.NET Framework 4.x `csc.exe`）**：
   - **禁止**使用 C# 6+ 语法：`$"..."` 字符串插值、`?.` 空条件运算符、`out var`、表达式体成员 `=>`、模式匹配等；请使用 `string.Format`、显式 null 检查、`delegate` 匿名方法。
   - **禁止**引入外部 NuGet / 第三方 DLL，仅依赖系统内置 `System*.dll` 与 `System.Web.Extensions.dll`（`JavaScriptSerializer`）。
2. **高 DPI（如 150%）WinForms 布局铁律**：
   - 窗体使用 `SetProcessDPIAware()` + `AutoScaleMode = AutoScaleMode.None`，所有尺寸、边距、行高、字体测量必须经 `Dpi.S(...)` / `Dpi.Pad(...)` / `Dpi.MeasureButtonWidth(...)`。
   - 固定表单卡片的 `TableLayoutPanel` 行高使用 `SizeType.Absolute` + `Dpi.S(...)`，避免嵌套 `AutoSize` `FlowLayoutPanel` 导致垂直撑爆或挤压。
   - 所有 `SplitContainer` 必须在设置 `Panel1MinSize` / `Panel2MinSize` / `SplitterDistance` **之前**设置足够大的初始 `Size`。
3. **`tdln` (`tdl-next`) CLI 关键差异**：
   - `--pool` 取值必须 `1..=64`（不能传 `0`，旧版 `tdl` 允许 `0`）。
   - `-s/--size` 最大 `524288`（512 KiB）且按 `4096` 对齐。
   - `--takeout` 与 `--dry-run` 互斥；`--progress-jsonl` 与 `--dry-run` 互斥；`-i` 与 `-e` 互斥。
   - `tdln dl --continue` 仍要求非空 `-u` 或 `-f`（所以 GUI 持久化了 `last_urls`）。
   - `tdln chat export`：`-T last` 必须传 1 个正整数 `-i N`；`-T id` / `-T time` 传 0 个 `-i` 表示全量，传 2 个 `-i a,b` 表示区间（`time` 为 Unix 秒级时间戳）。
4. **网络与 SSH 细节**：
   - 凡访问 `127.0.0.1`（`dl --serve` 或 SSH `-L` 隧道）的 `HttpWebRequest`，**必须设置 `req.Proxy = null`**，否则会被本机代理（Clash 等）劫持导致失败。
   - 给 `cmd.exe /k` 传递交互式 `ssh` 命令时，远端命令尽量**避免双引号**（例如用 `export PATH=$HOME/.local/bin:/usr/local/bin:$PATH`），防止 `cmd.exe` 破坏引号配对。
   - 从 Linux VPS 拉回文件写盘时，务必用 `FormatUtil.SanitizeWindowsFileName(...)` 清理 Windows 非法文件名字符。
5. **敏感信息保护**：
   - `tdl-desktop.ini`、`tdl-desktop-history.json`、`tdl-gui.ini`、`tdl-gui-history.json`、`dist/` 均已在 `.gitignore` 中忽略；严禁将个人 VPS IP、代理账号、Token 或 Session 写进源码。

---

## 四、后续还能改什么（待选优化 Roadmap）

你回家实测完，如果有需要可以直接挑下面任意一项让 AI 继续加：

### P1 — 下载提速与队列体验（实用度最高）
1. **多账号并行分发下载**：勾选「账号与体检」里的多个已登录命名空间（`-n acc1,acc2`），批量下载链接自动轮询分发到多个并发 `tdln` 进程，直接把单账号限流天花板翻倍。
2. **VPS 端直接支持「导出 JSON / 会话浏览」与一键发到 VPS 中转**：在「会话浏览 (Chats)」勾选完受保护频道的媒体后，除了本地下载，新增一个 **「用 VPS 中转下载勾选项」** 按钮（把导出的临时 JSON 自动传到 VPS 用 `tdln dl -f` 跑，适合受保护大视频全速拖回）。
3. **VPS 回传支持「导出直链给 IDM / Aria2」**：如果本机装了 IDM/Aria2，可以在 VPS 隧道保持期间一键呼起外部下载器拉取（内置 C# 多线程拉取器已支持 1 MiB 块级 `.part` 断点续传与 SHA-256 校验）。
4. **下载中心右键菜单增强**：在「下载中心」任务表右键菜单增加「打开所在文件夹」「复制源链接」「移入回收站」（持久化任务队列与失败自动重试已在 Tab 7「任务队列」实现）。

### P2 — 可视化与交互打磨
5. **系统托盘最小化 + 下载完成桌面气泡通知**：大文件后台挂机下载不占任务栏，全部完成或触发长时间限流时右下角通知提醒。
6. **配置一键导出 / 导入（JSON 迁移）**：多台电脑（公司 + 家里）之间一键同步代理预设列表、下载参数、VPS 节点配置（可选择是否导出敏感路径）。
7. **体检页 DC → 代理节点智能建议**：在 `doctor` 结果里根据检测到的 `home_dc`（DC1~DC5）自动提示最佳代理/VPS 机房区域（DC1/3 美洲、DC2/4 荷兰/欧洲、DC5 新加坡）。
8. **批量重命名模板可视化选择**：除了「保持原文件名」，提供常用 `--template` 预设（如 `按频道/日期分目录`、`消息ID_原文件名`）避免同名文件覆盖。

### P3 — 发布与运维
9. **GitHub Actions 自动编译 Release**：添加 `.github/workflows/release.yml`，打 Tag 时自动用 `windows-latest` 上的 `csc.exe` 编译并发布 `TDL-Desktop.exe` 到 GitHub Releases，不用每次手动传二进制。
