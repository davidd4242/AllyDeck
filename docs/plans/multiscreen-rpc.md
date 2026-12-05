# 多屏 RPC 契约（v1.1）

内核：`feat/multiscreen-core`（HaloDeck.exe，`WebUiBridge` 分发表）。前端：`feat/multiscreen-ui`。
本文件是两边唯一的约定；改动契约时先改这里，再通知另一方。

## 0. 通用约定

- 调用：`rpc(method, payload)`，走现有 `{id, method, payload}` → `{type:"response", id, ok, result, error}`。
- **两层错误**：
  - **调用层**（payload 缺字段、类型错、hwnd 字符串无法解析等编程错误）：内核抛异常 → `rpc()` 的 Promise **reject**，`error` 为可读文本。前端按 bug 处理即可。
  - **业务层**（窗口移不动、屏幕不在等）：Promise **resolve**，`result.ok === false`，带 `errorCode` 和 `message`。前端据 `errorCode` 给 toast 文案，`message` 只作调试 / 兜底显示（中文，可能含 Win32 错误号）。
- 所有返回对象都带 `ok: boolean`（查询类方法恒为 `true`）。
- 字段命名 camelCase；枚举一律小写字符串；可选字段缺省时为 `null`（不省略）。
- `hwnd`：字符串，十六进制，形如 `"0x1A2B3C"`。前端原样回传即可，不要做数值运算。
- 坐标单位：**物理像素**（虚拟桌面坐标，主屏左上角为 0,0，可能为负）。

### 0.1 错误码 `errorCode`

| 值 | 含义 | 建议文案 |
|---|---|---|
| `ElevationRequired` | 目标进程是管理员权限运行，而 AllyDeck 没有提权（UIPI 拦截），移动 / 改样式失败 | “该程序以管理员身份运行，请以管理员身份运行 AllyDeck 后重试” |
| `ExclusiveFullscreen` | 目标窗口疑似独占全屏（D3D exclusive），强行移动会黑屏或被游戏拉回 | “该程序处于独占全屏，请在游戏内改为无边框/窗口化后再移动” |
| `WindowGone` | hwnd 已失效（窗口关闭了） | “窗口已关闭”，并刷新列表 |
| `DisplayGone` | `displayId` 对应的屏幕当前未连接 | “目标屏幕未连接” |
| `WindowCloaked` | 窗口仍被隐藏或无法确认可见性，坐标可能已经改变 | “请先打开该窗口再重试” |
| `WindowOnOtherDesktop` | 外壳隐藏的窗口属于另一虚拟桌面 | “请切换到该窗口所在的虚拟桌面后再移屏” |
| `MoveTimeout` | 等待窗口响应超时 | “请刷新确认当前位置” |
| `NotFound` | 规则 id 不存在（`msDeleteRule` / `msSaveRule` 更新时） | — |
| `InvalidRule` | 规则字段不合法（进程名为空、模式非法等） | 显示 `message` |
| `TopologyFailed` | `SetDisplayConfig` 切换扩展失败 | “切换失败，请到 Windows 显示设置里选择‘扩展这些显示器’” |
| `Unknown` | 其他 Win32 失败 | 显示 `message` |

### 0.2 放置方式 `mode`

| 值 | 行为 |
|---|---|
| `keep` | 保持窗口大小（按两块屏的 DPI 比例换算），居中于目标屏**工作区**；放不下时等比缩小到工作区内 |
| `maximize` | 移到目标屏后最大化 |
| `borderless` | 去掉标题栏和边框，覆盖目标屏整块 **bounds**（无边框全屏）；内核记住原样式、外框和源 DPI，之后用 `keep` / `maximize` 移动同一窗口时恢复样式并按源 DPI 换算尺寸 |

## 1. 数据结构

### 1.1 `Display`

