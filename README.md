# MstscPlus

轻量级单文件 Windows 远程桌面客户端（基于系统原生 `mstscax.dll` 引擎），在保留传统 `mstsc` 使用习惯与固定 DPI 缩放的同时，支持拖动窗口实时自适应远程桌面分辨率。

## 核心特性

- **窗口自适应分辨率**：拖动窗口边框、最大化、还原或贴边分屏时，防抖调用 `IMsRdpClient9.UpdateSessionDisplaySettings`，自动按当前窗口像素更新远程分辨率，保持文字清晰锐利。
- **固定 DPI 缩放比例**：连接前固定缩放比例（自动匹配本机 DPI 或手动指定 `100%` / `125%` / `150%` / `175%` / `200%`），调整窗口尺寸时仅更新分辨率而不触发动态 DPI 切换，避免部分悬浮窗（如右下角授权弹窗）出现点击热区错位。
- **原生窗口系统菜单**：右键点击标题栏（或左上角图标）可随时开关「窗口缩放时自动调整分辨率」、「立即同步当前窗口分辨率」、切换「固定缩放比例」、开启「Smart Sizing（兼容旧版系统）」、切换全屏或新建连接。
- **兼容传统习惯与命令行**：
  - 支持直接导入/导出标准 `.rdp` 配置文件；
  - 支持命令行启动：`MstscPlus.exe path\to\host.rdp`、`MstscPlus.exe /v:172.31.10.201` 或 `MstscPlus.exe 172.31.10.201`。
- **零外部依赖单文件**：内嵌运行时生成的 `MSTSCLib.dll` 互操作程序集，编译产物仅为单个 `bin\MstscPlus.exe`。

## 本地构建

无需安装 Visual Studio 或额外 SDK，直接使用 Windows 自带 .NET Framework 4.x 编译器与 PowerShell 即可构建：

```powershell
powershell -ExecutionPolicy Bypass -File .\build.ps1
```

构建完成后，可执行文件位于 `.\bin\MstscPlus.exe`。

## 本地自检

运行内置自检以验证内嵌互操作程序集、`.rdp` 读写、像素对齐以及 `mstscax.dll` ActiveX 宿主绑定：

```powershell
.\bin\MstscPlus.exe --self-test --log .\obj\selftest.log
```
