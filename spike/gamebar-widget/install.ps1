<#
.SYNOPSIS
  安装 AllyDeck Spike 测试包（自签名 MSIX）。

.DESCRIPTION
  1. 把同目录下的 .cer 导入 LocalMachine\TrustedPeople（需要管理员权限）；
  2. 用 Add-AppxPackage 安装同目录下的 .msix，Dependencies\x64 里的框架包作为依赖一起装。

  手动用法（在“以管理员身份运行”的 Windows PowerShell 里）：
    powershell -ExecutionPolicy Bypass -File .\install.ps1

  安装程序（AllyDeck-Spike-Setup-x64.exe）用非交互方式调用：
    install.ps1 -Unattended -SkipCertificateImport -LogPath <setup.log> -ErrorFile <error.txt>
  失败时退出码非 0，错误信息写进 ErrorFile（UTF-8 带 BOM）。
#>
[CmdletBinding()]
param(
    [string]$PackagePath,
    [string]$CertificatePath,
    # 非交互：不输出提示性文字，失败时只写日志和 ErrorFile 并返回非 0 退出码
    [switch]$Unattended,
    # 证书已经由调用方（安装程序里的 certutil）导入时跳过
    [switch]$SkipCertificateImport,
    [string]$LogPath = (Join-Path $env:LOCALAPPDATA 'AllyDeck\setup.log'),
    [string]$ErrorFile
)

$ErrorActionPreference = 'Stop'
$root = $PSScriptRoot
$utf8Bom = New-Object System.Text.UTF8Encoding($true)

function Write-Log {
    param([string]$Message, [string]$Color = 'Gray')
    $line = '{0} [install.ps1] {1}' -f (Get-Date -Format 'yyyy-MM-dd HH:mm:ss'), $Message
    try {
        $dir = Split-Path -Parent $LogPath
        if ($dir -and -not (Test-Path $dir)) { New-Item -ItemType Directory -Force -Path $dir | Out-Null }
        [System.IO.File]::AppendAllText($LogPath, $line + [Environment]::NewLine, $utf8Bom)
    } catch {
        # 日志失败不影响安装
    }
    if (-not $Unattended) { Write-Host $Message -ForegroundColor $Color }
}

try {
    $principal = New-Object Security.Principal.WindowsPrincipal([Security.Principal.WindowsIdentity]::GetCurrent())
    if (-not $principal.IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)) {
        if ($Unattended) { throw '需要管理员权限运行。' }
        Write-Host '需要管理员权限：导入证书到“本地计算机\受信任的人”必须提权。' -ForegroundColor Yellow
        Write-Host '请右键开始按钮 → “终端(管理员)”，cd 到本目录后执行：' -ForegroundColor Yellow
        Write-Host '  powershell -ExecutionPolicy Bypass -File .\install.ps1' -ForegroundColor Yellow
        exit 1
    }

    if ($PSVersionTable.PSEdition -eq 'Core') {
        # PowerShell 7 里 Appx 模块要走 Windows PowerShell 兼容层
        Import-Module Appx -UseWindowsPowerShell -WarningAction SilentlyContinue
    }

    if (-not $PackagePath) {
        $pkg = Get-ChildItem -Path $root -Filter '*.msix' -File | Sort-Object LastWriteTime -Descending | Select-Object -First 1
        if (-not $pkg) { throw "在 $root 里找不到 .msix 文件" }
        $PackagePath = $pkg.FullName
    }

    if (-not $SkipCertificateImport) {
        if (-not $CertificatePath) {
            $cer = Get-ChildItem -Path $root -Filter '*.cer' -File | Sort-Object LastWriteTime -Descending | Select-Object -First 1
            if (-not $cer) { throw "在 $root 里找不到 .cer 文件" }
            $CertificatePath = $cer.FullName
        }
        Write-Log "证书：$CertificatePath"
        $imported = Import-Certificate -FilePath $CertificatePath -CertStoreLocation 'Cert:\LocalMachine\TrustedPeople'
        Write-Log ("已导入证书 {0}（{1}）" -f $imported.Subject, $imported.Thumbprint) 'Green'
    }

    $dependencies = @()
    $depDir = Join-Path $root 'Dependencies\x64'
    if (Test-Path $depDir) {
        $dependencies = @(Get-ChildItem -Path $depDir -File | Where-Object { $_.Extension -in '.appx', '.msix' } | ForEach-Object { $_.FullName })
    }

    Write-Log "安装包：$PackagePath"
    if ($dependencies.Count -gt 0) {
        Write-Log ("依赖：" + ($dependencies -join '; '))
        Add-AppxPackage -Path $PackagePath -DependencyPath $dependencies -ForceApplicationShutdown
    } else {
        Add-AppxPackage -Path $PackagePath -ForceApplicationShutdown
    }

    $installed = Get-AppxPackage -Name 'AllyDeck.Spike'
    if (-not $installed) {
        throw 'Add-AppxPackage 没有报错，但查询不到 AllyDeck.Spike。'
    }
    Write-Log ("安装完成：{0} {1}" -f $installed.PackageFullName, $installed.Version) 'Green'
    if (-not $Unattended) {
        Write-Host '按 Win+G（或 Xbox 键）打开 Game Bar，在“小组件”菜单里找 AllyDeck Spike。'
    }
    exit 0
}
catch {
    $message = $_.Exception.Message
    Write-Log ("安装失败：" + $message) 'Red'
    if ($_.ScriptStackTrace) { Write-Log $_.ScriptStackTrace }
    if ($ErrorFile) {
        try { [System.IO.File]::WriteAllText($ErrorFile, $message, $utf8Bom) } catch { }
    }
    exit 2
}
