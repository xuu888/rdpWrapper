# RDP Wrapper（中文说明）

[![Release](https://img.shields.io/github/v/release/rdp-wrapper/rdpWrapper)](https://github.com/rdp-wrapper/rdpWrapper/releases/latest)
[![Downloads](https://img.shields.io/github/downloads/rdp-wrapper/rdpWrapper/total?color=ff4f42)](https://sergiye.github.io/github-release-stats/?username=rdp-wrapper&repository=rdpWrapper&page=1&per_page=100)
![Last commit](https://img.shields.io/github/last-commit/rdp-wrapper/rdpWrapper?color=00AD00)

|[![](https://img.shields.io/badge/WINDOWS-7%20%E2%80%93%2011-blue)](https://endoflife.date/windows)
|[![](https://img.shields.io/badge/SERVER-2012%20%E2%80%93%202025-blue)](https://endoflife.date/windows-server)

----

> 本文档为 [README.md](README.md) 的中文译本，如有出入以英文原版为准。

## 概述

`RDP Wrapper` 是一款远程桌面（RDP）设置与配置工具。

本工具受 [stascorp 的 rdpwrap 项目](https://github.com/stascorp/rdpwrap) 启发，但改用纯 .NET 实现，而不是 Pascal/Delphi。最初的设想是做一个体积小、可绿色运行的单文件程序，并包含全部所需功能。

而且它可以为全新或升级后的 Windows 版本自动生成偏移量——这要感谢 @llccd 的项目：
 - [TermWrap](https://github.com/llccd/TermWrap)
 - [RDPWrapOffsetFinder](https://github.com/llccd/RDPWrapOffsetFinder)

RDP Wrapper 作为服务控制管理器（SCM）与终端服务之间的一个中间层工作，因此原始的 termsrv.dll 文件不会被改动。这种方式对 Windows 更新也非常稳健。

建议在安装 RDP Wrapper 时使用未经修改的原始 termsrv.dll。如果你之前用其他补丁工具改过它，系统可能变得不稳定，并随时崩溃。

### 它能做什么？

本程序可绿色运行，具备以下功能：
 - RDP Wrapper 不修改 termsrv.dll，而是以不同的参数加载 termsrv
 - 在 Vista 起的所有 Windows 版本上启用 RDP 主机服务
 - 本地与远程登录可同时使用同一个用户（见配置界面）
 - 控制台会话与远程会话同时存在
 - 启用摄像头与 USB 重定向（需安装 TermWrap）
 - 显示 RDP 服务当前状态
 - 配置 RDP 选项
 - 安装 / 卸载包装器
 - 为不受支持的系统（Windows 更新之后）生成配置——请确保已安装 [Microsoft Visual C++ Redistributable](https://learn.microsoft.com/en-us/cpp/windows/latest-supported-vc-redist?view=msvc-170#visual-studio-2015-2017-2019-and-2022)
 - 检查程序更新（位于主窗口的系统菜单）
 - 控制台会话与 RDP 会话影子（远程监视：Windows 7 及更低版本用[任务管理器](http://cdn.freshdesk.com/data/helpdesk/attachments/production/1009641577/original/remote_control.png?1413476051)，Windows 8 及更高版本用[远程桌面连接](http://woshub.com/rds-shadow-how-to-connect-to-a-user-session-in-windows-server-2012-r2/)）
 - 不支持 Windows 2000、XP 和 Server 2003

#### 其他功能

 - 自动更新程序到最新版本
 - 用编辑器打开 `wrap.ini`
 - 控制台模式并输出到文件（[#16](https://github.com/rdp-wrapper/rdpWrapper/issues/16)）
 - 可选择设置存放位置：文件或注册表
 - 可选添加 Defender 排除项（[#6](https://github.com/rdp-wrapper/rdpWrapper/issues/6)）
 - 可选在 RDP 端口变更时添加防火墙规则
 - 创建用户并加入远程桌面用户组（[#9](https://github.com/rdp-wrapper/rdpWrapper/issues/9)）
 - 打开用户管理（新版/旧版样式）
 - 检查是否安装了 Microsoft Visual C++ 2015-2022 Redistributable（[#7](https://github.com/rdp-wrapper/rdpWrapper/issues/7)）
 - 修复 Microsoft 账户本地缓存（[#10](https://github.com/rdp-wrapper/rdpWrapper/issues/10)）
 - 配置[客户端安全警告](https://learn.microsoft.com/en-us/windows-server/remote/remote-desktop-services/remotepc/understanding-security-warnings)的显示/隐藏
 - 配置客户端 USB 设备重定向限制

并且提供 full/lite/x64/x86 各版本，挑最符合你需要的一个即可。

### 界面是什么样？

下面是程序在 Windows 10 上的界面预览：

[<img src="https://github.com/rdp-wrapper/rdpWrapper/raw/master/preview.png" alt="Themes" width="300"/>](https://raw.githubusercontent.com/rdp-wrapper/rdpWrapper/master/preview.png)

此外还有：
 - `浅色`/`深色` 主题，并支持自动切换模式
 - 支持从外部文件加载自定义`主题`

要给程序添加自定义主题，只需在可执行文件旁创建 `themes` 文件夹，并把任意 {themeName}.json 文件放进去。
自定义 theme.json 文件内容示例：
```json
{
  "DisplayName": "Custom Theme",
  "DarkMode": true,
  "BackgroundColor": "#1E1E1E",
  "ForegroundColor": "#E9E9E9",
  "HyperlinkColor": "#00D980",
  "SelectedBackgroundColor": "#4CBB17",
  "SelectedForegroundColor": "#000000",
  "LineColor": "#262626",
  "StrongLineColor": "#454545",
  "WarnColor": "#FF4500"
}
```
别忘了重启程序，让它扫描新的主题文件！

## 下载

已发布的版本可从 [releases](https://github.com/rdp-wrapper/rdpWrapper/releases) 获取。

> [!WARNING]
> 微软及其他主要杀毒厂商曾把 RdpWrapper 标记为“恶意软件”。这多半是微软对 RdpWrapper 的敌意所致，而不是因为它真的含毒。微软的标记通常会扩散到其他杀毒厂商。
> RdpWrapper 一向容易被杀毒软件（含 Defender）误报，这多半源于它的行为特征，例如把二进制文件放进 `c:\Program Files\` 并在内存中对包装库进行解压加载。

目前 Defender 不会标记这个发行版，但后续更新很可能在发布后几天内被 Defender 基于机器学习的检测系统标记。

> [!IMPORTANT]
> 如果 Defender 或其他杀毒软件把 RdpWrapper 的任何部分判为恶意软件，可能导致程序无法正常工作或干脆无法启动。
> 若文件存在但被阻止加载，RdpWrapper 将无法启动。
> 强烈建议把 RdpWrapper 的二进制文件加入杀毒软件的扫描排除列表。

> [!TIP]
> 请把以下文件夹加入杀毒软件的排除列表，以免因杀毒检测引发问题：
> c:\Program Files\RDP Wrapper\

RdpWrapper 只能自动为 Defender 添加该排除项；若没有生效，你也可以手动添加。

对于 Defender，可用管理员身份在 PowerShell 中执行：
```powershell
Add-MpPreference -ExclusionPath "c:\Program Files\RDP Wrapper\"
```

> [!CAUTION]
> 如果你的杀毒软件会删除下载的程序文件，可能需要临时关闭实时保护，或把文件保存到已排除的文件夹中。
> 如果你对这个过程不放心，或者杀毒软件由公司统一管理，我们不建议使用 RdpWrapper，请考虑其他替代方案。

## 注意事项

### 启用 USB 重定向
要启用远程桌面 USB 重定向，还需要额外的组策略设置（gpedit）：

`计算机配置\管理模板\系统\设备安装` - `允许访问即插即用接口`（Allow remote access to the Plug and Play interface）-> 已启用

`计算机配置\管理模板\Windows 组件\远程桌面服务\远程桌面会话主机\设备和资源重定向` - `不允许支持的即插即用设备重定向`（Do not allow supported Plug and Play device redirection）-> 已禁用

`计算机配置\管理模板\Windows 组件\远程桌面服务\远程桌面连接客户端\RemoteFX USB 设备重定向` - `允许从此计算机重定向其他受支持的 RemoteFX USB 设备`（Allow RDP redirection of other supported RemoteFX USB devices from this computer）-> 已启用

### 关于音频录制重定向的说明
与 UmWrap 一样，EndpWrap 只在服务器版和家庭版上需要。它会被加载到所有播放/录制远程音频的应用程序中，可能让某些敏感的程序卡住或崩溃。

要启用音频录制重定向，需要把 EndpWrap.dll 和 Zydis.dll 一起复制到 system32 文件夹，然后把下面这个注册表项从 rdpendp.dll 改为 EndpWrap.dll：

HKEY_LOCAL_MACHINE\SYSTEM\CurrentControlSet\Control\Terminal Server\WinStations\RDP-Tcp\AudioEnumeratorDll

## 我可以怎样帮助改进它？
rdpWrapper 团队欢迎反馈与贡献！<br/>
你可以在自己的电脑上验证它是否正常工作。如果发现任何不准确之处，请向我们提交 pull request。若有任何建议或改进，也欢迎直接创建 issue。

另外，别忘了给仓库点个 ★ star ★，让更多人找到它。

## 捐赠！
你捐的每一[杯咖啡](https://patreon.com/SergiyE)都会帮助这个程序变得更好，也让我知道这个项目是有需求的。
