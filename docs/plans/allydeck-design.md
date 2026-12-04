# AllyDeck 设计方案（v0.1 草案）

基于 HaloDeck v0.6.7（MIT）fork。目标机：ROG Xbox Ally X。
目标：
1. 在 **Xbox 全屏体验（FSE）** 和 **Windows 桌面** 两种模式下都能用；
2. **入口改为 Xbox Game Bar 小组件**（按 Xbox 键呼出），不再依赖 HaloDeck 的右侧滑出侧栏（QAM）；
3. 新增 **多屏**：检测到 ≥2 块屏幕时，把已打开的程序分配到指定屏幕，支持手动分配和自动规则。

---

## 0. 功能范围（2026-12-04 定）

Ally X 自带的 **Armoury Crate** 已经管功耗和风扇，而且它会在切换模式、插拔电、休眠唤醒时重新写入自己的值。两个程序同时写同一组 SMU / EC 寄存器会互相覆盖，用户看到的现象是“设置一会儿就被改回去”。所以 AllyDeck 加了一个开关 **“由 AllyDeck 管理功耗与风扇”**（`settings.json` 字段 `enablePowerAndFanControl`），**默认关闭**，由用户自己决定要不要用 HaloDeck 原有的功耗与风扇功能。

**开关覆盖的功能：**

| 功能 | 关闭（默认，交给 Armoury Crate） | 打开（HaloDeck 原行为） |
|---|---|---|
| TDP 调节：滑条、1W 步进、档位收藏、独立三段（SPL / sPPT / fPPT） | 入口隐藏 | 恢复 |
| 插拔电自动切换 TDP | 入口隐藏，联动停用 | 恢复 |
| 单游戏专属 TDP（启动时套用、退出恢复） | 瓦数步进隐藏，不再套用；专属档里的刷新率和陀螺仪照常生效 | 恢复 |
| 稳态功耗锁、唤醒后 / SMU 漂移后自动锁回（`TdpResumeReconciler`、硬件服务看门狗） | 停用 | 恢复 |
| 风扇与 EC：自动静音、手动定速、温控曲线、心跳续写、退出时恢复自动 | 入口隐藏，全部停用；硬件服务的 `set_fan` 拒绝写入 | 恢复 |
| 稳帧省电（Steady Eco）、CPU 最高频率限制 | 停用 | 恢复 |

关闭时，主控台（bento / cockpit）、硬件页、QAM / 小组件里原来放这些控件的位置换成一行“功耗与风扇由 Armoury Crate 管理”和“在设置中开启”按钮（主控台跳到设置 → 外观与系统，小组件跳到 QAM 的“控制”页）。

**开关位置**：设置 → 外观与系统 → 电源与系统偏好（主控台）；QAM / 小组件的“控制”页。打开时弹一次确认，提示可能与 Armoury Crate 的设置互相覆盖；关闭不需要确认。

**运行时切换（无需重启）：**

- 开 → 关：客户端和硬件服务里所有自动套用立即停止（TDP 锁回、插拔电联动、单游戏瓦数、风扇心跳、稳帧省电、CPU 限频），**不回滚**已经写入的数值，交还给 Armoury Crate。硬件服务通过新的管道操作 `set_power_control` 收到通知：停止锁回和风扇续写，服务停止时也不再写 EC。
- 关 → 开：先通知硬件服务允许写入，再清掉初始同步和插拔电状态；下一轮轮询按 HaloDeck 原逻辑重新套用设置里的 TDP 和风扇。

**始终保留：**

- **读数**：APU 功耗、SMU 实读 SPL / sPPT / fPPT、CPU / GPU 温度、风扇转速、整机功耗与电池估算，照常提供给性能浮窗（原生 / RTSS）、顶部状态条、总控页和硬件页。开关关闭时，浮窗里的“APU 实际/目标”显示 SMU 实读的 SPL（即 Armoury Crate 当前的设定），读不到时只显示实际功耗；打开时与 HaloDeck 一致。
- **HaloDeckHardwareSvc + PawnIO**：保留，用来读 SMU PM 表和 EC 风扇转速。
- **CPU 睿频模式**（Windows 电源计划里的处理器性能提升模式）、刷新率、分辨率、亮度、音量、悬浮窗、RTSS 锁帧、超分注入、手柄映射、陀螺仪、插件等其余功能不受开关影响。

