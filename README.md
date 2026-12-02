# 端口占用 / 文件占用 助手

[![Build & Release](https://github.com/yc-2018/windows-port-killer/actions/workflows/release.yml/badge.svg)](https://github.com/yc-2018/windows-port-killer/actions/workflows/release.yml)
[![License: MIT](https://img.shields.io/badge/License-MIT-yellow.svg)](LICENSE)
![Windows](https://img.shields.io/badge/Windows-10%2F11-0078D6?logo=windows)

一个**单文件、零依赖**的 Windows 原生小工具，解决两个日常高频问题：

1. **端口被谁占了？** —— 输入端口号，立刻列出所有占用它的程序，每行一个「结束进程」按钮，点一下就结束。
2. **文件删不掉？** —— 把文件拖进窗口，立刻显示是哪个程序锁着它，同样可以一键结束。

下载即用：**不需要安装、不需要 .NET 环境、不需要联网**，整个程序就一个 `.exe`（约 405 KB）。

![端口占用查询](docs/images/port-usage.png)

![文件占用检测](docs/images/file-lock.png)

---

## ✨ 功能

### 1. 端口占用查询

| 能力 | 说明 |
|---|---|
| 按端口查 | 输入端口号回车即可，支持 1–65535 |
| 结果完整 | TCP / UDP、IPv4 / IPv6 全覆盖，并按程序（PID）聚合 |
| 状态可辨 | 区分 `LISTENING（监听）` / `已建立连接` / `出站连接到该端口` |
| 一键结束 | 每行末尾「结束进程」按钮，双击整行同样可结束 |
| 批量清理 | 右键「结束该进程及其子进程」 |
| 空结果提示 | 该端口没有任何程序使用时，直接提示「端口 xxx 上没有程序在使用」 |

### 2. 文件占用检测

| 能力 | 说明 |
|---|---|
| 拖拽检测 | 把被锁定的文件/文件夹拖进窗口，立刻显示占用它的进程 |
| 粘贴检测 | 支持粘贴路径；`Ctrl+Shift+C` 复制出来的带引号路径会**自动去掉引号**，路径含空格也没问题；一次粘贴多个带引号路径也可分别检测 |
| 定位到进程 | 显示程序名、PID、类型（服务/窗口程序/控制台）、服务名、完整路径 |
| 一键结束 | 每行「结束进程」按钮，结束后列表自动刷新，文件随即可删 |
| 未占用提示 | 文件没被占用时直接告诉你「没有被占用，可以正常删除」 |

### 3. 权限处理

- 普通权限即可完成全部查询。
- 结束受保护的系统进程/服务需要管理员权限：
  - 点右上角**「以管理员身份重启」**（提权时会带上当前查询参数，无需重新输入）；或
  - 直接点结束按钮，权限不足时程序会自动弹 UAC 用管理员 `taskkill` 处理。
- 已经以管理员身份运行时，右上角的提权按钮会**自动隐藏**，状态栏显示「管理员权限」。

> ⚠️ 如果程序正以管理员身份运行，从资源管理器拖文件可能因 Windows UIPI 策略被拒绝（低完整性进程不能向高权限窗口拖放）。此时用**粘贴路径**方式即可，效果完全一致。

---

## 📥 下载

前往 **[Releases](https://github.com/yc-2018/windows-port-killer/releases)** 下载 `PortKiller.exe`，双击即用。

| 文件 | 大小 | 说明 |
|---|---|---|
| `PortKiller.exe` | ~405 KB | 主程序，Windows 10 / 11 直接运行 |

> 文件名是英文的（GitHub 的 Release 资产名经 API 上传时不接受非 ASCII 字符，会被改成 `default.exe`），
> 但程序界面、窗口标题、文件属性里的产品名称全部是中文，可自行重命名为 `端口占用助手.exe`。

---

## 🔧 技术实现

全部使用 Windows 原生 API，不解析 `netstat` 文本，也不依赖任何第三方库。

| 能力 | 使用的 API |
|---|---|
| 端口 → 占用进程 | `GetExtendedTcpTable` / `GetExtendedUdpTable`（取带 PID 的表） |
| 谁锁了文件 | **Restart Manager**：`RmStartSession` / `RmRegisterResources` / `RmGetList` |
| 结束进程 | `Process.Kill()`，权限不足回退提权 `taskkill /F /T` |
| 拖放取路径 | OLE `CF_HDROP`，直接解析 `DROPFILES` 结构 |
| 是否已提权 | `TokenIsElevated` + 令牌提升类型（双判据） |
| 高 DPI 适配 | `GetDpiForWindow` + 自研布局缩放（单 exe 不附带 app.config） |

实现过程中踩过并已解决的坑，供参考：

- **`TCP_TABLE_CLASS` 枚举与文档不符**：实测 IPv4/IPv6 的类号与行结构都要逐个探测，不能照抄 MSDN；IPv6 行的 `state`/`dwOwningPid` 偏移也和文档不同。
- **`TOKEN_ELEVATION_TYPE` 取值与文档不符**：实测未提权 = 3、已提权 = 2，且 `TokenIsElevated` 的类号是 20 而非 19。
- **.NET Framework 4.8 默认不做 WinForms 高 DPI 自动缩放**（需额外 app.config，会破坏单文件），因此自行按实际 DPI 缩放整棵控件树。
- **WinForms 拖放只投递给自身注册了 drop target 的控件**，子控件 `AllowDrop=false` 会让光标变成「禁止」符号，需递归为所有子控件开启。
- **`DataGridView` 默认 `AutoSizeColumnsMode=Fill`** 会忽略显式列宽；`Fill` 列若不在最后会把后面的按钮列挤出可视区。

---

## 🛠 本地编译

需要 Windows + Windows 自带的 .NET Framework 编译器（`C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe`），无需安装 Visual Studio 或 .NET SDK。

```powershell
git clone https://github.com/yc-2018/windows-port-killer.git
cd windows-port-killer
powershell -ExecutionPolicy Bypass -File .\build.ps1
# 产物：dist\PortKiller.exe
```

如需重新生成图标：

```powershell
csc /target:exe /r:System.Drawing.dll test\IconGen.cs /out:test\IconGen.exe
test\IconGen.exe src\app.ico
```

---

## 📁 目录结构

```
windows-port-killer/
├─ .github/workflows/release.yml   # CI：编译 + 自动创建 Release
├─ build.ps1                       # 一键编译（输出 dist\端口占用助手.exe）
├─ docs/images/                    # README 截图
├─ src/
│  ├─ Program.cs                   # 入口（支持 --port / --file 命令行参数）
│  ├─ MainForm.cs                  # 界面（两个标签页 + DPI 自适应）
│  ├─ PortScanner.cs               # 端口 → 进程（IP Helper）
│  ├─ FileLockFinder.cs            # 文件占用者（Restart Manager）
│  ├─ ProcessKiller.cs             # 结束进程 / 提权判定
│  ├─ PathInput.cs                 # 粘贴路径清洗（自动去引号）
│  ├─ DragFiles.cs                 # 拖放取路径（CF_HDROP）
│  └─ Native.cs                    # P/Invoke 声明
├─ test/                           # 自检工具（路径解析、端口扫描、拖放模拟等）
└─ 使用说明.txt
```

---

## 📄 License

[MIT](LICENSE)