```jsonc
{
  "id": "mon-3f9a1c0e2b7d4a55",     // 稳定 ID：由显示器设备路径（QueryDisplayConfig 目标的 monitorDevicePath）哈希得到；同一显示器接同一接口时不变
  "edidKey": "GSM-5B7F",            // EDID 厂商码-产品码；换了接口 id 会变，规则会退回用它匹配（仅当当前只有一块屏匹配）。读不到时为 null
  "index": 1,                        // 显示序号：机身屏恒为 1，其余按位置从左到右、从上到下编号（UI 的“屏幕 1 / 屏幕 2”）
  "name": "LG ULTRAGEAR",           // EDID 友好名；内置屏读不到时为 "内置屏幕"
  "gdiDeviceName": "\\\\.\\DISPLAY2", // 仅调试用，会变，不要存
  "isInternal": true,                // 机身内置屏（输出技术为 internal / eDP / LVDS / DSI）
  "isPrimary": false,
  "mirrored": false,                 // 该逻辑屏由多个物理显示器镜像组成
  "mirrorTargets": [                 // mirrored 为 true 时列出所有物理显示器；否则为 []
    { "id": "mon-…", "name": "…", "isInternal": true }
  ],
  "bounds":   { "x": 0, "y": 0, "width": 1920, "height": 1080 },
  "workArea": { "x": 0, "y": 0, "width": 1920, "height": 1032 },
  "dpi": 144,                        // GetDpiForMonitor(MDT_EFFECTIVE_DPI)
  "scale": 1.5,                      // dpi / 96
  "refreshRateHz": 120               // 读不到时为 null
}
```

### 1.2 `WindowInfo`

```jsonc
{
  "hwnd": "0x1A2B3C",
  "title": "Discord",
  "name": "Discord",                 // 显示名：exe 的 FileDescription（如 "Google Chrome"），没有时用进程名去掉 .exe
  "processName": "Discord.exe",      // 带扩展名；UWP 应用是真实进程（不是 ApplicationFrameHost.exe）
  "processId": 1234,
  "exePath": "C:\\…\\Discord.exe",  // 取不到（受保护 / 提权进程）时为 null
  "icon": "data:image/png;base64,…", // 32×32 PNG；取不到或 includeIcons=false 时为 null
  "displayId": "mon-…",              // 窗口当前所在屏幕（MonitorFromWindow，最近原则）
  "state": "normal",                 // "normal" | "minimized" | "maximized"
  "bounds": { "x": 0, "y": 0, "width": 800, "height": 600 },  // 当前外框（最小化时为还原位置）
  "isElevated": false,               // 目标进程是否提权
  "canMove": true,                   // = !(isElevated && !selfElevated)；false 时移动必然返回 ElevationRequired
  "exclusiveFullscreen": false,      // 疑似独占全屏（UI 显示 ⚠）
  "isBorderless": false,             // 是否由 AllyDeck 设成了无边框（可还原）
  "isUwp": false
}
```

### 1.3 `Rule`

```jsonc
{
  "id": "r-8c1f0a2b",                // 内核生成；新建时前端不传或传 null
  "processName": "Discord.exe",      // 匹配不区分大小写；可带或不带 .exe（内核统一补成带 .exe）
  "titleContains": null,             // 可选标题关键字（不区分大小写的子串）；null / "" 表示不限
  "displayId": "mon-…",
  "displayName": "LG ULTRAGEAR",     // 保存时的显示名，屏幕未连接时 UI 用它显示
  "displayEdidKey": "GSM-5B7F",      // 可为 null
  "mode": "maximize",                // keep | maximize | borderless
  "enabled": true,
  "status": "active",                // 只读，内核计算：active | waitingDisplay（目标屏未连接，规则暂停）| disabled
  "createdAt": "2026-12-04T08:00:00Z",
  "updatedAt": "2026-12-04T08:00:00Z"
}
```

同一 `processName + titleContains`（不区分大小写）只允许一条规则；再次保存视为更新。

## 2. 方法

### `msGetDisplays`
- payload：`{}`
- result：
```jsonc
{ "ok": true, "displays": [Display], "displayCount": 2, "mirrored": false, "canExtend": false }
```
  - `displayCount`：逻辑屏数量（镜像算 1 块）。
  - `mirrored`：任一逻辑屏是镜像组合。
  - `canExtend`：`mirrored === true` 时为 true，前端据此显示“切换为扩展”按钮。
  - 排序：按 `index` 升序。