**实现方式**：运行时状态在 `HaloDeck.Core.Services.AllyDeckFeatureScope`（启动时和切换时由 WebUiBridge 写入）。硬件服务客户端、WebUiBridge 的 RPC 和后台逻辑都检查它；硬件服务是 SYSTEM 账户下的另一个进程，用 `set_power_control` 同步。前端按快照里的 `powerControlEnabled` 决定渲染哪套界面。HaloDeck 原有代码没有删除。

**旧设置的兼容**：`settings.json` 里旧的 TDP / 风扇 / 稳帧省电字段照常读入、原样写回（不删除、不报错）。开关关闭时它们不会触发任何写入；打开后继续使用这些值。旧文件里没有这个开关字段时按关闭处理。

**开机自启**：全新安装（没有 `settings.json`）时默认开启，首次运行就注册到 `HKCU\...\Run`（打包运行时走 `AllyDeck.exe` appExecutionAlias，包更新后路径不变）；已经保存过设置的，尊重原来的值。“管理员权限运行”默认仍为关闭：读数靠 SYSTEM 级硬件服务，开关打开后的 TDP / 风扇写入也走硬件服务，主进程不需要提权；以后移动其他提权程序的窗口（多屏）确实需要管理员权限，到第 4 阶段再按需求决定（开启后自启改走计划任务，而且提权进程能否连上小组件的 AppService 还要实机验证）。

---

## 1. 总体架构

```
┌──────────────────────── MSIX 包（AllyDeck）────────────────────────┐
│                                                                     │
│  ① AllyDeck.GameBarWidget（UWP，Game Bar 小组件）                  │
│     - XboxGameBarWidget 激活入口                                   │
│     - WinUI2 WebView2 加载包内 WebUI（复用 HaloDeck 的 440px QAM 布局）│
│     - 只做“转发”：JS ⇄ 小组件 C# ⇄ AppService ⇄ ②               │
│                     │  AppService 连接（同包，按包身份做访问控制）   │
│  ② AllyDeck.exe（全信任 Win32，即 HaloDeck.App 改名）              │
│     - 原有引擎：TDP / 风扇 / 陀螺仪 / OSD / 超分 / 插件运行器       │
│     - 新增 MultiScreen 模块（DisplayService / WindowService /       │
│       PlacementEngine / RuleStore）                                 │
│     - 后台常驻：登录时由任务计划启动；小组件打开时若未运行，        │
│       用 FullTrustProcessLauncher 拉起                              │
│     - 主控台窗口（1200×640）保留，Windows 模式下仍可用              │
└─────────────────────────────────────────────────────────────────────┘
```

为什么这样拆：
- Game Bar 小组件只能是 UWP 应用，处在沙箱里，**没法移动别的程序的窗口，也没法调 TDP**。所以真正干活的必须是同一个包里的全信任进程，这是微软给 Game Bar 小组件配套 Win32 程序的推荐做法。
- HaloDeck 的前端通过 `window.chrome.webview.postMessage` 和 C# 通信，WinUI2 的 WebView2 也是同一套 API，所以 **app.js 基本不用改**，只要在小组件里把消息原样转给 AllyDeck.exe，再把回复转回来。

### 1.1 消息链路

```
app.js  rpc(method, payload)
  → chrome.webview.postMessage({id, method, payload})
  → Widget: CoreWebView2.WebMessageReceived
  → AppServiceConnection.SendMessageAsync({ "json": <原始字符串> })
  → AllyDeck.exe: AppServiceBridge → WebUiBridge.HandleMessageAsync(json)   // 复用现有分发
  → 回复 JSON 原路返回 → CoreWebView2.PostWebMessageAsJson
推送（快照刷新、事件）：AllyDeck.exe 主动 SendMessageAsync → Widget → PostWebMessageAsJson
```

需要改造的点：`WebUiBridge` 现在直接持有一个 WebView2 实例来回复。要抽出 `IUiChannel` 接口（`PostJson(string)`），WPF 的 WebView2 和 AppService 各写一个实现，同一个 bridge 可以同时服务主控台窗口和小组件。

### 1.2 两种模式下的行为

