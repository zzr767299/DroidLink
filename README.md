# DroidLink

DroidLink 支持 Windows 与安卓之间的局域网文件传输。管理手机、安装 APK 和浏览手机存储时另用 ADB。

## Windows 界面预览

点击截图可查看大图。配对信息、设备标识和本机路径已遮盖。

| 首页概览 | 设备管理 |
| :---: | :---: |
| [![首页概览](docs/screenshots/windows/overview.png)](docs/screenshots/windows/overview.png) | [![设备管理](docs/screenshots/windows/devices.png)](docs/screenshots/windows/devices.png) |
| **无线连接** | **APK 安装** |
| [![无线连接](docs/screenshots/windows/wireless.png)](docs/screenshots/windows/wireless.png) | [![APK 安装](docs/screenshots/windows/apk-install.png)](docs/screenshots/windows/apk-install.png) |

## 免调试传文件

1. 在同一可信局域网内，打开 Windows 1.2.0 和安卓 0.3.0。已有有效配对记录可直接重连。使用本次发布包时先退出旧版，再启动 `dist\DroidLink-1.2.0-win-x64\DroidLink.exe`。
2. 在手机 **DroidLink → 扫码配对** 扫电脑「无线连接 → 局域网传文件」的二维码，核对后点配对。Wi-Fi 设置和开发者选项里的扫码入口不识别此码。也可点「发现电脑」，选电脑后输入电脑显示的六位码。
3. 在手机点「上传文件」发到电脑。电脑发给手机时，点「打开共享目录」并放入文件，在手机刷新后点文件下载。软件设置中的默认下载目录也是此共享目录。
4. 以后先运行电脑端，再打开手机 App，自动连接上次的电脑。端口或 IP 变化时会尝试 UDP 发现。换网后连不上可点「刷新」，广播受限时重新扫码。手机连电脑移动热点时，在电脑点「切换地址」选热点网卡。仍失败请检查专用网络入站和路由器访客隔离。
5. 局域网配对不增加 ADB 在线设备数。应用使用明文 HTTP，仅在可信网络使用。电脑保留最近 12 条配对，可在无线连接页撤销全部配对。

## 自动开启移动热点

Windows 端默认在启动时尝试开启系统的移动热点，沿用已有名称、密码和共享来源。已开启时不会重启，退出软件也不会主动关闭。可在「软件设置 → 热点与设备」取消勾选并保存。热点不可用时可在「无线连接」点「热点设置」或「开启热点」。二维码优先选择 Wi-Fi Direct 网卡，可切换地址。

安卓 10 及以上不允许普通应用静默打开 Wi-Fi 或读取全部系统保存的网络。Wi-Fi 关闭时，手机启动会弹出系统面板，打开开关即可。已保存的网络由系统选择，请允许热点自动连接。需要添加额外的 WPA2 热点时，可点「Wi-Fi → 添加热点」并批准安卓的网络建议。可添加多组，系统选择在线网络，DroidLink 不保留密码。「清除建议」只清除本应用提交的建议。Wi-Fi 恢复后重新验证上次配对的电脑。

## 手机故障日志

复现故障后（包括闪退后重新打开）点「导出日志 → 保存 TXT」，选择下载目录。日志只留在应用私有目录，按两份各 256 KiB 轮换，导出时合并。含系统及机型、上次进程退出原因、相机权限、扫码流程、网络状态和异常堆栈。应用不写入异常原文、配对码、二维码、令牌、Wi-Fi 密码和文件内容。可从同一对话框清除。升级之前没有记录的崩溃堆栈无法补采。

## 技术栈

- C# / .NET 10（`net10.0-windows10.0.19041.0`）
- WPF + XAML，Fluent 深色主题
- MVVM：CommunityToolkit.Mvvm
- DI：Microsoft.Extensions.DependencyInjection
- 配置：JSON（`%AppData%\DroidLink\settings.json`）
- 日志：Serilog（文件 + Debug，按天滚动）
- 测试：xUnit

## 目录结构

