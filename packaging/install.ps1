<#
.SYNOPSIS
  安装 / 升级 AllyDeck（自签名 MSIX）。非交互，需要管理员权限。

.DESCRIPTION
  1. 检查管理员权限（没有就直接失败退出，不弹任何提示框）；
  2. 把同目录下的 AllyDeck.cer 导入 LocalMachine\TrustedPeople（已导入则跳过）；
  3. 用 Add-AppxPackage 安装同目录下的 AllyDeck_*.msix，Dependencies\x64 里的框架包作为依赖一起装。
     已安装旧版本时直接覆盖升级（会结束正在运行的 AllyDeck，配置在 %LOCALAPPDATA%\AllyDeck，不受影响）。

  用法（在“终端(管理员)”里，cd 到解压目录）：
    powershell -NoProfile -ExecutionPolicy Bypass -File .\install.ps1
  可选：-RemoveSpike  同时卸载第 0 阶段的 AllyDeck Spike 测试包。

  退出码：0 成功；1 没有管理员权限；2 安装失败（详情见日志 %LOCALAPPDATA%\AllyDeck\logs\install.log）。
#>
[CmdletBinding()]
param(
    [string]$PackagePath,
    [string]$CertificatePath,
    [switch]$RemoveSpike,
    [string]$LogPath = (Join-Path $env:LOCALAPPDATA 'AllyDeck\logs\install.log')
)

$ErrorActionPreference = 'Stop'
$root = $PSScriptRoot
$utf8Bom = New-Object System.Text.UTF8Encoding($true)
$expectedPublisher = 'CN=AllyDeck Dev'

function Write-Log {
    param([string]$Message)
    $line = '{0} [install.ps1] {1}' -f (Get-Date -Format 'yyyy-MM-dd HH:mm:ss'), $Message
    Write-Host $Message
    try {
        $dir = Split-Path -Parent $LogPath
        if ($dir -and -not (Test-Path $dir)) { New-Item -ItemType Directory -Force -Path $dir | Out-Null }
        [System.IO.File]::AppendAllText($LogPath, $line + [Environment]::NewLine, $utf8Bom)
    } catch {
        # 日志失败不影响安装
    }
}

# ---- 1. 管理员权限检查（最先做） ----
$principal = New-Object Security.Principal.WindowsPrincipal([Security.Principal.WindowsIdentity]::GetCurrent())
if (-not $principal.IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)) {
    Write-Log '需要管理员权限：请在“终端(管理员)”中运行 powershell -NoProfile -ExecutionPolicy Bypass -File .\install.ps1'
    exit 1
}

try {
    if ($PSVersionTable.PSEdition -eq 'Core') {
        # PowerShell 7 里 Appx 模块要走 Windows PowerShell 兼容层
        Import-Module Appx -UseWindowsPowerShell -WarningAction SilentlyContinue
    }

    if (-not $PackagePath) {
        $pkg = Get-ChildItem -Path $root -Filter 'AllyDeck_*.msix' -File | Sort-Object LastWriteTime -Descending | Select-Object -First 1
        if (-not $pkg) { throw "在 $root 里找不到 AllyDeck_*.msix" }
        $PackagePath = $pkg.FullName
    }
    if (-not $CertificatePath) {
        $CertificatePath = Join-Path $root 'AllyDeck.cer'
    }
    if (-not (Test-Path $CertificatePath)) { throw "找不到证书 $CertificatePath" }

    # ---- 2. 证书：只接受 CN=AllyDeck Dev，已在 TrustedPeople 则跳过 ----
    $cert = New-Object System.Security.Cryptography.X509Certificates.X509Certificate2($CertificatePath)
    if ($cert.Subject -ne $expectedPublisher) {
        throw "证书 Subject 是 '$($cert.Subject)'，不是 '$expectedPublisher'，拒绝导入"
    }
    $existing = Get-ChildItem 'Cert:\LocalMachine\TrustedPeople' | Where-Object { $_.Thumbprint -eq $cert.Thumbprint }
    if ($existing) {
        Write-Log "证书已存在：$($cert.Subject) $($cert.Thumbprint)"
    } else {
        Import-Certificate -FilePath $CertificatePath -CertStoreLocation 'Cert:\LocalMachine\TrustedPeople' | Out-Null
        Write-Log "已导入证书：$($cert.Subject) $($cert.Thumbprint)"
    }

    # 包签名必须是这张证书
    $sig = Get-AuthenticodeSignature -FilePath $PackagePath
    if (-not $sig.SignerCertificate -or $sig.SignerCertificate.Thumbprint -ne $cert.Thumbprint) {
        throw "安装包签名证书与 AllyDeck.cer 不一致（签名状态：$($sig.Status)）"
    }

    # ---- 3. 可选：卸载 Spike 测试包 ----
    if ($RemoveSpike) {
        $spike = Get-AppxPackage -Name 'AllyDeck.Spike'
        if ($spike) {
            $spike | Remove-AppxPackage
            Write-Log "已卸载测试包：$($spike.PackageFullName)"
        }
    }

    # ---- 4. 安装 / 覆盖升级 ----
    $dependencies = @()
    $depDir = Join-Path $root 'Dependencies\x64'
    if (Test-Path $depDir) {
        $dependencies = @(Get-ChildItem -Path $depDir -File | Where-Object { $_.Extension -in '.appx', '.msix' } | ForEach-Object { $_.FullName })
    }

    Write-Log "安装包：$PackagePath"
    if ($dependencies.Count -gt 0) {
        Write-Log ('依赖：' + ($dependencies -join '; '))
        Add-AppxPackage -Path $PackagePath -DependencyPath $dependencies -ForceApplicationShutdown -ForceUpdateFromAnyVersion
    } else {
        Add-AppxPackage -Path $PackagePath -ForceApplicationShutdown -ForceUpdateFromAnyVersion
    }

    $installed = Get-AppxPackage -Name 'AllyDeck'
    if (-not $installed) { throw 'Add-AppxPackage 没有报错，但查询不到 AllyDeck。' }
    Write-Log ("安装完成：{0} {1}" -f $installed.PackageFullName, $installed.Version)
    Write-Log '按 Win+G（或 Xbox 键）打开 Game Bar，在“小组件”菜单里找到 AllyDeck。'
    exit 0
}
catch {
    Write-Log ('安装失败：' + $_.Exception.Message)
    if ($_.ScriptStackTrace) { Write-Log $_.ScriptStackTrace }
    exit 2
}
