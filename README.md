# 小轨桌宠 · Orbit Desktop Pet

小轨是一个 Windows 桌面机器人。它会在桌面上巡游、对鼠标作出反应，也能陪你做专注计时和记住待看的文件。公开版自带四套原创配色。

![小轨的四套配色](orbit-preview.png)

## 下载与启动

在 [Releases](https://github.com/K-backB/orbit-desktop-pet/releases) 下载 Windows 便携包，完整解压后双击 **OrbitDesktop.exe**。宠物本体和系统托盘图标都可以右键打开菜单。

- **桌面互动**：拖动小轨，单击打招呼，双击伸出机械臂。右键可喂电池、换装、设置置顶或开启安静陪伴。
- **专注计时**：在专注面板开始、暂停或结束计时，并查看当天统计。
- **文件拖放**：拖到「打开」可用默认程序打开，拖到「稍后看」可设提醒。拖到「回收站」会把受支持的真实文件移入 Windows 回收站。
- **删除回放**：右键开启后，对能识别的桌面删除事件播放动画。该功能默认关闭。
- **本地数据**：设置和文件提醒保存在程序旁的 data 文件夹。提醒会保存目标文件路径。开机自启动可从菜单开启或关闭。

## 从源码构建

需要 Windows、Windows PowerShell 或 PowerShell，以及系统自带的 .NET Framework 4.x C# 编译器。代码使用 C#、WPF 和 Windows Forms。

    powershell -NoProfile -ExecutionPolicy Bypass -File .\build.ps1

脚本生成原创动画资源、编译程序并运行专注计时测试。成品位于 build\OrbitDesktop.exe，运行时请将该文件和同目录的 assets、OrbitDesktop.exe.config 一起保留。

## Project overview

Orbit is a portable Windows desktop pet with four original color themes, a focus timer, file reminders, and optional desktop icon exploration. Its animation assets are reproducibly generated from GenerateArtwork.cs.
