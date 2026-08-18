# PerfBar

## 这是什么

一个面向 Windows 11、Intel CPU 和 NVIDIA GPU 的便携任务栏监控软件。显示 CPU/GPU 占用率、温度、频率、功率，内存/显存占用率，硬盘读写和物理以太网/WLAN 上下行速度。

## 特点

- 常态下只显示在任务栏，不提供常驻主面板或托盘图标。
- 默认在主显示器左侧显示；适配 Windows 11 居中/左对齐布局，也可选择通知区域左侧或其他显示器。
- 配置和日志只保存在程序旁的 `./data`。
- 不需要安装 .NET 8。
- 监测项不可用时静默显示 `--`。
- 可配置名称、字体、字号、颜色、间距、阈值、单位和小数位。

## 快速开始

1. 从 [PawnIO 官方 Releases](https://github.com/namazso/PawnIO/releases/latest) 安装 PawnIO。
2. 将发布 ZIP 解压到可写的本地固定目录。
3. 以管理员权限运行 `PerfBar.exe`。
4. 右键任务栏监控区域，选择“设置”。

## 配置与数据

- `data/settings.json`：当前配置
- `data/settings.json.bak`：上一份合法配置
- `data/logs/PerfBar.log`：滚动日志

双击默认打开任务管理器。开机自启默认关闭，开启后使用当前用户的计划任务。

## 开发

运行 `./build.ps1`。脚本把固定版本 NuGet 依赖还原到 `.packages`，并使用 Windows 自带的 .NET Framework 编译器生成 .NET Framework 4.8 x64 程序，不要求安装 Visual Studio 或 .NET 8 SDK。

## 许可证

本项目使用 MIT 许可证。LibreHardwareMonitor 使用 MPL-2.0，发布包会附带其许可证。
