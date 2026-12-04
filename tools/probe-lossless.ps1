# AllyDeck - Lossless Scaling 探测脚本（只读，除可选的快捷键测试外不改任何东西）
# 用法：powershell -ExecutionPolicy Bypass -File .\probe-lossless.ps1
$ErrorActionPreference = 'Continue'
$report = New-Object System.Collections.Generic.List[string]
function Out-Line([string]$s) { $report.Add($s); Write-Host $s }
function Redact([string]$s) {
    if ([string]::IsNullOrEmpty($s)) { return $s }
    $s = $s -replace [regex]::Escape($env:USERPROFILE), '%USERPROFILE%'
    return ($s -replace [regex]::Escape($env:USERNAME), '<user>')
}

Add-Type @"
using System;
using System.Text;
using System.Collections.Generic;
using System.Runtime.InteropServices;
public static class LsWin {
    public delegate bool EnumProc(IntPtr h, IntPtr p);
    [DllImport("user32.dll")] public static extern bool EnumWindows(EnumProc f, IntPtr p);
    [DllImport("user32.dll")] public static extern uint GetWindowThreadProcessId(IntPtr h, out uint pid);
    [DllImport("user32.dll")] public static extern bool IsWindowVisible(IntPtr h);
    [DllImport("user32.dll", CharSet=CharSet.Unicode)] public static extern int GetClassName(IntPtr h, StringBuilder s, int n);
    [DllImport("user32.dll", CharSet=CharSet.Unicode)] public static extern int GetWindowText(IntPtr h, StringBuilder s, int n);
    [DllImport("user32.dll")] public static extern bool SetForegroundWindow(IntPtr h);
    [DllImport("user32.dll")] public static extern void keybd_event(byte vk, byte scan, uint flags, UIntPtr extra);
    public static List<string> Windows(uint pid) {
        var list = new List<string>();
        EnumWindows((h, p) => {
            uint wp; GetWindowThreadProcessId(h, out wp);
            if (wp == pid) {
                var c = new StringBuilder(256); GetClassName(h, c, 256);
                var t = new StringBuilder(256); GetWindowText(h, t, 256);
                list.Add((IsWindowVisible(h) ? "visible " : "hidden  ") + c + " | " + t);
            }
            return true;
        }, IntPtr.Zero);
        return list;
    }
    public static void CtrlAltKey(byte vk) {
        keybd_event(0x11, 0, 0, UIntPtr.Zero); keybd_event(0x12, 0, 0, UIntPtr.Zero);
        keybd_event(vk, 0, 0, UIntPtr.Zero); keybd_event(vk, 0, 2, UIntPtr.Zero);
        keybd_event(0x12, 0, 2, UIntPtr.Zero); keybd_event(0x11, 0, 2, UIntPtr.Zero);
    }
}
"@

Out-Line "== AllyDeck · Lossless Scaling 探测 =="
Out-Line ("时间: " + (Get-Date -Format s) + "   系统: " + [Environment]::OSVersion.VersionString)