| | Windows 桌面模式 | Xbox 全屏体验（FSE） |
|---|---|---|
| 后台引擎 | 登录时由任务计划启动（沿用现有的最高权限任务） | 同左。**需实测** FSE 下登录任务是否照常触发；不行就由小组件首次打开时拉起 |
| 主入口 | Game Bar 小组件（Win+G / Xbox 键） | Game Bar 小组件（Xbox 键 → 紧凑模式 → 小组件列表） |
| 主控台大窗口 | 托盘图标 / 开始菜单打开 | 隐藏托盘入口（FSE 没有托盘），从小组件里的“打开主控台”按钮打开 |
| 旧的右侧滑出 QAM | 默认关闭，设置里可以重新打开 | 关闭 |
| 模式检测 | `ShellModeDetector`：**实测 FSE 下 explorer.exe 仍在运行（每个会话 1 个），不能用 explorer 是否存在来判断**。改为调研其他信号（Xbox 全屏 shell 进程、相关注册表或系统 API），第 5 阶段先做调研再实现；每 5 秒检查一次，并在会话切换时触发 | |

---

## 2. 小组件页面架构

小组件在 Game Bar 里是一个可缩放的面板。默认大小 **440×720**，正好对上 HaloDeck QAM 的布局；最小 400×560。紧凑模式下由 Game Bar 托管，全部用手柄操作。

```
┌ 顶部状态条 ───────────────────────────┐
│ AllyDeck  · 电量 · APU W/°C · 后台状态 │ ← 后台未连接时显示“正在启动引擎…”
├──────────────────────────────────────┤
│                                      │
│   当前页内容（纵向滚动）              │
│                                      │
├──────────────────────────────────────┤
│ 底部页签：总控 | 游戏 | 多屏 | 设置 | 插件 │ ← LB/RB 切换
└──────────────────────────────────────┘
```

页签说明：
- **总控 / 游戏 / 设置 / 插件**：直接复用 HaloDeck QAM 现有的页面渲染（`renderQamView` 等），改成底部页签导航，因为右侧图标栏在小组件里显得太挤。
- **多屏**：新页面。**只接了一块屏幕时，这个页签仍然显示，但内容是空状态提示**，避免页签时有时无、手柄焦点乱跳。

### 2.1 多屏页（核心新页面）

```
┌ 屏幕布局 ─────────────────────────────┐
│  ┌────┐   ┌──────────┐                │  按实际位置和比例画缩略图
│  │ 1  │   │    2     │                │  1 = 机身屏，2 = 外接屏
│  │机身│   │ LG 27GL  │                │  每块显示名称、分辨率、刷新率
│  └────┘   └──────────┘                │
├ 正在运行的程序 ───────────────────────┤
│ [图标] Chrome           → 屏幕 2   (A) │  每行一个顶层窗口
│ [图标] Discord          → 屏幕 1   (A) │  右侧显示当前所在屏幕
│ [图标] 黑神话：悟空      → 屏幕 1 ⚠ (A) │  ⚠：独占全屏，可能移不动
├ 自动规则 ─────────────────────────────┤
│ Discord   总是 → 外接屏（LG 27GL）  [Y 删除] │
│ + 新建规则                                │
└──────────────────────────────────────┘
```

交互流程（手柄）：
1. 在程序列表按 **A**，底部弹出动作面板：
   - `移到 屏幕 1 / 屏幕 2 / …`（按屏幕列出，当前所在屏幕置灰）
   - `放置方式`：保持大小居中 / 最大化 / 无边框全屏（三选一的分段按钮）
   - `记住：以后自动放到这块屏幕`（开关，打开时同时创建规则）
2. 确认后执行，并 toast 提示结果：成功 / 失败原因（例如“目标程序是管理员权限运行，请以管理员身份运行 AllyDeck”）。
3. 按 **X** 在程序上“闪烁定位”：被选中的窗口边框高亮 1 秒，方便确认是哪个窗口。
4. 按 **Y** 刷新列表。

自动规则：
- 规则内容：`进程名（+ 可选的窗口标题关键字）→ 目标屏幕（按显示器硬件标识）+ 放置方式`。
- 触发时机：① 匹配的程序新开窗口；② 目标屏幕接上（热插拔）时，对已开着的匹配程序补套一次。
- 目标屏幕没接时，规则暂停，不动窗口，列表里显示为“等待屏幕”。

空状态与异常：
- 只有一块屏幕：显示插图和一句“接上第二块屏幕后可以在这里分配程序”。
- FSE 下如果外接屏处于镜像模式（Windows 只认到一块逻辑屏），提示去显示设置里切到“扩展”，并提供一键切换按钮（调用 SetDisplayConfig 的 SDC_TOPOLOGY_EXTEND）。

---

