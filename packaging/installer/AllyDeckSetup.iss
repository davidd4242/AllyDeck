; AllyDeck 一键安装程序（Inno Setup 6）
;
; 由 CI 调用：
;   ISCC.exe /DAppVersion=0.7.0.N /DPayloadDir=<stage 目录> /O<输出目录> AllyDeckSetup.iss
; PayloadDir 里需要有：AllyDeck_<版本>_x64.msix、AllyDeck.cer、install.ps1、Dependencies\x64\*
;
; 只是 MSIX 的“外壳”：文件解到临时目录，调用 install.ps1 -Unattended（导入证书 → 补依赖 → Add-AppxPackage 覆盖安装），
; 结束后临时目录自动删除。Inno 本身不留卸载项（Uninstallable=no），卸载走系统“设置 → 应用 → 已安装的应用 → AllyDeck”。

#ifndef AppVersion
  #define AppVersion "0.7.0.0"
#endif
#ifndef PayloadDir
  #define PayloadDir "..\..\payload"
#endif

#define PowerShellExe "{sys}\WindowsPowerShell\v1.0\powershell.exe"

[Setup]
AppId={{8B0D9F1E-6C2A-4F57-9C5E-6A1D2E7B4C31}
AppName=AllyDeck
AppVersion={#AppVersion}
AppVerName=AllyDeck {#AppVersion}
AppPublisher=AllyDeck
AppPublisherURL=https://github.com/davidd4242/AllyDeck
CreateAppDir=no
Uninstallable=no
DisableProgramGroupPage=yes
DisableReadyPage=no
PrivilegesRequired=admin
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
MinVersion=10.0.19041
OutputBaseFilename=AllyDeck-Setup-{#AppVersion}-x64
Compression=lzma2
SolidCompression=yes
WizardStyle=modern
SetupLogging=yes
VersionInfoVersion={#AppVersion}
VersionInfoProductName=AllyDeck
VersionInfoDescription=AllyDeck Setup

[Languages]
; 简体中文语言文件由 CI 从 Inno Setup 自带或官方仓库 Files/Languages 目录取到本目录；拿不到就用英文界面
#if FileExists(AddBackslash(SourcePath) + "ChineseSimplified.isl")
Name: "zh"; MessagesFile: "ChineseSimplified.isl"
#else
Name: "en"; MessagesFile: "compiler:Default.isl"
#endif

[CustomMessages]
InstallingPackage=正在安装 AllyDeck（证书、依赖和应用包）… / Installing AllyDeck...
DoneHintZh=AllyDeck 安装完成！%n%n打开小组件：按 Win+G 或手柄上的 Xbox 键打开 Game Bar，在“小组件”菜单里选 AllyDeck（可以钉住）。%n打开主控台：开始菜单 → AllyDeck。
DoneHintEn=AllyDeck is installed. Press Win+G or the Xbox button, open the Widgets menu and pick AllyDeck. The full console is in the Start menu.
FailTitle=AllyDeck 安装失败 / Installation failed:
LogLabel=详细日志 / Log:

[Files]
Source: "{#PayloadDir}\*.msix"; DestDir: "{tmp}\payload"; Flags: ignoreversion
Source: "{#PayloadDir}\AllyDeck.cer"; DestDir: "{tmp}\payload"; Flags: ignoreversion
Source: "{#PayloadDir}\install.ps1"; DestDir: "{tmp}\payload"; Flags: ignoreversion
Source: "{#PayloadDir}\Dependencies\x64\*"; DestDir: "{tmp}\payload\Dependencies\x64"; Flags: ignoreversion

[Code]
var
  InstallFailed: Boolean;

function SetupLogPath(): String;
begin
  Result := ExpandConstant('{localappdata}\AllyDeck\setup.log');
end;

procedure AppendSetupLog(const Msg: String);
begin
  ForceDirectories(ExtractFileDir(SetupLogPath()));
  SaveStringToFile(SetupLogPath(), GetDateTimeString('yyyy-mm-dd hh:nn:ss', '-', ':') + ' [setup.exe] ' + Msg + #13#10, True);
  Log(Msg);
end;

function ReadErrorFile(const Path: String): String;
var
  Lines: TArrayOfString;
  I: Integer;
begin
  Result := '';
  if FileExists(Path) and LoadStringsFromFile(Path, Lines) then
    for I := 0 to GetArrayLength(Lines) - 1 do
      Result := Result + Lines[I] + #13#10;
end;

function DoneText(): String;
begin
  Result := CustomMessage('DoneHintZh') + #13#10#13#10 + CustomMessage('DoneHintEn');
end;

function FailText(const Detail: String): String;
begin
  Result := CustomMessage('FailTitle') + #13#10#13#10;
  if Detail <> '' then
    Result := Result + Detail + #13#10#13#10;
  Result := Result + CustomMessage('LogLabel') + ' ' + SetupLogPath();
end;

procedure ReportFailure(const Detail: String);
begin
  InstallFailed := True;
  AppendSetupLog('FAILED: ' + Detail);
  if not WizardSilent() then
    MsgBox(FailText(Detail), mbError, MB_OK);
end;

procedure InstallPackage();
var
  ResultCode: Integer;
  PayloadDir, ErrorFile, Params, Detail: String;
begin
  PayloadDir := ExpandConstant('{tmp}\payload');
  ErrorFile := ExpandConstant('{tmp}\allydeck-install-error.txt');
  AppendSetupLog('setup {#AppVersion} start, payload: ' + PayloadDir);

  WizardForm.StatusLabel.Caption := CustomMessage('InstallingPackage');
  Params := '-NoProfile -NonInteractive -ExecutionPolicy Bypass -File "' + PayloadDir + '\install.ps1"' +
            ' -Unattended' +
            ' -LogPath "' + SetupLogPath() + '"' +
            ' -ErrorFile "' + ErrorFile + '"';
  if not Exec(ExpandConstant('{#PowerShellExe}'), Params, PayloadDir, SW_HIDE, ewWaitUntilTerminated, ResultCode) then
  begin
    ReportFailure('powershell.exe could not be started: ' + SysErrorMessage(ResultCode));
    Exit;
  end;
  AppendSetupLog('install.ps1 exit code ' + IntToStr(ResultCode));
  if ResultCode <> 0 then
  begin
    Detail := Trim(ReadErrorFile(ErrorFile));
    if Detail = '' then
      Detail := 'install.ps1 exit code ' + IntToStr(ResultCode);
    ReportFailure(Detail);
    Exit;
  end;

  AppendSetupLog('install succeeded');
end;

procedure CurStepChanged(CurStep: TSetupStep);
begin
  if CurStep = ssPostInstall then
    InstallPackage();
end;

procedure CurPageChanged(CurPageID: Integer);
begin
  if CurPageID = wpFinished then
  begin
    if InstallFailed then
      WizardForm.FinishedLabel.Caption := FailText('')
    else
      WizardForm.FinishedLabel.Caption := DoneText();
  end;
end;
