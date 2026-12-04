# AllyDeck 第 0 阶段 Spike：Game Bar 小组件链路验证

这个目录是一个**独立的验证工程**，不属于 `HaloDeck.sln`，也不改动 `src/` 下的任何代码。
它只验证一件事：

> Game Bar 小组件（UWP）+ WebView2 页面 + AppService + 同包全信任进程，这条链路能否编译、打包、在 ROG Xbox Ally X 上安装并跑通。

```
web/index.html ──chrome.webview.postMessage({id, method, payload})──▶ 小组件 C#（UWP）
      ▲                                                                   │ AppService：ValueSet { json }
      └──────── PostWebMessageAsJson(回复) ◀──────────────────────────── 全信任 Host（.NET 8，无窗口）
```

| 工程 | 作用 |
|---|---|
| `AllyDeck.Spike.Widget` | UWP 应用。声明 `microsoft.gameBarUIExtension`（显示名 **AllyDeck Spike**，默认 440×720，可缩放）；在 `OnActivated` 里创建 `XboxGameBarWidget`；页面是 WinUI 2 的 WebView2，加载包内 `web/index.html`。同时以**进程内**方式承载 AppService `com.allydeck.spike.bridge`。 |
| `AllyDeck.Spike.Host` | 全信任 .NET 8 WinExe，没有窗口。作为 AppService 客户端连进小组件，处理 `ping`。日志写到 `%LOCALAPPDATA%\AllyDeck\spike.log`。 |
| `AllyDeck.Spike.Package` | `.wapproj` 打包项目，把以上两个打进同一个 x64 MSIX，声明 `runFullTrust`、`windows.fullTrustProcess`、`windows.appService`。 |

编译和打包全部在 GitHub Actions（`.github/workflows/spike-gamebar.yml`，windows-latest）上完成。
推送到 `spike/**` 分支或手动运行 workflow 都会触发。

---

## 0. 最简单：一键安装 exe

到仓库的 **Releases** 页面，找最新的 `spike-v0.1.<编号>` 预发布，下载 **`AllyDeck-Spike-Setup-x64.exe`** 双击运行：

- SmartScreen 提示“Windows 已保护你的电脑”时，点 **更多信息 → 仍要运行**（exe 没有代码签名）。
- UAC 弹窗点 **是**。安装程序会用 `certutil` 导入测试证书，再调用 `install.ps1 -Unattended` 安装 MSIX 和依赖。
- 失败会弹出错误信息，日志在 `%LOCALAPPDATA%\AllyDeck\setup.log`。
- 卸载：设置 → 应用 → 已安装的应用 → **AllyDeck Spike**（会执行 `uninstall.ps1`：移除 MSIX 包并删除 `CN=AllyDeck Spike Dev` 证书）。

装好后直接跳到第 3 节。下面第 1、2 节是手动安装的备用办法。

## 1. 下载安装包

