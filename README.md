# TDL Desktop (`tdl-desktop`)

基于 [beautifulrem/tdl-next](https://github.com/beautifulrem/tdl-next)（`tdln.exe`，Rust 重写版，向下兼容旧版 [iyear/tdl](https://github.com/iyear/tdl)）打造的现代化 Windows 原生 Telegram 媒体下载与 VPS 中转桌面客户端（纯 C# WinForms + GDI+ / Win32 DWM，**零第三方依赖、单文件 `.exe`、无黑框、原生支持高 DPI 缩放**）。

> 📘 **完整改动说明、上手流程、开发避坑备忘与后续优化清单** 请见：[PROJECT_GUIDE.md](PROJECT_GUIDE.md)。

## 功能亮点

### 1. 现代桌面视觉与双主题（Fluent Light / Slate Dark）
- **浅色 / 深色一键切换**：右上角实时全界面换肤并记忆偏好，Windows 11 下自动通过 DWM 联动沉浸式标题栏色彩。
- **高颜值原生控件**：自绘圆角微阴影卡片、无边框分段导航栏、抗锯齿圆角按钮、自绘表头/斑马纹/复选框表格、渐变圆角进度条与彩色胶囊状态徽章。
- **双引擎自动识别与一键更新**：优先探测 `tdln.exe`（兼容旧版 `tdl.exe`），顶部集成当前账号命名空间（`-n`）切换、一键检查/校验更新引擎（`tdln update`）与一键启动原生全屏 TUI（`tdln tui`）。

### 2. 下载中心（Downloads）
- **多代理节点预设与测速**：支持保存多个代理节点快速切换（方便按账号 DC 切换近地区节点）、粘贴 `tg://socks?...` / `https://t.me/socks?...` 自动转为 `socks5://`、一键 TCP 连通性延迟测试。
- **一键提速档位与完整调优**：
  - 内置 `普通满速 (推荐)` / `Premium 满速` / `批量防限流` / `自定义` 档位；
  - 开放单文件线程（`-t`）、同时任务（`-l`）、连接池（`--pool` 最高 64）、分块大小（`-s` 默认拉满 `512 KiB`）与批次间隔（`--delay`）。
- **下载前解析预览（`--dry-run --json`）**：弹窗预览文件名、体积与跳过统计，支持勾选部分文件下载。
- **原生 JSONL 可视化进度表（`--progress-jsonl`）**：逐文件展示状态胶囊（含 Telegram `FLOOD_WAIT` 限流冷却）、进度条、已下/总大小、分块/线程数、实时速度与 ETA；双击定位本地文件。
- **分块级断点续传 & 媒体过滤**：支持 `--continue` / `--restart`、`--group`、`--skip-same`、`--takeout`、`--overwrite`、`--rewrite-ext`、`--desc`，以及按扩展名（`-i`/`-e`）、MIME（`--mime`）、体积区间（`--min-size`/`--max-size`）过滤。

### 3. 会话浏览（Chats，支持禁止转发/保存的受保护频道）
- 调用 `tdln chat ls --json` 列出频道、群组、私聊与论坛话题（Forum Topics），无需去官方客户端复制链接即可直接浏览下载受保护频道内容。
- 支持 **4 种历史拉取模式**：`最近 N 条 (-T last)`、`消息 ID 区间 (-T id)`、`时间范围 (-T time)`、`全部历史 (-T id)`。
- 支持按媒体类型一键筛选（全部 / 视频 / 图片 / 压缩包 / 音频 / 文档 / 其他）、关键字搜索、一键下载、发送至边下边播、复制勾选消息链接或另存导出 JSON。

### 4. 边下边播（Serve）
- 封装 `tdln dl --serve --port <PORT> --json`（仅监听 `127.0.0.1` + Bearer Token 鉴权 + Allowlist 白名单）。
- 自动拉取允许串流的媒体列表，一键拉起 `mpv` / `PotPlayer` 拖动播放（自动附带 `Authorization: Bearer` 头），或复制 `mpv` / `curl` / 鉴权信息。

### 5. 传输历史（History）
- 自动持久化最近 200 条完成/失败记录至 `tdl-desktop-history.json`（自动兼容迁移旧版 `tdl-gui-history.json`），支持关键字搜索与双击定位本地文件。

### 6. 多账号管理与环境体检（Accounts & Doctor）
- **多账号命名空间**：`tdln account ls --json` 管理多账号，一键切换命名空间、发起**扫码登录 (`-T qr`)**、**验证码登录 (`-T code`)**、**导入 Desktop `tdata` (`-T desktop`)** 与登出。
- **环境体检（`tdln doctor --json`）**：一键检测代理连通性、SQLite WAL 完整性、密钥库、NTP 时钟偏移与 DC 拓扑，附完整 JSON 视图。

### 7. VPS 加速中转与流水线下载（Remote）
- 调用 Windows 内置 `ssh.exe`，支持保存多台 VPS 节点（配置仅保存在本机 `tdl-desktop.ini`）、一键配置 SSH 免密公钥、检测远端环境（剩余磁盘/内存/`tdln` 版本）、一键安装/更新远端 `tdln` 与远端扫码/验证码登录。
- **流水线回传模式（边下边传·推荐）**：通过加密 SSH 隧道（免开防火墙端口）+ 一次性 Bearer 鉴权 HTTP Range 微服务，采用 4 链接滑窗批处理 + 2 并发回传工作线程，**VPS 每下完一个文件即刻多线程 Range 回传本机**，支持 1 MiB 块级断点续传（`.part`/`.part.map`）、同名防覆盖与 **SHA-256 端到端校验**，校验一致后立即删除 VPS 临时文件释放硬盘。
- **零落盘流式模式 / VPS 零落盘边下边播**：通过 SSH 隧道映射远端 `tdln dl --serve`，**0 占用 VPS 磁盘**即可直拉超大文件或用本地播放器流畅播放。

### 8. 持久化任务队列与失败自动重试（Queue）
- **跨重启持久化队列**：本地下载与 VPS 中转任务统一持久化至 `%LOCALAPPDATA%\TDL-Desktop\queue.json`（含单实例锁与原子落盘），支持随时加入队列、暂停/继续/取消/置顶/清理，软件关闭或重启后自动恢复中断任务。
- **智能退避自动重试**：自动区分瞬时网络故障（`timeout` / `connection reset` / 429 / 5xx / SSH 255 / SHA-256 校验失败）、`FLOOD_WAIT`（按账号维度持久化冷却倒计时）、磁盘满/Session 失效（自动暂停防止死循环）与永久错误，支持 5s → 15s → 30s → 60s → 120s 阶梯退避及可配置最大重试次数（0~10）。

## 使用方法

1. 安装 [beautifulrem/tdl-next](https://github.com/beautifulrem/tdl-next)（PowerShell 一键安装 `tdln.exe`）：
   ```powershell
   irm https://raw.githubusercontent.com/beautifulrem/tdl-next/main/scripts/install.ps1 | iex
   ```
   （也可将 `tdln.exe` 与 `TDL-Desktop.exe` 放在同一目录；若仅有旧版 `tdl.exe` 亦兼容基础下载。）
2. 运行 `TDL-Desktop.exe`：
   - 首次使用切换到「账号与体检」登录 Telegram；
   - 在「下载中心」粘贴链接、在「会话浏览」勾选媒体，或在「VPS 中转」配置海外 VPS 加速拉取。

## 本地编译（无需 Visual Studio / .NET SDK）

直接使用 Windows 自带的 .NET Framework 4.x `csc.exe` 一键编译为单文件 `.exe`：

```powershell
powershell -ExecutionPolicy Bypass -File .\build.ps1
```

指定输出目录：

```powershell
powershell -ExecutionPolicy Bypass -File .\build.ps1 -OutputDir "F:\Program Files\tdl"
```

## 目录结构

- [build.ps1](build.ps1) — 调用系统 `csc.exe` 编译全部 `src/*.cs` 为单文件可执行程序
- `src/Models.cs` — 数据模型（含 `AppSettings` / `VpsProfile`）、JSON 工具与格式化/路径安全工具
- `src/ConfigAndHistory.cs` — `tdl-desktop.ini` 配置（自动兼容迁移旧版 `tdl-gui.ini`）与 `tdl-desktop-history.json` 历史持久化
- `src/EngineAdapter.cs` — `tdln.exe` / `tdl.exe` 双引擎探测、命令构建、代理测速与 JSON/Serve HTML 解析
- `src/ProgressParser.cs` — `tdln --progress-jsonl` 结构化进度/限流解析 + 旧版 `tdl` 正则兼容解析
- `src/VpsRelayEngine.cs` — SSH 隧道、远端环境探测、一次性 Bearer+Range+SHA-256 校验微服务与远端目录清理
- `src/RelayTransfer.cs` — 原子落盘（`MoveFileEx`）、1 MiB 块级断点续传多线程 HTTP Range 拉取器、SHA-256 校验与校验删远端
- `src/DownloadQueue.cs` — 持久化任务队列引擎（本地/VPS 双通道、按账号 `FLOOD_WAIT` 冷却、错误分类与阶梯退避自动重试）
- `src/ModernTheme.cs` — Fluent Light / Slate Dark 双主题引擎、Win32 DWM 标题栏与圆角卡片/按钮/导航栏控件
- `src/CustomControls.cs` — 高 DPI 缩放器、`ModernListView` / `ProgressListView`、`--dry-run` 预览与 `tdata` 导入弹窗
- `src/MainForm.cs` — 主窗体、顶栏、导航栏与「下载中心」页面
- `src/MainForm.Chats.cs` — 「会话浏览」页面
- `src/MainForm.Serve.cs` — 「边下边播」页面
- `src/MainForm.HistoryAndAdmin.cs` — 「传输历史」与「账号与体检」页面
- `src/MainForm.Vps.cs` — 「VPS 中转 (Remote)」页面（含 `RelayPump` 流水线边下边传与零落盘流式拉取）
- `src/MainForm.Queue.cs` — 「任务队列」页面（暂停/继续/取消/置顶/重试管理与后台自动调度）
