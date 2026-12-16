# TDL 下载工具 (tdl-gui)

基于开源项目 [iyear/tdl](https://github.com/iyear/tdl) 封装的轻量级 Windows 原生图形界面下载器（C# WinForms，零第三方依赖，单文件 `.exe`，无黑框）。

## 功能特点

- **批量链接 & 剪贴板监听**：支持粘贴多条 `https://t.me/...` 消息链接并自动去重；开启「自动监听剪贴板」后，在 Telegram / 64Gram 中右键「复制消息链接」即可自动加入列表。
- **多文件分行独立进度**：同时下载多个文件时，每个任务各占一行显示独立进度、已下载大小、实时速度与预计剩余时间，顶部汇总总速度与已完成数量。
- **开箱即用参数配置**：
  - 自定义保存目录（含一键选择与打开目录）
  - 自定义代理地址（默认 `socks5://127.0.0.1:7897`）
  - 单文件线程数 (`-t`)、同时任务数 (`-l`)、连接池 (`--pool`)
  - 可选：`同组全下 (--group)`、`跳过已有 (--skip-same)`、`保持原文件名 (--template "{{ filenamify .FileName }}")`
  - 配置自动保存至同目录 `tdl-gui.ini`
- **独立扫码登录**：内置「扫码登录 / 切换账号」按钮，一键弹出终端使用 `tdl login -T qr` 创建独立会话，不与 64Gram / Telegram Desktop 会话冲突。

## 使用方法

1. 从 [iyear/tdl Releases](https://github.com/iyear/tdl/releases) 下载 Windows 64 位版 `tdl.exe`。
2. 编译本项目并将生成的 `TDL下载工具.exe` 与 `tdl.exe` 放在同一目录下。
3. 双击运行 `TDL下载工具.exe`：
   - 首次使用点击「扫码登录 / 切换账号」，用手机 Telegram 扫码登录；
   - 粘贴消息链接，点击「开始下载」即可。

## 本地编译（无需安装 Visual Studio / .NET SDK）

直接使用 Windows 自带的 .NET Framework 4.x `csc.exe` 即可一键编译：

```powershell
powershell -ExecutionPolicy Bypass -File .\build.ps1
```

若需直接编译输出到已有 `tdl.exe` 的目录：

```powershell
powershell -ExecutionPolicy Bypass -File .\build.ps1 -OutputDir "F:\Program Files\tdl"
```

## 后续计划

- [ ] 链接解析预览（下载前通过 `tdl chat export` 查看同组文件数量、文件名与大小，支持弹窗勾选指定文件）
- [ ] 支持 `--takeout` 导出通道选项
- [ ] 集成 `tdl --serve` + Aria2 实现单文件字节级断点续传