### `msGetWindows`
- payload：`{ "includeIcons": true }`（可省略，默认 true；图标有缓存，第二次起很快）
- result：`{ "ok": true, "selfElevated": false, "windows": [WindowInfo] }`
  - 顺序：Z 序（最上面的在前）。
  - 已排除：AllyDeck 自己的窗口、Game Bar 及其小组件、桌面 / 任务栏 / 开始菜单 / Xbox 全屏体验外壳、不可见 / 工具窗口 / 有 owner / 幽灵窗口 / 标题为空的窗口。
  - 检测到 Xbox 全屏体验时，当前虚拟桌面上仅带 `DWM_CLOAKED_SHELL` 的合格窗口可进入列表。应用自行隐藏、继承隐藏、组合标志、其他虚拟桌面和无法确认桌面归属的窗口仍被过滤。UWP 外框还须带有效的应用内容窗口。

### `msGetForeground`
- payload：`{}`
- result（有程序窗口时）：
```jsonc
{ "ok": true, "kind": "window", "source": "current",   // current | last | zorder
  "hwnd": "0x1A2B3C", "name": "Google Chrome", "icon": "data:image/png;base64,…", "displayId": "mon-…",
  "window": WindowInfo }
```
- result（确实没有任何程序窗口时）：
```jsonc
{ "ok": true, "kind": "desktop", "source": null, "hwnd": null, "name": null, "icon": null,
  "displayId": "mon-…",   // 主屏 ID（无屏幕时为 null），前端显示“桌面”+ 通用图标
  "window": null }
```
- 取值顺序：
  1. 当前前台窗口本身合格（过滤规则同 `msGetWindows`）→ `source: "current"`；
  2. 否则（打开 Game Bar 时前台是 Game Bar 浮层）→ 内核持续跟踪 `EVENT_SYSTEM_FOREGROUND` 记住的**最近一个合格前台窗口** → `source: "last"`；
  3. 那个窗口已关闭 / 隐藏 → Z 序里第一个合格窗口（优先未最小化的）→ `source: "zorder"`；
  4. 都没有 → `kind: "desktop"`。
- 跳过：Game Bar 及小组件宿主（GameBar.exe、GameBarFTServer.exe、XboxGameBarWidgets.exe、GameBarPresenceWriter.exe、AllyDeck.GameBarWidget.exe）、AllyDeck 自己、Xbox 全屏体验外壳、Shell / 任务栏 / 开始菜单 / 搜索 / 输入法 / 锁屏等。
- `name` / `icon` / `displayId` 与 `window` 里的同名字段相同，放在顶层方便首页直接用；`icon` 与 `msGetWindows` 共用缓存。

### `msMoveWindow`
- payload：
```jsonc
{ "hwnd": "0x1A2B3C", "displayId": "mon-…", "mode": "keep", "remember": false, "titleContains": null }
```
  - `mode` 省略时为 `keep`；`remember` 省略为 false；`titleContains` 只在 `remember: true` 时用。
- 同一 HWND 的移动依次执行。内核回读窗口外框、实际显示器、放置状态和可见性后才返回成功。可尝试移动当前虚拟桌面上仅带外壳隐藏标志的窗口。Windows 仍隐藏窗口时返回 `WindowCloaked`。
- 等待窗口超时返回 `MoveTimeout`，窗口拒绝目标位置时返回 `Unknown`。超时涵盖同一 HWND 的排队时间。已经进入窗口过程的原生调用可能稍后才结束，在此期间该 HWND 的后续移动仍需等待。
- result 成功：
```jsonc
{ "ok": true, "hwnd": "0x1A2B3C", "displayId": "mon-…", "mode": "keep",
  "bounds": { "x": …, "y": …, "width": …, "height": … },   // 移动后的外框
  "rule": Rule | null }                                     // remember 为 true 时是新建 / 更新后的规则
```
- result 失败：
```jsonc
{ "ok": false, "errorCode": "ElevationRequired", "message": "…", "hwnd": "0x1A2B3C", "rule": Rule | null }
```
  - `remember: true` 时，只要还能拿到窗口的进程名（即不是 `WindowGone`），规则**照常保存**并在 `rule` 里返回，即便这次移动失败（例如提权后下次就能生效）。
  - 成功后内核**不**额外广播事件；前端自己刷新列表。

### `msFlashWindow`
- payload：`{ "hwnd": "0x1A2B3C" }`
- result：`{ "ok": true }` 或 `{ "ok": false, "errorCode": "WindowGone" | "Unknown", "message": "…" }`
  - 效果：窗口外框叠加约 1 秒的高亮描边（并调用 FlashWindowEx 闪任务栏按钮）。不改变前台窗口。