```
DroidLink.sln
src/
  DroidLink.App/             WPF 外壳、ViewModels、Views、主题、导航、DI
  DroidLink.Core/            Models、接口、业务规则（设置归一化、APK 校验、端点解析）
  DroidLink.Infrastructure/  ADB 进程适配、JSON 配置/历史、Serilog、DI 扩展
tests/
  DroidLink.Core.Tests/
  DroidLink.Infrastructure.Tests/
scripts/                  run-dev.ps1（开发启动）/ publish.ps1（发布）/ build-installer.ps1（打包安装程序）
installer/                Inno Setup 安装包脚本
dist/                     发布产物（publish.ps1 生成，已加入 .gitignore）
```

依赖方向：`App → Core + Infrastructure`，`Infrastructure → Core`，`Core` 不依赖任何 UI/ADB 实现。

## 发布（日常使用请用这个）

```powershell
.\scripts\publish.ps1 -Zip -Shortcut
```

产物：

| 文件 | 说明 |
| --- | --- |
| `dist\win-x64\DroidLink.exe` | **自包含单文件（约 59 MB），双击即可运行，不需要安装 .NET 运行时** |
| `dist\DroidLink-1.2.0-win-x64.zip` | 便携压缩包，拷到任意 Windows 10/11 x64 机器解压即用（`-Zip`） |
| 桌面快捷方式 `DroidLink.lnk` | 指向发布版 EXE（`-Shortcut`） |

打包安装程序（需先安装 Inno Setup 6）：

```powershell
winget install -e --id JRSoftware.InnoSetup
.\scripts\build-installer.ps1
```

输出 `dist\installer\DroidLink-Setup-1.2.0-x64.exe`，默认安装到当前用户目录，不需要管理员权限。

> **重要**：`src\DroidLink.App\bin\Debug\net10.0-windows10.0.19041.0\DroidLink.exe` 是框架依赖的开发产物，
> 本机 .NET 10 只装在用户目录且未注册到系统，**双击它会无提示退出（实测退出码 150）**，
> 看起来像“文件不存在”。日常使用请始终用 `dist\win-x64\DroidLink.exe`。

## 构建与运行（开发）

环境要求：

1. **.NET 10 SDK**（示例安装路径为 `%USERPROFILE%\.dotnet10`，版本 10.0.403）。
   其他机器可执行 `winget install Microsoft.DotNet.SDK.10`。
2. 运行应用还需要 **.NET 10 Desktop Runtime**（SDK 自带）。
   若未注册到系统，需设置 `DOTNET_ROOT`；也可安装 `Microsoft.DotNet.DesktopRuntime.10`。
3. Google ADB（Platform-Tools）需在 `PATH`、`ANDROID_HOME`/`ANDROID_SDK_ROOT` 或常见 SDK 目录中，
   也可以在“软件设置”里手动指定 `adb.exe`。

构建：

```powershell
& "$env:USERPROFILE\.dotnet10\dotnet.exe" build DroidLink.sln
& "$env:USERPROFILE\.dotnet10\dotnet.exe" test DroidLink.sln
```

运行（开发环境，SDK 未注册到系统时）：

```powershell
.\scripts\run-dev.ps1
```

或手动：

```powershell
$env:DOTNET_ROOT = "$env:USERPROFILE\.dotnet10"
.\src\DroidLink.App\bin\Debug\net10.0-windows10.0.19041.0\DroidLink.exe
```

开发产物依赖 .NET 10 Desktop Runtime；需要免安装运行时请使用上面的 `scripts\publish.ps1`。

## 数据文件

| 内容 | 路径 |
| --- | --- |
| 应用设置 | `%AppData%\DroidLink\settings.json` |
| 安装/传输历史 | `%AppData%\DroidLink\activity.json` |
| 文件日志 | `%AppData%\DroidLink\logs\droidlink-YYYYMMDD.log` |

配置与历史写入采用“临时文件 + 原子替换”，损坏文件会自动备份为 `*.corrupt-时间戳` 并回退默认值。

## 第一阶段已完成