1. 打开仓库的 **Actions → Spike - Game Bar widget MSIX**，点进最近一次绿色的运行。
2. 页面底部 **Artifacts** 下载 `AllyDeck-Spike-GameBarWidget-x64`（zip）。
3. 在 Ally X 上解压到一个目录，例如 `D:\AllyDeckSpike\`。里面应该有：
   - `AllyDeck.Spike_0.1.<编号>.0_x64.msix` —— 安装包
   - `AllyDeck.Spike.cer` —— 本次构建的自签名证书（**每次构建都不一样**）
   - `install.ps1` —— 一键安装脚本
   - `Dependencies\x64\` —— 框架依赖（VCLibs、.NET Native、Microsoft.UI.Xaml 2.8），通常系统里已经有，脚本会一并装
   - `README.md` —— 本文件

## 2. 安装

1. 在 Windows 桌面模式下，右键开始按钮 → **终端(管理员)**（或“Windows PowerShell(管理员)”）。
2. 执行（把路径换成你解压的位置）：

   ```powershell
   cd D:\AllyDeckSpike
   powershell -ExecutionPolicy Bypass -File .\install.ps1
   ```

   脚本会先检查是否是管理员；然后把 `.cer` 导入“本地计算机 → 受信任的人”，再 `Add-AppxPackage` 安装 msix。
   如果提示文件被阻止，先执行 `Get-ChildItem -Recurse | Unblock-File`。
3. 看到“安装完成：AllyDeck.Spike_…”即可。开始菜单里也会出现 **AllyDeck Spike**（直接点开会以普通窗口显示同一个页面，用于排查）。

> 不需要打开“开发者模式”：只要证书被信任，侧载就可以安装。如果系统策略禁止侧载，安装会报 0x80073CFF，请截图反馈。

## 3. 打开小组件

### Windows 桌面模式

1. 按 **Win+G**（或按一下 **Xbox 键**）打开 Game Bar。
2. 顶部工具栏点 **小组件菜单**（四个方块的图标）。
3. 列表里找 **AllyDeck Spike**，点开；可以点星标收藏，以后会出现在工具栏上。

### Xbox 全屏体验（FSE）

1. 进入全屏体验后，按 **Xbox 键** 呼出 Game Bar（紧凑模式）。
2. 在紧凑模式里找到 **小组件** 入口，打开小组件列表。
3. 找 **AllyDeck Spike** 并打开；用手柄 A 键点“Ping 后台”按钮。
4. 如果紧凑模式里没有自定义小组件入口，试试在紧凑模式里切换到“完整 Game Bar”，或者在 Windows 模式下先把它收藏（星标）后再回到 FSE 查看。

## 4. 要观察并反馈什么

请在 **Windows 模式** 和 **FSE 模式** 各做一遍，每项拍照或截图：

1. **小组件是否出现在列表里**（两种模式分别记录）。
2. **页面是否显示**：应该看到深色背景、标题 “AllyDeck Spike”、绿色的 “Ping 后台” 按钮。
   - 如果是一段白字报错（“WebView2 初始化失败…”或“页面加载失败…”），那是原生兜底界面，请把整段文字拍下来。
   - “版本信息” 区里 `loadMode` 是 `virtualHost` 还是 `navigateToString`，`webFolder` 是什么。
3. **点 “Ping 后台” 后的回复**：
   - 第一次点会先拉起后台（最多等 10 秒），之后应该很快（几十毫秒内）。
   - 回复里关注：`pid`、`elevated`（预期 `false`）、`now`、`monitorCount` 和 `monitors`（每块屏的 `bounds` / `workArea` / DPI）、`explorer.running`、`shellHints`（各进程个数，给以后的 FSE 检测当样本）。
   - “事件” 区应该出现 `bridgeStatus connected` 和 `hostReady`（这是后台主动推给页面的，验证反向推送）。
4. **手柄操作**：在 FSE 里能否用手柄把焦点移到按钮上并按 A 触发。
5. 接上外接显示器时再 Ping 一次，看 `monitorCount` 是否变成 2，以及 FSE 下是“扩展”还是“镜像”。
6. 日志（有问题时一起发回）：
   - 后台：`%LOCALAPPDATA%\AllyDeck\spike.log`
   - 小组件：`%LOCALAPPDATA%\Packages\AllyDeck.Spike_<一串字符>\LocalState\widget.log`
   - 如果第一个路径没有日志，再看 `%LOCALAPPDATA%\Packages\AllyDeck.Spike_<一串字符>\LocalCache\Local\AllyDeck\spike.log`（说明 MSIX 文件写重定向没有关掉）。

## 5. 卸载

管理员或普通 PowerShell 都可以：

```powershell
Get-AppxPackage -Name AllyDeck.Spike | Remove-AppxPackage
```

证书（可选，管理员 PowerShell）：

```powershell
Get-ChildItem Cert:\LocalMachine\TrustedPeople | Where-Object Subject -eq 'CN=AllyDeck Spike Dev' | Remove-Item
```

日志目录可以手动删除：`%LOCALAPPDATA%\AllyDeck\spike.log`。

## 6. 更新到新的构建

每次 CI 构建都会生成新的证书和更高的版本号（`0.1.<运行编号>.0`），直接在新解压的目录里再运行一次 `install.ps1` 即可覆盖升级。
如果报“已安装更高版本”或签名冲突，先按第 5 节卸载再装。

## 本地开发说明

- 打开 `AllyDeck.Spike.sln` 需要 Visual Studio 2022 + “通用 Windows 平台开发” 工作负载 + MSIX 打包工具，以及 Windows SDK 10.0.26100（或通过 `/p:SpikeUapVersion=10.0.xxxxx.0` 指定已安装的版本）。
- 命令行打包（与 CI 一致）：

  ```powershell
  msbuild AllyDeck.Spike.Package\AllyDeck.Spike.Package.wapproj /restore /p:Configuration=Release /p:Platform=x64 /p:UapAppxPackageBuildMode=SideloadOnly /p:AppxBundle=Never /p:AppxPackageSigningEnabled=true /p:PackageCertificateThumbprint=<证书指纹>
  ```