### `msGetRules`
- payload：`{}`
- result：`{ "ok": true, "rules": [Rule] }`（按创建时间升序）

### `msSaveRule`
- payload：`{ "rule": { "id": null | "r-…", "processName": "…", "titleContains": null, "displayId": "mon-…", "displayName": "…", "mode": "keep", "enabled": true } }`
  - `processName` 和 `displayId` 必须是字符串。缺字段、传入 `null` 或类型错误会使 Promise reject。显式传入空串或纯空白时，返回业务错误 `InvalidRule`。
  - `mode` 与 `enabled` 省略时分别取 `keep` 与 `true`。
  - `displayName` / `displayEdidKey` 可省略：屏幕已连接时内核自动补；未连接时用传入值。
  - 有 `id` 时更新该规则（不存在 → `NotFound`）；无 `id` 时新建，若已有同 `processName + titleContains` 的规则则更新那条。
- result：`{ "ok": true, "rule": Rule }` 或 `{ "ok": false, "errorCode": "InvalidRule" | "NotFound", "message": "…" }`
  - 保存成功后，如果规则启用且目标屏已连接，内核会立即对已经开着的匹配窗口套用一次（结果通过 `msRuleApplied` 推送）。规则更新、禁用或删除会使旧版本的排队任务失效，旧版本的结果也会停止推送。

### `msDeleteRule`
- payload：`{ "id": "r-…" }`
- result：`{ "ok": true }` 或 `{ "ok": false, "errorCode": "NotFound", "message": "…" }`

### `msSetTopologyExtend`
- payload：`{}`
- result：`{ "ok": true }` 或 `{ "ok": false, "errorCode": "TopologyFailed", "message": "…", "win32Error": 87 }`
  - 切换后屏幕变化通过 `msDisplaysChanged` 推送（约 0.5～2 秒后）。

## 3. 推送事件

走现有 `{type:"event", eventName, data}`，广播给所有通道（主控台 + 小组件）。

### `msDisplaysChanged`
```jsonc
{ "displays": [Display], "displayCount": 2, "mirrored": false, "canExtend": false }
```
与 `msGetDisplays` 的 result 相同（无 `ok` 字段）。屏幕插拔、分辨率 / DPI / 拓扑变化后防抖 500ms。只有到期时的稳定快照发生变化才推送。`msGetDisplays` 可提前读到当前布局，查询本身不会触发广播或重连补套。前端收到后建议同时重新拉 `msGetRules`（`status` 可能变化）和 `msGetWindows`。

### `msRuleApplied`
```jsonc
{
  "ok": true,
  "errorCode": null,                  // 失败时同 0.1 节
  "message": null,
  "ruleId": "r-…",
  "processName": "Discord.exe",
  "hwnd": "0x1A2B3C",
  "title": "Discord",
  "displayId": "mon-…",
  "displayName": "LG ULTRAGEAR",
  "mode": "maximize",
  "trigger": "windowShown"            // windowShown | displayReconnected | ruleSaved
}
```

### `msForegroundChanged`
载荷与 `msGetForeground` 的 result 完全相同（含 `ok: true`）。前台程序（`kind` / `hwnd`）或它所在的屏（`displayId`）变化后防抖约 300ms 发出；只是切到 Game Bar 时不发（因为“最近的程序”没变）。触发来源：前台切换、被跟踪或正在展示的窗口关闭 / 隐藏、窗口拖动结束、屏幕变化、手动移动及规则移动成功。查询当前程序和按 Z 序回退均不会写入真实前台历史。

## 4. 快照字段

`getSnapshot` / `stateChanged` 的快照新增（轻量，不枚举窗口）：
```jsonc
"multiScreen": { "displayCount": 2, "mirrored": false }
```
`displayCount` 为逻辑屏数量。首页磁贴据此显示状态；多屏页本身用 `msGetDisplays`。

## 5. 版本

- v1（2026-12-04）：首版。
- v1.1（2026-12-04）：`msGetForeground` 改为 `kind: window | desktop`，顶层加 `hwnd / name / icon / displayId`，`source` 加 `zorder`；`WindowInfo` 加 `name`（FileDescription）；新增事件 `msForegroundChanged`。
