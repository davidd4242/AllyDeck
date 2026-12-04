<#
.SYNOPSIS
  安装 / 覆盖升级 AllyDeck（自签名 MSIX）。非交互，需要管理员权限。

.DESCRIPTION
  1. 检查管理员权限（没有就直接失败退出，不弹任何提示框）；
  2. 证书：LocalMachine\TrustedPeople 里没有指纹 F388AEC46C551E952C035713686D6A841455DDA5 的证书就导入同目录的 AllyDeck.cer；
  3. 依赖：Dependencies\x64 里的框架包逐个检查，已安装同版本或更高版本的跳过，缺的才装；
  4. 如果硬件服务 HaloDeckHardwareSvc 指向旧版本的包目录，先停掉它；
  5. Add-AppxPackage -ForceApplicationShutdown -ForceUpdateFromAnyVersion 覆盖安装（会结束正在运行的 AllyDeck，
     配置在 %LOCALAPPDATA%\AllyDeck，不受影响）；
  6. 把硬件服务的路径改到新版本的包目录，原来在运行就重新启动。

  用法（在“终端(管理员)”里，cd 到解压目录）：
    powershell -NoProfile -ExecutionPolicy Bypass -File .\install.ps1
  可选参数：
    -RemoveSpike           同时卸载第 0 阶段的 AllyDeck Spike 测试包
    -Unattended            给安装程序（AllyDeck-Setup-*.exe）用：不向控制台输出
    -ErrorFile <path>      失败时把一行错误信息写到这个文件（安装程序据此弹出错误对话框）
    -LogPath <path>        日志位置，默认 %LOCALAPPDATA%\AllyDeck\logs\install.log

  退出码：0 成功；1 没有管理员权限；2 安装失败。
#>
[CmdletBinding()]
param(
    [string]$PackagePath,
    [string]$CertificatePath,
    [switch]$RemoveSpike,
    [switch]$Unattended,
    [string]$ErrorFile,
    [string]$LogPath = (Join-Path $env:LOCALAPPDATA 'AllyDeck\logs\install.log')
)

$ErrorActionPreference = 'Stop'
$ProgressPreference = 'SilentlyContinue'
$root = $PSScriptRoot
$utf8Bom = New-Object System.Text.UTF8Encoding($true)
$expectedPublisher = 'CN=AllyDeck Dev'
$expectedThumbprint = 'F388AEC46C551E952C035713686D6A841455DDA5'
$hardwareServiceName = 'HaloDeckHardwareSvc'

function Write-Log {
    param([string]$Message)
    $line = '{0} [install.ps1] {1}' -f (Get-Date -Format 'yyyy-MM-dd HH:mm:ss'), $Message
    if (-not $Unattended) { Write-Host $Message }
    try {
        $dir = Split-Path -Parent $LogPath
        if ($dir -and -not (Test-Path $dir)) { New-Item -ItemType Directory -Force -Path $dir | Out-Null }
        [System.IO.File]::AppendAllText($LogPath, $line + [Environment]::NewLine, $utf8Bom)
    } catch {
        # 日志失败不影响安装
    }
}

function Write-ErrorFile {
    param([string]$Message)
    if (-not $ErrorFile) { return }
    try {
        [System.IO.File]::WriteAllText($ErrorFile, $Message, $utf8Bom)
    } catch {
    }
}

function Get-AppxIdentity {
    # 读取 .appx / .msix 里 AppxManifest.xml 的 Identity（不解压到磁盘）
    param([string]$Path)
    Add-Type -AssemblyName System.IO.Compression.FileSystem
    $zip = [System.IO.Compression.ZipFile]::OpenRead($Path)
    try {
        $entry = $zip.Entries | Where-Object { $_.FullName -ieq 'AppxManifest.xml' } | Select-Object -First 1
        if (-not $entry) { throw "$Path 里没有 AppxManifest.xml" }
        $reader = New-Object System.IO.StreamReader($entry.Open())
        try { [xml]$manifest = $reader.ReadToEnd() } finally { $reader.Dispose() }
        $id = $manifest.Package.Identity
        $arch = if ($id.ProcessorArchitecture) { [string]$id.ProcessorArchitecture } else { 'neutral' }
        return [pscustomobject]@{ Name = [string]$id.Name; Version = [version]$id.Version; Architecture = $arch }
    } finally {
        $zip.Dispose()
    }
}

function Test-DependencySatisfied {
    param($Identity)
    $installed = @(Get-AppxPackage -Name $Identity.Name -ErrorAction SilentlyContinue |
        Where-Object { $_.Architecture.ToString() -ieq $Identity.Architecture })
    foreach ($pkg in $installed) {
        if ([version]$pkg.Version -ge $Identity.Version) { return $pkg }
    }
    return $null
}

function Get-HardwareService {
    Get-CimInstance -ClassName Win32_Service -Filter "Name='$hardwareServiceName'" -ErrorAction SilentlyContinue
}

