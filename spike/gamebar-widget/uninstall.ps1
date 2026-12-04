<#
.SYNOPSIS
  卸载 AllyDeck Spike：移除 MSIX 包，并删除 LocalMachine\TrustedPeople 里 Subject 为 CN=AllyDeck Spike Dev 的证书。
  需要管理员权限（删除本地计算机证书）。安装程序的卸载步骤会以非交互方式调用它。
#>
[CmdletBinding()]
param(
    [string]$LogPath = (Join-Path $env:LOCALAPPDATA 'AllyDeck\setup.log')
)

$ErrorActionPreference = 'Continue'
$utf8Bom = New-Object System.Text.UTF8Encoding($true)

function Write-Log {
    param([string]$Message)
    $line = '{0} [uninstall.ps1] {1}' -f (Get-Date -Format 'yyyy-MM-dd HH:mm:ss'), $Message
    try {
        $dir = Split-Path -Parent $LogPath
        if ($dir -and -not (Test-Path $dir)) { New-Item -ItemType Directory -Force -Path $dir | Out-Null }
        [System.IO.File]::AppendAllText($LogPath, $line + [Environment]::NewLine, $utf8Bom)
    } catch { }
    Write-Host $Message
}

$exitCode = 0

try {
    $packages = @(Get-AppxPackage -Name 'AllyDeck.Spike')
    if ($packages.Count -eq 0) {
        Write-Log '没有找到已安装的 AllyDeck.Spike 包。'
    }
    foreach ($p in $packages) {
        Write-Log "移除包：$($p.PackageFullName)"
        Remove-AppxPackage -Package $p.PackageFullName -ErrorAction Stop
    }
} catch {
    Write-Log ("移除包失败：" + $_.Exception.Message)
    $exitCode = 1
}

try {
    $certs = @(Get-ChildItem 'Cert:\LocalMachine\TrustedPeople' | Where-Object { $_.Subject -eq 'CN=AllyDeck Spike Dev' })
    foreach ($c in $certs) {
        Write-Log "删除证书：$($c.Subject) $($c.Thumbprint)"
        Remove-Item -Path $c.PSPath -ErrorAction Stop
    }
} catch {
    Write-Log ("删除证书失败：" + $_.Exception.Message)
    $exitCode = 1
}

exit $exitCode