- 解决方案与三项目分层引用
- MVVM 基础设施（`ObservableObject`、`RelayCommand`、导航服务、页面刷新接口）
- 无边框 Fluent 窗口、左侧导航、首页/设备/无线/安装/传输/照片/日志/设置 8 个完整页面
- 深色主题、环境光晕、圆角卡片、状态色、空状态（明确标注未接入真实设备）
- JSON 设置读写、安装/传输历史、Serilog 日志、日志级别即时切换
- 真实 ADB 进程适配：设备发现、无线 connect/pair/disconnect、install、push/pull、照片元数据
- 34 个 Core 测试 + 26 个 Infrastructure 测试

## 第二阶段已完成

- **安装进度与取消**：`adb install` 输出实时解析，界面显示阶段文案（推送/安装/完成）与不确定进度条，
  可随时取消；取消会终止 adb 进程树，不留下半装状态。
- **上传/下载进度**：真实百分比 + 已传输/总字节。由于 adb 在重定向输出时不再打印百分比，
  改为解析输出 + 轮询远端文件大小（上传）与本地临时文件大小（下载）。
- **安全下载**：先写入隐藏临时文件 `*.droidlink-<guid>.part`，成功后原子替换目标文件；
  失败或取消会删除临时文件，绝不破坏已存在的同名文件。
- **按设备串行执行**：同一设备的命令通过 `SemaphoreSlim` 串行化，避免并发 adb 会话互相干扰；
  取消时不会占用信号量。
- **ADB 服务重启**：设备页提供“重启 ADB 服务”，执行 `kill-server` + `start-server`，
  并刷新环境探测结果，用于解决 adb 卡死/设备列表不刷新。
- **设备文件浏览器**：文件传输页内嵌 `/sdcard` 目录浏览，支持进入目录、返回上级、刷新，
  一键“选为下载文件”或“设为上传目录”，字段自动回填。
- **错误本地化**：`INSTALL_FAILED_*` 等失败码翻译为中文可操作提示，同时保留原始错误写入日志与安装记录。
- **单元测试**：34 个 Core 测试 + 60 个 Infrastructure 测试（共 94 个，全部通过）。

## 无线自动发现（P1 已完成）

无线连接页现在会主动寻找手机，不再需要翻系统设置抄 IP：

- **mDNS 自动发现**：进入“无线连接”页即执行 `adb mdns services`，解析手机“无线调试”广播的
  连接端口（`_adb-tls-connect._tcp`）与配对端口（`_adb-tls-pairing._tcp`），列成可点击的设备卡片。
- **一键连接**：点击“连接”直接写入地址并调用 `adb connect`，无需手输 IP 与端口。
- **配对端口回填**：点击配对条目会自动填入“配对地址”，只需再输入手机上的 6 位配对码。
- **局域网扫描（兜底）**：点击“扫描局域网”时按本机网段并发探测 5555 端口，覆盖旧版
  `adb tcpip 5555` 场景；大于 /24 的网络只扫描本机所在 /24，避免扫描失控。
- **最近连接记忆**：连接成功的端点写入 `settings.json`（最多 12 条，按时间倒序），
  下次打开可直接“连接”或“忘记”。
- **单元测试**：新增 mDNS 解析、网段计算、端点记忆、端口探测等用例（共 119 个，全部通过）。

> 仍需在手机上手动打开“无线调试”；Android 11+ 首次连接仍要输入一次配对码——
> 这是 Android 的系统限制，PC 端无法绕过。彻底免操作需要手机端 App（后续阶段）。

## 局域网直连通道（P2 · 电脑端 + 手机端初版已完成）

彻底绕开 ADB 的第二条通道：手机端 App 配对一次后，文件收发全部走局域网 HTTP。

| 能力 | 说明 |
| --- | --- |
| **UDP 自动发现** | 手机广播 → 电脑应答，手机直接拿到地址与端口，无需输入 IP |
| **6 位配对码** | 界面显示，10 分钟有效、一次性使用、连续错 5 次自动换码 |
| **二维码配对** | 卡片内直接显示二维码（`droidlink://pair?...`），用手机 DroidLink 扫码并确认 |
| **令牌鉴权** | 配对后签发 256 位令牌，除 ping/pair 外全部接口强制校验 |
| **目录浏览 / 下载** | `/api/files`、`/api/files/content`，下载支持 Range 断点续传 |
| **上传** | 请求体直传，先写 `.part` 再原子替换，失败自动清理 |
| **路径安全** | 越界、盘符、UNC、NTFS 数据流、Windows 保留名（含 `NUL.txt`）全部拒绝 |

