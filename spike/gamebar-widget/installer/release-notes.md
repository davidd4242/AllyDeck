**AllyDeck 第 0 阶段验证包（预发布，仅用于测试）**：验证 Xbox Game Bar 小组件 + WebView2 + AppService + 全信任后台这条链路能否在 ROG Xbox Ally X 上跑通。

构建：`__VERSION__`，提交 `__SHA__`。

## 一键安装（推荐）

1. 在 Ally X 上下载 **`AllyDeck-Spike-Setup-x64.exe`**，双击运行。
2. Windows 会弹出 **SmartScreen“Windows 已保护你的电脑”**：这个 exe 没有代码签名，属于正常现象。点 **“更多信息” → “仍要运行”**。
3. 在 UAC 弹窗里点 **“是”**（安装需要管理员权限：要把测试证书导入“本地计算机 → 受信任的人”）。
4. 按向导点“安装”。完成后会提示：按 **Win+G** 或手柄上的 **Xbox 键** 打开 Game Bar，在 **小组件** 菜单里找到 **AllyDeck Spike**。
5. 如果安装失败，会弹出错误信息；详细日志在 `%LOCALAPPDATA%\AllyDeck\setup.log`。

卸载：设置 → 应用 → 已安装的应用 → **AllyDeck Spike** → 卸载（会同时移除 MSIX 包和测试证书）。

## 备用：手动安装

下载 `AllyDeck-Spike-x64-msix.zip`，解压后在**管理员** PowerShell 里执行：

```powershell
powershell -ExecutionPolicy Bypass -File .\install.ps1
```

## 要观察什么

Windows 模式和 Xbox 全屏体验（FSE）各做一遍：小组件是否出现在列表里、页面是否显示、点“Ping 后台”后的回复内容（显示器数量、explorer 是否运行等）、手柄能否操作。详见压缩包里的 README.md。

## 已知限制

- exe 和 msix 都是测试签名：exe 无签名（SmartScreen 会拦），msix 用每次构建临时生成的自签名证书。
- 每个构建的证书都不同；升级时直接运行新的安装程序即可。
- 只支持 x64、Windows 10 2004（19041）及以上。
