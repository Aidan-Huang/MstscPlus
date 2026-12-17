# MstscPlus

轻量级、零外部依赖的 **单文件** Windows 远程桌面客户端（基于系统原生 `mstscax.dll` 引擎）。在保留传统 `mstsc.exe` 使用习惯与稳定性的同时，补齐「窗口调整大小时自动适应远程分辨率」功能，并保持固定的 DPI 缩放比例。

---

## 为什么需要 MstscPlus？

| 特性 | 系统自带 `mstsc.exe` | 微软新版 Windows App | **MstscPlus** |
| :--- | :--- | :--- | :--- |
| 窗口拖拽 / 最大化 / 分屏自动改分辨率 | ❌ 仅全屏切换时生效 | ✅ 支持 | ✅ **支持**（防抖实时更新） |
| 缩放方式 | 固定缩放或模糊 Smart Sizing | 动态 DPI 缩放 | ✅ **固定 DPI 缩放**（高分屏文字锐利） |
| 无边框悬浮窗点击热区（如右下角弹窗） | ✅ 正常 | ⚠️ 动态 DPI 切换后易错位 | ✅ **正常**（仅改分辨率不切换 DPI） |
| 运行依赖与体积 | 系统自带 | 需 Store / ~300 MB MSIX | ✅ **单文件绿色版**（~783 KB，零外部依赖） |
| 离线 / 内网环境运行 | ✅ | 依赖运行库 | ✅ **直接拷入运行** |

---

## 核心特性

- **窗口自适应分辨率**：拖动窗口边框、最大化、还原、Aero 贴边分屏或切换全屏时，通过 `IMsRdpClient9.UpdateSessionDisplaySettings` 自动将远程桌面原生分辨率调整为当前窗口实际像素（自动偶数对齐），画面始终清晰锐利。
- **固定 DPI 缩放比例**：连接前按本机显示器 DPI 自动匹配（或手动指定 `100%` / `125%` / `150%` / `175%` / `200%`）并锁定缩放比例，只改变分辨率而不触发动态 DPI 缩放，彻底规避部分桌面客户端（如右下角悬浮授权窗）的点击错位问题。
- **经典 `mstsc` 风格全屏浮动工具条**：点击最大化按钮（`□`）、双击标题栏或按 `Ctrl+Alt+Break` 进入无边框全屏后，顶部仅显示本程序提供的紧凑缩短浮动连接栏（隐藏原生重复连接栏），未图钉固定时会自动向上滑出隐藏；鼠标移到屏幕顶部边缘即可滑出，支持图钉固定、水平拖拽位置、打开设置菜单（`•••`）、最小化、还原窗口与关闭会话。同时采用无边框容器全屏并设置 `KeyboardHookMode = 0`，全屏下仍保留本地 `Alt+Tab`、`Win+Ctrl+←/→`（切换虚拟桌面）等系统快捷键。
- **原生窗口系统菜单**：在远程窗口**右键点击标题栏**（或左键点左上角图标），可直接操作：
  - `窗口缩放时自动调整分辨率`（实时开关）
  - `立即同步当前窗口分辨率`
  - `固定缩放比例`（`100%` / `125%` / `150%` / `175%` / `200%`）
  - `智能拉伸 (Smart Sizing)`（用于不支持动态分辨率的老旧系统兼容）
  - `切换全屏 (Ctrl+Alt+Break)`
  - `新建连接...`
- **完全兼容 `.rdp` 与命令行**：支持打开/导出标准 `.rdp` 配置文件，也支持通过命令行快速连接。
- **安全本地存储**：最近连接的服务器列表与窗口偏好保存在 `%APPDATA%\MstscPlus\settings.ini`；勾选「记住密码」后，密码会通过 Windows **DPAPI（当前用户加密域）** 加密保存在 `%APPDATA%\MstscPlus\credentials.dat`，绝不明文存储或写入 `.rdp` 文件。
- **更多实用选项**：支持 **启动时全屏最大化**、**指定显示在 Windows 第几个虚拟桌面**（及全屏菜单中实时移动桌面）、**带入本地麦克风 (Mic)** 与重新设计的高分屏卡片式界面。

---

## 使用方法

