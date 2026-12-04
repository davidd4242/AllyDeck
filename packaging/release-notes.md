AllyDeck __VERSION__（alpha 预发布，提交 __SHA__）

这是 AllyDeck 第 2 阶段的测试包：HaloDeck 的快捷面板（QAM）现在可以从 **Xbox Game Bar 小组件**里打开，Windows 桌面模式和 Xbox 全屏体验（FSE）都能用。

## 本版修复：小组件里可以用手柄操作了

- 在 Game Bar 小组件里，**方向键 / 左摇杆**移动焦点（按住连续移动），**A** 确认，**B** 返回 / 关闭弹窗，**LB / RB** 切换页签。
- 只在 Game Bar 打开、焦点在 AllyDeck 小组件上时生效；Game Bar 收起或焦点回到游戏后不会响应，也不会和 AllyDeck 自己的快捷面板重复移动。
- Xbox 键、菜单键、视图键仍然交给 Game Bar（打开 / 关闭 Game Bar、切换小组件不受影响）。

## 本版变化：功耗与风扇默认交给 Armoury Crate

- 新增开关 **“由 AllyDeck 管理功耗与风扇”**（设置 → 外观与系统；小组件里在“控制”页），**默认关闭**。
- 关闭时：AllyDeck 不调节 TDP（滑条、档位、插拔电自动切换、单游戏瓦数、稳态功耗锁、唤醒后自动锁回）和风扇（自动静音、手动定速、温控曲线），稳帧省电和 CPU 限频也停用；这些位置显示“功耗与风扇由 Armoury Crate 管理”和“在设置中开启”。请在 **Armoury Crate** 里设置功耗模式和风扇。
- 打开时（会弹一次确认）：恢复 HaloDeck 原有的全部功耗与风扇功能，继续使用以前保存的设置。注意它可能和 Armoury Crate 互相覆盖。
- 切换立即生效，不用重启；从开到关时不会把已经写入的数值改回去。
- APU 功耗、温度、风扇转速等**读数始终正常显示**；开关关闭时，浮窗里的“目标功耗”显示从 SMU 读回的实际上限（即 Armoury Crate 当前的设定）。
- **全新安装默认开机自启**（第一次运行就注册）；以前保存过设置的，沿用原来的开关。

## 安装方式（按推荐顺序）

> **关于智能应用控制（Smart App Control）**：Ally X 出厂开着它。它只认微软信任的签名，AllyDeck 用的是自签名证书，所以**未被系统信任的 exe 会被直接拦截，而且没有“仍要运行”的选项**。MSIX / .appinstaller 走的是系统自带的“应用安装程序”，只要导入过一次 `AllyDeck.cer` 就能正常安装，不受这个限制。

### ① 推荐：.appinstaller（以后自动检查更新）

1. **只做一次**：下载 `AllyDeck.cer`，双击 → 安装证书 → **本地计算机** → 将所有的证书都放入下列存储 → **受信任的人** → 完成。
2. 下载 `AllyDeck.appinstaller`，**双击这个文件**，在“应用安装程序”里点“安装”（或“更新”）。依赖包会自动下载。
3. 以后每次打开 AllyDeck 都会到固定地址检查新版本，有新版时会提示更新（不会阻止你先用旧版）。

注意：要下载文件后双击打开。浏览器里的 `ms-appinstaller:` 链接 Windows 默认是禁用的，这里不提供。

### ② 双击 `AllyDeck-Setup-__VERSION__-x64.exe`

一键安装：自动导入证书（已导入就跳过）→ 补装缺少的依赖包 → 覆盖安装 AllyDeck（会先关掉正在运行的 AllyDeck，设置不会丢）。需要管理员权限（会弹 UAC）。失败时会弹出错误信息，日志在 `%LOCALAPPDATA%\AllyDeck\setup.log`。
它不会在“已安装的应用”里留下单独的安装程序条目，卸载 AllyDeck 本身即可。

**如果智能应用控制拦截了这个 exe，请改用 ①。**

### ③ 手动：.msix 或 install.ps1

- 导入过证书后，直接双击 `AllyDeck___VERSION___x64.msix` 覆盖安装；首次安装还需要先装 `Dependencies-x64.zip` 里的依赖包。
- 或者下载 `AllyDeck-__VERSION__-x64.zip` 解压，在“终端(管理员)”里执行：
  ```
  powershell -NoProfile -ExecutionPolicy Bypass -File .\install.ps1
  ```

## 附件

| 文件 | 用途 |
|---|---|
| `AllyDeck.appinstaller` | 应用安装程序描述文件（方式 ①），始终从固定地址检查更新 |
| `AllyDeck-Setup-__VERSION__-x64.exe` | 一键安装程序（方式 ②），固定证书签名 |
| `AllyDeck___VERSION___x64.msix` | 应用包（固定证书 `CN=AllyDeck Dev` 签名） |
| `AllyDeck.cer` | 签名证书公开部分，**只需导入一次** |
| `Microsoft.*.appx` | 依赖的框架包（VCLibs / UI.Xaml / .NET Native），.appinstaller 直接引用它们 |
| `Dependencies-x64.zip` | 同上依赖包的打包 |
| `install.ps1` | 非交互安装脚本（需要管理员权限） |
| `AllyDeck-__VERSION__-x64.zip` | msix + 证书 + 依赖 + install.ps1 的合集 |

配置保存在 `%LOCALAPPDATA%\AllyDeck`，覆盖安装不会丢。MSIX 版不支持应用内“一键更新”，设置页的更新按钮会打开 Release 页面。

## 使用

- 按 Xbox 键（或 Win+G）打开 Game Bar → 小组件菜单 → **AllyDeck**，可以固定（钉住）。
- 第一次打开小组件时会自动在后台启动 AllyDeck 引擎；如果设置了“以管理员身份运行”，会出现一次 UAC 确认。
- 开始菜单里的 **AllyDeck** 打开主控台大窗口。

## 卸载第 0 阶段的 AllyDeck Spike 测试包

AllyDeck Spike 和正式版可以共存，但建议卸载：

- 设置 → 应用 → 已安装的应用 → **AllyDeck Spike** → 卸载；或者在 PowerShell 里执行：
  ```
  Get-AppxPackage AllyDeck.Spike | Remove-AppxPackage
  ```
- （可选）删除 Spike 的旧证书（管理员 PowerShell）：
  ```
  Get-ChildItem Cert:\LocalMachine\TrustedPeople | Where-Object Subject -eq 'CN=AllyDeck Spike Dev' | Remove-Item
  ```
- 也可以在安装时直接加 `-RemoveSpike`：`powershell -NoProfile -ExecutionPolicy Bypass -File .\install.ps1 -RemoveSpike`

## 已知限制

- 插件页面暂时不能在小组件里显示，会提示“请在主控台中打开”。
- 游戏封面等来自 Steam 本地缓存的图片在小组件里可能显示不出来。