# ---- 1. 管理员权限检查（最先做） ----
$principal = New-Object Security.Principal.WindowsPrincipal([Security.Principal.WindowsIdentity]::GetCurrent())
if (-not $principal.IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)) {
    $msg = '需要管理员权限：请在“终端(管理员)”中运行 powershell -NoProfile -ExecutionPolicy Bypass -File .\install.ps1'
    Write-Log $msg
    Write-ErrorFile $msg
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
    Write-Log "开始安装：$PackagePath"

    # ---- 2. 证书：只接受固定的 CN=AllyDeck Dev 证书，已在 TrustedPeople 则跳过 ----
    $cert = New-Object System.Security.Cryptography.X509Certificates.X509Certificate2($CertificatePath)
    if ($cert.Subject -ne $expectedPublisher -or $cert.Thumbprint -ne $expectedThumbprint) {
        throw "证书 '$($cert.Subject)' ($($cert.Thumbprint)) 不是 AllyDeck 的固定证书，拒绝导入"
    }
    $existing = Get-ChildItem 'Cert:\LocalMachine\TrustedPeople' | Where-Object { $_.Thumbprint -eq $expectedThumbprint }
    if ($existing) {
        Write-Log "证书已存在：$($cert.Subject) $expectedThumbprint"
    } else {
        Import-Certificate -FilePath $CertificatePath -CertStoreLocation 'Cert:\LocalMachine\TrustedPeople' | Out-Null
        Write-Log "已导入证书：$($cert.Subject) $expectedThumbprint"
    }

    # 包签名必须是这张证书
    $sig = Get-AuthenticodeSignature -FilePath $PackagePath
    if (-not $sig.SignerCertificate -or $sig.SignerCertificate.Thumbprint -ne $expectedThumbprint) {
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

    # ---- 4. 依赖：只装缺少的（已安装同版本或更高版本的跳过） ----
    $depDir = Join-Path $root 'Dependencies\x64'
    if (Test-Path $depDir) {
        foreach ($dep in Get-ChildItem -Path $depDir -File | Where-Object { $_.Extension -in '.appx', '.msix' }) {
            $identity = Get-AppxIdentity -Path $dep.FullName
            $have = Test-DependencySatisfied -Identity $identity
            if ($have) {
                Write-Log ("依赖已满足：{0} {1} {2}（已安装 {3}）" -f $identity.Name, $identity.Architecture, $identity.Version, $have.Version)
                continue
            }
            Write-Log ("安装依赖：{0} {1} {2}" -f $identity.Name, $identity.Architecture, $identity.Version)
            Add-AppxPackage -Path $dep.FullName -ForceApplicationShutdown
        }
    } else {
        Write-Log "没有找到依赖目录 $depDir，跳过依赖检查"
    }

    # ---- 5. 停掉指向旧包目录的硬件服务和残留进程 ----
    # 硬件服务（SYSTEM）由 SCM 直接启动，不在包上下文里，ForceApplicationShutdown 管不到它
    $svc = Get-HardwareService
    $serviceWasRunning = $false
    $serviceInPackage = $svc -and ($svc.PathName -match '\\WindowsApps\\AllyDeck_')
    if ($serviceInPackage) {
        $serviceWasRunning = $svc.State -eq 'Running'
        if ($serviceWasRunning) {
            Write-Log "停止硬件服务 $hardwareServiceName（$($svc.PathName)）"
            Stop-Service -Name $hardwareServiceName -Force -ErrorAction SilentlyContinue
        }
    }
    $stale = @(Get-Process -Name 'HaloDeck' -ErrorAction SilentlyContinue | Where-Object {
        try { $_.Path -match '\\WindowsApps\\AllyDeck_' } catch { $false }
    })
    foreach ($p in $stale) {
        Write-Log "结束正在运行的 AllyDeck 进程 PID $($p.Id)"
        try { $p | Stop-Process -Force -ErrorAction Stop } catch { Write-Log "结束进程失败（交给 ForceApplicationShutdown）：$($_.Exception.Message)" }
    }

    # ---- 6. 安装 / 覆盖升级 ----
    Add-AppxPackage -Path $PackagePath -ForceApplicationShutdown -ForceUpdateFromAnyVersion

    $installed = Get-AppxPackage -Name 'AllyDeck'
    if (-not $installed) { throw 'Add-AppxPackage 没有报错，但查询不到 AllyDeck。' }
    Write-Log ("安装完成：{0} {1}" -f $installed.PackageFullName, $installed.Version)

    # ---- 7. 硬件服务改指向新版本的包目录 ----
    if ($serviceInPackage) {
        $newExe = Join-Path $installed.InstallLocation 'HaloDeck\HaloDeck.exe'
        if (Test-Path $newExe) {
            $svc = Get-HardwareService
            $result = Invoke-CimMethod -InputObject $svc -MethodName Change -Arguments @{ PathName = ('"{0}" --hw-service' -f $newExe) }
            Write-Log "硬件服务路径更新为 $newExe（返回值 $($result.ReturnValue)）"
            if ($serviceWasRunning) {
                try {
                    Start-Service -Name $hardwareServiceName
                    Write-Log '硬件服务已重新启动'
                } catch {
                    Write-Log "硬件服务启动失败（可在 AllyDeck 里重新启用）：$($_.Exception.Message)"
                }
            }
        } else {
            Write-Log "新包里找不到 $newExe，硬件服务保持原样"
        }
    }

    Write-Log '按 Win+G（或 Xbox 键）打开 Game Bar，在“小组件”菜单里找到 AllyDeck。'
    exit 0
}
catch {
    $msg = $_.Exception.Message
    Write-Log ('安装失败：' + $msg)
    if ($_.ScriptStackTrace) { Write-Log $_.ScriptStackTrace }
    Write-ErrorFile $msg
    exit 2
}