协议文档（手机端照此实现即可）：[docs/lan-protocol.md](docs/lan-protocol.md)

电脑端已在真实网络中验证：UDP 广播应答正常、配对换令牌、上传 34 字节 → 列目录 → 下载内容一致、
错误配对码返回 401、路径越界返回 400。

**手机端 App**：`android/` 目录，Java 实现，相机使用 CameraX，二维码在本机用 ZXing Core 解码。

| 手机端能力 | 说明 |
| --- | --- |
| 自动发现 | UDP 广播搜索局域网内的电脑，列出后点击即可（真机网络生效） |
| 配对 | 输入电脑屏幕上的 6 位配对码，令牌写入本地，下次直接连 |
| **扫码配对** | App 内扫码、确认电脑地址即可 |
| 浏览 / 下载 | 进入电脑目录、点文件下载，带百分比进度；保存到系统「下载/DroidLink」 |
| 上传 | 选中手机文件上传到电脑当前目录（原文件名保留） |
| 系统分享 | 任意 App “分享 → DroidLink” 直接把文件传到电脑 |
| **常驻前台服务** | 配对后常驻通知，避免被系统回收（Android 14 的 dataSync 前台服务类型） |
| **断点续传** | 下载按 `Range` 续传、上传按 1 MB 分片续传；断网或强杀进程后重试自动接上 |

构建：

```powershell
.\scripts\build-android.ps1 -Configuration Release
.\scripts\build-android.ps1 -TestOnly  # 在独立目录执行日志与 Android 14 界面测试
```

产物：`dist\DroidLink-Android-0.3.0.apk`。

**旧版 0.1.0 已实测**（Android 14 模拟器，真实 HTTP 请求，非模拟数据）：
安装启动 → 输入 `10.0.2.2:47800` + 配对码 → 配对成功 → 列出电脑目录 →
下载 57 字节文件（内容逐字节一致）→ 分享上传 57 字节文件（文件名与内容一致）→
前台服务 `isForeground=true foregroundServiceType=dataSync` →
MediaStore 下载落到 `/sdcard/Download/DroidLink/android-test.txt`（34 字节，内容一致）→
用 `droidlink://pair?...` 唤起 App 自动配对并列出目录（二维码路径，扫码后走的就是这条 URI）→
160 MB 文件下载到 21 MB 时强杀进程，重试后**续传**，最终 MD5 与源文件一致（`2adf81e1…`）→
上传预置 30 MB 半截文件后分享上传，从 30 MB 续传至 160 MB，MD5 一致。

**当前限制**：

- 前台服务已常驻，但小米/HyperOS 仍建议手动加自启动白名单，否则极端省电策略下会被杀。
- Android 9 及以下走公共目录 + 存储权限；Android 10+ 走 MediaStore，无需权限。
- 下载先写 App 缓存区的 `.part`，完成后才落进「下载」目录，因此大文件会多一次本地复制；
  换来的是中断时不污染下载目录、且支持续传。
- 模拟器网络为 NAT，UDP 广播到不了宿主机，所以自动发现在模拟器里不生效（真机正常）；
  手动填地址路径可用。

## 当前限制 / 下一阶段

- 手机 App 自动记住最近配对的一台电脑。
- 设备“演示状态”空 UI 只在没有真实设备时显示，不注入假数据。
- 照片页目前只读取元数据与支持下载，缩略图/相册分页未实现；
  列表按“行”做虚拟化（`VirtualizingStackPanel` + Recycling），500 张也只创建可见的二十来个卡片。
- 文件浏览器只读取单层目录（不做递归搜索），暂不支持重命名/删除/新建目录。
- 多设备场景下仍以“当前选中设备”为目标，未提供多设备任务队列与并行进度面板。
- 建议下一阶段：照片缩略图与相册分页、多设备任务队列、APK 签名/版本解析、拖拽上传到指定目录、
  系统托盘与开机检测。
