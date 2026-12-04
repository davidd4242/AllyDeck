AllyDeck __VERSION__（alpha 预发布，提交 __SHA__）

这是 AllyDeck 第 2 阶段的测试包：HaloDeck 的快捷面板（QAM）现在可以从 **Xbox Game Bar 小组件**里打开，Windows 桌面模式和 Xbox 全屏体验（FSE）都能用。

## 本版变化：功耗与风扇默认交给 Armoury Crate

- 新增开关 **“由 AllyDeck 管理功耗与风扇”**（设置 → 外观与系统；小组件里在“控制”页），**默认关闭**。
- 关闭时：AllyDeck 不调节 TDP（滑条、档位、插拔电自动切换、单游戏瓦数、稳态功耗锁、唤醒后自动锁回）和风扇（自动静音、手动定速、温控曲线），稳帧省电和 CPU 限频也停用；这些位置显示“功耗与风扇由 Armoury Crate 管理”和“在设置中开启”。请在 **Armoury Crate** 里设置功耗模式和风扇。
- 打开时（会弹一次确认）：恢复 HaloDeck 原有的全部功耗与风扇功能，继续使用以前保存的设置。注意它可能和 Armoury Crate 互相覆盖。
- 切换立即生效，不用重启；从开到关时不会把已经写入的数值改回去。
- APU 功耗、温度、风扇转速等**读数始终正常显示**；开关关闭时，浮窗里的“目标功耗”显示从 SMU 读回的实际上限（即 Armoury Crate 当前的设定）。
- **全新安装默认开机自启**（第一次运行就注册）；以前保存过设置的，沿用原来的开关。

## 附件

| 文件 | 用途 |
|---|---|
| `AllyDeck___VERSION___x64.msix` | 安装包（固定证书 `CN=AllyDeck Dev` 签名） |
| `AllyDeck.cer` | 签名证书公开部分，**只需导入一次** |
| `Dependencies-x64.zip` | 小组件依赖的框架包（VCLibs / UI.Xaml / .NET Native 等），首次安装需要 |
| `install.ps1` | 非交互安装脚本（需要管理员权限） |
| `AllyDeck-__VERSION__-x64.zip` | 以上全部文件打包，解压后直接运行 `install.ps1` |

## 首次安装（只做一次）

1. 下载 `AllyDeck-__VERSION__-x64.zip` 并解压。
2. 导入证书：双击 `AllyDeck.cer` → 安装证书 → **本地计算机** → 将所有的证书都放入下列存储 → **受信任的人** → 完成。
3. 安装：在解压目录里右键 → 在终端中打开（需要“终端(管理员)”），执行：
   ```
   powershell -NoProfile -ExecutionPolicy Bypass -File .\install.ps1
   ```
   脚本会检查证书（已导入就跳过），连同依赖包一起安装。

## 以后更新

证书导入过一次后，**直接双击新的 `.msix` 覆盖安装即可**（依赖包已装过，不需要再装）。配置保存在 `%LOCALAPPDATA%\AllyDeck`，覆盖安装不会丢。
MSIX 版不支持应用内“一键更新”，设置页的更新按钮会打开本 Release 页面。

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