## 3. 多屏内核（AllyDeck.exe 内，新增 `HaloDeck.Core/MultiScreen` + `HaloDeck.App/Native/MultiScreen`）

| 组件 | 职责 | 关键实现 |
|---|---|---|
| `DisplayService` | 枚举显示器，提供稳定 ID、名称、工作区、DPI，监听热插拔 | `QueryDisplayConfig` 拿目标设备路径和友好名称（EDID），`EnumDisplayMonitors` + `GetMonitorInfo` 拿坐标和工作区，`GetDpiForMonitor`；`WM_DISPLAYCHANGE` / `WM_DEVICECHANGE` 触发刷新（防抖 500ms） |
| `WindowService` | 列出用户可见的顶层窗口 | `EnumWindows`，过滤条件：可见、非工具窗口、无 owner、非 cloaked（`DWMWA_CLOAKED`）、标题非空；UWP 应用取 `ApplicationFrameHost` 外框窗口，再解析真实进程；附带图标（base64 PNG）、进程是否提权、是否独占全屏 |
| `PlacementEngine` | 把窗口移到目标屏幕 | 先还原最小化/最大化 → `SetWindowPos` 到目标工作区（按 DPI 换算尺寸）→ 按放置方式执行最大化或无边框全屏；失败时返回明确的错误码（权限不足 / 独占全屏 / 窗口已消失） |
| `RuleStore` | 存取自动规则 | JSON 存在 `%LOCALAPPDATA%\AllyDeck\multiscreen-rules.json`，带 schemaVersion |
| `RuleRunner` | 监听新窗口和屏幕变化并套用规则 | `SetWinEventHook(EVENT_OBJECT_SHOW / EVENT_SYSTEM_FOREGROUND)`，对新窗口延迟 300ms 再套用（等程序自己定位完），每个窗口每次只套用一次，避免和程序自己抢位置 |

新增 RPC（加到 `WebUiBridge` 的分发表）：
`msGetDisplays`、`msGetWindows`、`msMoveWindow {hwnd, displayId, mode}`、`msFlashWindow {hwnd}`、`msGetRules`、`msSaveRule`、`msDeleteRule`、`msSetTopologyExtend`；推送事件：`msDisplaysChanged`、`msRuleApplied`。

---

## 4. 打包、签名与发布

- 方案：`AllyDeck.Package`（Windows 应用打包项目 `.wapproj`），里面放两个应用：UWP 小组件 + 全信任的 AllyDeck.exe。
- 签名：**决定长期使用自签名**（2026-12-04，用户决定：AllyDeck 只给自己用，不做正式代码签名，也不上架商店）。CI 改为**固定一张自签名证书**（PFX 和密码存在 GitHub Secrets，有效期 5 年），这样 Ally X 只需导入一次 `.cer`，以后每次更新双击 `.msix` 覆盖安装即可。Release 附件：用同一张证书签名的 Inno 安装 exe（推荐，下载后双击覆盖安装）、`.msix`、`.cer`、依赖包和 `install.ps1`。**不提供 `.appinstaller` 自动更新通道**（2026-12-04，用户决定：只用签名 exe 覆盖安装；智能应用控制拦 exe 时退回导入 `.cer` 后双击 `.msix`）。
- CI：沿用 `build-and-release.yml`，新增 msbuild 打 MSIX 的步骤（`windows-latest` 自带 VS 2022；**需确认**它带 UWP 工作负载，没有的话就用 `vs_installer` 补装）。产物：`AllyDeck_x64.msix` + `AllyDeck.cer` + `install.ps1`。
- 改名范围（第 1 阶段已完成）：界面品牌文字（中英文同步）、窗口标题、托盘、数据目录（`%LOCALAPPDATA%\AllyDeck`）、单实例互斥锁、开机自启任务名与 Run 键、自动更新源和 issue 链接（指向 `davidd4242/AllyDeck`）。**保持不变**：可执行文件名 `HaloDeck.exe`（自更新脚本和插件运行器 `--plugin-worker` 都依赖它；用户在 Game Bar 和开始菜单里看到的名字由 MSIX 清单决定）、代码命名空间 `HaloDeck.*`、插件 SDK（`HaloDeckPlugin`）、插件商店及其名称、硬件服务名 `HaloDeckHardwareSvc`、关于页里对上游 HaloDeck 仓库的致谢链接。这样以后合并上游更新时冲突最少。
- 打包为 MSIX 后，HaloDeck 原有的“原地替换 exe”式自更新不能用（安装目录只读），第 2 阶段要在打包运行时关闭它，只保留“检查新版本 → 打开 Release 页面”。