# 1. 安装位置
Out-Line ""
Out-Line "[1] 安装"
$steamPath = (Get-ItemProperty 'HKCU:\Software\Valve\Steam' -ErrorAction SilentlyContinue).SteamPath
$lsDir = $null
if ($steamPath) {
    $libs = @($steamPath)
    $vdf = Join-Path $steamPath 'steamapps\libraryfolders.vdf'
    if (Test-Path $vdf) {
        foreach ($line in Get-Content $vdf) {
            if ($line -match '"path"\s+"(.+)"') { $libs += ($Matches[1] -replace '\\\\', '\') }
        }
    }
    foreach ($lib in ($libs | Select-Object -Unique)) {
        $acf = Join-Path $lib 'steamapps\appmanifest_993090.acf'
        if (Test-Path $acf) {
            $acfText = Get-Content $acf -Raw
            $inst = if ($acfText -match '"installdir"\s+"(.+?)"') { $Matches[1] } else { 'Lossless Scaling' }
            $build = if ($acfText -match '"buildid"\s+"(\d+)"') { $Matches[1] } else { '?' }
            $lsDir = Join-Path $lib "steamapps\common\$inst"
            Out-Line ("Steam 库: " + (Redact $lib) + "   buildid: " + $build)
        }
    }
} else { Out-Line "未找到 Steam 注册表项" }
if ($lsDir -and (Test-Path $lsDir)) {
    Out-Line ("安装目录: " + (Redact $lsDir))
    Get-ChildItem $lsDir -Filter '*.exe' -ErrorAction SilentlyContinue | ForEach-Object {
        Out-Line ("  exe: " + $_.Name + "  版本 " + $_.VersionInfo.FileVersion)
    }
} else { Out-Line "没找到 Lossless Scaling 安装 (appid 993090)" }

# 2. 设置文件结构
Out-Line ""
Out-Line "[2] Settings.xml"
$settings = Join-Path $env:LOCALAPPDATA 'Lossless Scaling\Settings.xml'
if (Test-Path $settings) {
    $fi = Get-Item $settings
    Out-Line ("路径: %LOCALAPPDATA%\Lossless Scaling\Settings.xml   大小 " + $fi.Length + " 字节   修改 " + $fi.LastWriteTime.ToString('s'))
    try {
        [xml]$x = Get-Content $settings -Raw -Encoding UTF8
        function Walk($node, [int]$depth) {
            if ($depth -gt 5) { return }
            $seen = @{}
            foreach ($c in $node.ChildNodes) {
                if ($c.NodeType -ne 'Element') { continue }
                if ($seen.ContainsKey($c.Name)) { $seen[$c.Name]++; continue }
                $seen[$c.Name] = 1
                $pad = '  ' * $depth
                $hasKids = @($c.ChildNodes | Where-Object { $_.NodeType -eq 'Element' }).Count -gt 0
                if ($hasKids) { Out-Line ($pad + '<' + $c.Name + '>'); Walk $c ($depth + 1) }
                else {
                    $v = Redact $c.InnerText
                    if ($v.Length -gt 60) { $v = $v.Substring(0, 60) + '…' }
                    Out-Line ($pad + $c.Name + ' = ' + $v)
                }
            }
            foreach ($k in $seen.Keys) { if ($seen[$k] -gt 1) { Out-Line (('  ' * $depth) + "($k 共 " + $seen[$k] + " 个，只列出第一个)") } }
        }
        Out-Line ('根元素: <' + $x.DocumentElement.Name + '>')
        Walk $x.DocumentElement 1
    } catch { Out-Line ("解析失败: " + $_.Exception.Message) }
} else { Out-Line "没有 Settings.xml（还没运行过 Lossless Scaling？）" }

# 3. 运行状态
Out-Line ""
Out-Line "[3] 进程"
$procs = @(Get-Process | Where-Object { $_.ProcessName -like 'Lossless*' })
if ($procs.Count -eq 0) { Out-Line "Lossless Scaling 未运行" }
foreach ($p in $procs) {
    $elev = '否'
    try { $null = $p.Path; if (-not $p.Path) { $elev = '可能是（读不到路径）' } } catch { $elev = '可能是（访问被拒绝）' }
    Out-Line ("PID " + $p.Id + "  " + $p.ProcessName + "  以管理员运行: " + $elev)
    foreach ($w in [LsWin]::Windows([uint32]$p.Id)) { Out-Line ("  窗口 " + $w) }
}

# 4. 快捷键测试（可选）
Out-Line ""
Out-Line "[4] 快捷键测试"
if ($procs.Count -gt 0) {
    $ans = Read-Host "要测试 Ctrl+Alt+S 能否让 Lossless Scaling 开始缩放吗？会打开一个记事本窗口 (y/n)"
    if ($ans -eq 'y') {
        $pid0 = [uint32]$procs[0].Id
        $before = [LsWin]::Windows($pid0)
        $np = Start-Process notepad -PassThru
        Start-Sleep -Seconds 2
        $np.Refresh()
        [void][LsWin]::SetForegroundWindow($np.MainWindowHandle)
        Start-Sleep -Milliseconds 500
        [LsWin]::CtrlAltKey(0x53)
        Start-Sleep -Seconds 3
        $after = [LsWin]::Windows($pid0)
        Out-Line ("按键前窗口数 " + $before.Count + "，按键后 " + $after.Count)
        foreach ($w in ($after | Where-Object { $before -notcontains $_ })) { Out-Line ("  新增/变化 " + $w) }
        $seen = Read-Host "记事本是不是被 Lossless Scaling 放大/接管了？(y/n)"
        Out-Line ("用户确认缩放生效: " + $seen)
        [LsWin]::CtrlAltKey(0x53)
        Start-Sleep -Seconds 1
        Stop-Process -Id $np.Id -ErrorAction SilentlyContinue
    } else { Out-Line "跳过" }
} else { Out-Line "跳过（Lossless Scaling 未运行；先打开它再跑一次可以测这一项）" }

$out = Join-Path ([Environment]::GetFolderPath('Desktop')) 'AllyDeck-lossless-probe.txt'
$report | Set-Content -Path $out -Encoding UTF8
Write-Host ""
Write-Host "报告已保存到: $out" -ForegroundColor Green