### 1. 图形界面启动
直接双击运行 `MstscPlus.exe`，填写或选择：
- **计算机**：支持 `IP`、`IP:端口`、`[IPv6]:端口` 或域名；
- **用户名 / 密码**：支持 `DOMAIN\user`、UPN 或留空使用 Windows 原生凭据弹窗；
- **固定缩放**：默认「自动匹配本机 DPI (固定)」，也可手动锁定为 `100%` ~ `200%`；
- **虚拟桌面与设备选项**：可勾选「显示在 Windows 虚拟桌面」选择目标桌面编号，并按需勾选「调整窗口时自动适应分辨率」、「启动时全屏最大化」、「共享剪贴板」、「映射本地磁盘」、「带入麦克风 (Mic)」、「智能拉伸 (Smart Sizing)」，也支持通过「打开 .rdp」和「保存 .rdp」与系统 `mstsc.exe` 互通配置。

### 2. 命令行启动
```powershell
# 启动图形连接框
MstscPlus.exe

# 直接连接指定主机或端口
MstscPlus.exe 172.31.10.201
MstscPlus.exe /v:172.31.10.201:3389

# 通过 .rdp 文件启动
MstscPlus.exe C:\path\to\server.rdp
```

---

## 系统要求与兼容性

- **本地端**：Windows 10 / Windows 11（x64），依赖系统自带的 `mstscax.dll`（`IMsRdpClient9`+）与 .NET Framework 4.x（系统内置）。
- **远程端**：Windows 8.1 / Windows Server 2012 R2 及以上系统原生支持 RDP 动态显示更新；若连接更早版本的系统，可在连接界面或窗口标题栏右键菜单中开启 **智能拉伸 (Smart Sizing)** 作为兼容回退。

---

## 从源码编译与自检

项目无需安装 Visual Studio 或第三方 NuGet 包，直接使用 Windows 自带的 .NET Framework 4.x 编译器（`csc.exe`）与 PowerShell 即可构建：

```powershell
# 1. 编译生成单文件 bin\MstscPlus.exe
powershell -ExecutionPolicy Bypass -File .\build.ps1

# 2. 运行内置自检（验证内嵌互操作程序集、.rdp 解析、COM/AxHost 绑定）
.\bin\MstscPlus.exe --self-test --log .\obj\selftest.log
```

**构建原理简述**：`build.ps1` 在构建期通过 `oleaut32.dll!LoadTypeLibEx` 与 `TypeLibConverter` 直接从本机 `System32\mstscax.dll` 导出 `obj\MSTSCLib.dll` 互操作程序集，随后将其作为嵌入资源打包进 `bin\MstscPlus.exe` 并在启动时通过 `AppDomain.CurrentDomain.AssemblyResolve` 从内存加载，从而实现真正单文件运行。

---

## 项目结构

| 文件 | 说明 |
| :--- | :--- |
| `Program.cs` | 入口点、Per-Monitor V2 DPI 初始化、内存加载内嵌 `MSTSCLib.dll`、CLI 与 `--self-test` 自检 |
| `RdpHostControl.cs` | 基于 `AxHost` 封装原生 `mstscax.dll` ActiveX 控件并挂载 `IMsTscAxEvents` 事件接收器 |
| `RdpSessionForm.cs` | 远程会话主窗口、防抖动态分辨率同步、固定 DPI 缩放、Win32 系统菜单与全屏管理 |
| `FullScreenBarForm.cs` | 经典 `mstsc` 风格紧凑型全屏浮动工具条（自动隐藏、顶部滑出、图钉固定、横向拖拽与自绘矢量图标） |
| `ConnectDialog.cs` | 高分屏自适应卡片式中文连接配置对话框与 `.rdp` 导入/导出交互 |
| `CredentialStore.cs` | 基于 Windows DPAPI 的主机密码本地加密持久化模块 |
| `VirtualDesktopHelper.cs` | 基于 `IVirtualDesktopManager` 的 Windows 虚拟桌面枚举与窗口迁移辅助类 |
| `RdpConnectionConfig.cs` | `.rdp` 文件解析/生成、主机端口与域名拆分、像素偶数对齐与 `settings.ini` 持久化 |
| `generate_icon.ps1` | 生成多尺寸矢量应用图标 `app.ico`（16px–256px） |
| `app.manifest` | Win32 应用清单（启用 Per-Monitor V2 DPI 感知与 Common Controls v6） |
| `build.ps1` | 零依赖构建脚本（生成图标 + 导出 TypeLib + `csc.exe` 单文件编译） |

---

## 开源协议

本项目基于 [MIT License](LICENSE) 开源。