---

## 5. 风险与先做的验证（第 0 阶段 spike）

| 风险 | 验证方法 | 不成立时的退路 |
|---|---|---|
| WinUI2 WebView2 能否在 Game Bar 小组件里正常显示 | 最小小组件 + WebView2 显示一个 HTML 页面 | 小组件改用原生 XAML，只做多屏页和几个常用开关，其余功能点“打开主控台” |
| Ally X 的 FSE 紧凑模式里，自签名侧载的小组件能否出现在小组件列表 | 在 Ally X 上装测试包，按 Xbox 键查看 | 退回 HaloDeck 的侧滑 QAM，热键改成 Ally 的 Armoury 键 |
| FSE 下登录任务是否会启动后台引擎 | 装好后重启进 FSE，看进程是否在跑 | 小组件打开时用 FullTrustProcessLauncher 拉起 |
| CI 能否编译 UWP 并打 MSIX | 跑一遍 workflow | 补装 UWP 工作负载，或者改用自托管 runner |
| FSE 下外接屏是镜像还是扩展 | 接屏实测 | 用 SDC_TOPOLOGY_EXTEND 一键切换 |

第 0 阶段只需要你在 Ally X 上安装一个测试包、按 Xbox 键看看小组件能否打开，**做完再进入正式开发**。

### 5.1 第 0 阶段实测结果（2026-12-04，ROG Xbox Ally X，spike-v0.1.5）

| 验证项 | Windows 模式 | Xbox 全屏体验（FSE） |
|---|---|---|
| 自签名侧载的小组件出现在 Game Bar | ✅ | ✅（紧凑模式，Xbox 键呼出） |
| WinUI2 WebView2 显示页面（`virtualHost`） | ✅ | ✅ |
| 小组件 ⇄ AppService ⇄ 全信任进程 | ✅ 首次 1071ms（含拉起后台） | ✅ 55ms |
| 识别到 2 块屏幕 | ✅ `monitorCount: 2` | ✅ `monitorCount: 2` |
| explorer.exe 是否运行 | 运行 | **也在运行** → 模式检测需要换信号 |
| 全信任进程提权 | 否（符合预期） | 否 |

其他发现：
- 智能应用控制（Smart App Control）会拦截未签名的 Inno 安装 exe；改为手动导入 .cer、双击安装 .msix 后可以正常安装，后台进程运行时也没有被拦。**正式版需要代码签名**（Azure Trusted Signing 或上架 Microsoft Store）。
- 结论：Game Bar 小组件入口方案成立，进入正式开发。

---

## 6. 任务拆分

| # | 任务 | 负责 | 验收标准 |
|---|---|---|---|
| 0 | Spike：最小 Game Bar 小组件（WebView2 + AppService + 全信任进程回显）+ CI 打出 MSIX | Codex（high） | CI 产出可安装的 msix；Ally X 上小组件能打开、显示页面、收到全信任进程的回复 |
| 1 | 改名为 AllyDeck（范围见 §4），更新源和数据目录 | Claude（medium） | 编译通过，现有测试全部通过 |
| 2 | `IUiChannel` 抽象 + AppService 桥接，让小组件跑起完整的 QAM 界面 | Codex（high） | 小组件里总控页能实时显示数据、调 TDP |
| 3 | DisplayService + WindowService + 单元测试 | Codex（high） | 过滤规则、ID 稳定性、DPI 换算有测试覆盖 |
| 4 | PlacementEngine + RuleStore + RuleRunner + 单元测试 | Codex（high） | 错误码齐全；规则只套用一次；热插拔后补套 |
| 5 | ShellModeDetector + 两种模式的启动策略 | Codex（high） | 两种模式下都能正确识别，并按 §1.2 的表格运作 |
| 6 | 小组件 UI：底部页签 + 多屏页 + 动作面板 + 空状态，中英双语、深浅双主题、手柄焦点 | Claude（medium） | 440×720 无横向溢出；英文模式没有中文残留；手柄能走通全部流程 |
| 7 | Ally X 实机验收：FSE / Windows 两种模式 × 单屏 / 双屏 | 你 | 见 §2.1 的流程全部走通 |

依赖关系：0 → 2 → 6；1 可以和 0 同时做；3 → 4；5 独立。
