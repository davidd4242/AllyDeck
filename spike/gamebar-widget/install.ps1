<#
.SYNOPSIS
  安装 AllyDeck Spike 测试包（自签名 MSIX）。

.DESCRIPTION
  1. 把同目录下的 .cer 导入 LocalMachine\TrustedPeople（需要管理员权限）；
  2. 用 Add-AppxPackage 安装同目录下的 .msix，Dependencies\x64 里的框架包作为依赖一起装。

  用法（在“以管理员身份运行”的 Windows PowerShell 里）：
    powershell -ExecutionPolicy Bypass -File .\install.ps1
#>
[CmdletBinding()]
param(
    [string]$PackagePath,
    [string]$CertificatePath
)

$ErrorActionPreference = 'Stop'
$root = $PSScriptRoot

$principal = New-Object Security.Principal.WindowsPrincipal([Security.Principal.WindowsIdentity]::GetCurrent())
if (-not $principal.IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)) {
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
if (-not $CertificatePath) {
    $cer = Get-ChildItem -Path $root -Filter '*.cer' -File | Sort-Object LastWriteTime -Descending | Select-Object -First 1
    if (-not $cer) { throw "在 $root 里找不到 .cer 文件" }
    $CertificatePath = $cer.FullName
}

Write-Host "证书：$CertificatePath"
$imported = Import-Certificate -FilePath $CertificatePath -CertStoreLocation 'Cert:\LocalMachine\TrustedPeople'
Write-Host ("已导入证书 {0}（{1}）" -f $imported.Subject, $imported.Thumbprint) -ForegroundColor Green

$dependencies = @()
$depDir = Join-Path $root 'Dependencies\x64'
if (Test-Path $depDir) {
    $dependencies = @(Get-ChildItem -Path $depDir -File | Where-Object { $_.Extension -in '.appx', '.msix' } | ForEach-Object { $_.FullName })
}

Write-Host "安装包：$PackagePath"
if ($dependencies.Count -gt 0) {
    Write-Host ("依赖：`n  " + ($dependencies -join "`n  "))
    Add-AppxPackage -Path $PackagePath -DependencyPath $dependencies -ForceApplicationShutdown
} else {
    Add-AppxPackage -Path $PackagePath -ForceApplicationShutdown
}

$installed = Get-AppxPackage -Name 'AllyDeck.Spike'
if ($installed) {
    Write-Host ("安装完成：{0} {1}" -f $installed.PackageFullName, $installed.Version) -ForegroundColor Green
    Write-Host '按 Win+G（或 Xbox 键）打开 Game Bar，在“小组件”菜单里找 AllyDeck Spike。'
} else {
    Write-Warning 'Add-AppxPackage 没有报错，但查询不到 AllyDeck.Spike，请截图本窗口反馈。'
}
