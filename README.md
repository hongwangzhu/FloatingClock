# FloatingClock — 美中双时区桌面悬浮时钟

[![License: MITNC-1.0](https://img.shields.io/badge/License-MITNC--1.0-red.svg)](LICENSE)

轻量级纯 C# WPF Windows 桌面悬浮工具，无需安装 .NET 额外运行时或第三方依赖，直接调用系统内置 `.NET Framework 4.x` 编译器即可构建。集成**美中双时区对照**、**日期/DDL 倒计时栏**以及**支持指定耳机播放的休息闹钟**。

## 核心功能

- **美中双时区悬浮显示**：同步显示本地/美区时间与北京时间（UTC+8），支持拖动摆放到屏幕任意位置、记忆坐标、始终置顶、多档透明度与字号调节、右键一键复制当前时间、一键开启/关闭开机自启。
- **日期 / DDL 倒计时管理**：
  - 底部可选显示倒计时栏，支持“自动显示最近截止”或固定置顶指定项目。
  - 提供完整的时间轴与管理窗口，支持新建、编辑、置顶与清理多个截止日期项目，本地保存于 `deadlines.ini`（已加入 `.gitignore`）。
- **休息耳机闹钟**：
  - 支持快速预设倒计时（如 15/20/30 分钟）或自定义北京时间定点响铃，支持贪睡（再休息 5 分钟）与 120 秒自动停响。
  - **独立耳机音频引擎**（`HeadphoneAudioEngine.cs`）：支持绑定指定输出音频设备（如耳机），实时显示目标设备在线状态；支持自定义本地铃声文件（可放于本地 `music/` 目录，已加入 `.gitignore`）。

## 构建与运行

需要 Windows 10 / 11（自带 `.NET Framework 4.x` 与 `csc.exe`）：

```powershell
# 编译生成 FloatingClock.exe
powershell -NoProfile -ExecutionPolicy Bypass -File .\build.ps1

# 运行内置回归测试
powershell -NoProfile -ExecutionPolicy Bypass -File .\test.ps1
```

直接双击生成的 `FloatingClock.exe` 即可启动，**右键悬浮窗**打开全部功能菜单。

## 本地配置文件

以下文件在首次运行或修改设置时自动生成，均已通过 `.gitignore` 排除，不进入版本控制：
- `config.ini`：窗口位置、透明度、字号、耳机设备与自定义铃声路径。
- `deadlines.ini`：个人截止日期与时间轴列表。
- `music/`：可选本地自定义闹钟音频目录。
