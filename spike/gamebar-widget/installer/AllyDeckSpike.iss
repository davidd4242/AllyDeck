; AllyDeck Spike 一键安装程序（Inno Setup 6）
;
; 由 CI 调用：
;   ISCC.exe /DAppVersion=0.1.N.0 /DPayloadDir=<stage 目录> /O<输出目录> AllyDeckSpike.iss
; PayloadDir 里需要有：*.msix、AllyDeck.Spike.cer、install.ps1、uninstall.ps1、README.md、Dependencies\x64\*
;
; 安装流程：certutil -addstore TrustedPeople 导入证书 → powershell.exe -File install.ps1 -Unattended
; 卸载流程：powershell.exe -File uninstall.ps1（Remove-AppxPackage + 删除 CN=AllyDeck Spike Dev 证书）

#ifndef AppVersion
  #define AppVersion "0.1.0.0"
#endif
#ifndef PayloadDir
  #define PayloadDir "..\payload"
#endif

#define PowerShellExe "{sys}\WindowsPowerShell\v1.0\powershell.exe"

[Setup]
AppId={{36344F21-55FE-4325-8D9A-DF3A79D6A6E0}
AppName=AllyDeck Spike
AppVersion={#AppVersion}
AppVerName=AllyDeck Spike {#AppVersion}
AppPublisher=AllyDeck
AppPublisherURL=https://github.com/davidd4242/AllyDeck
DefaultDirName={autopf}\AllyDeck Spike
DisableDirPage=yes
DisableProgramGroupPage=yes
DisableReadyPage=no
PrivilegesRequired=admin
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
MinVersion=10.0.19041
OutputBaseFilename=AllyDeck-Spike-Setup-x64
Compression=lzma2
SolidCompression=yes
WizardStyle=modern
SetupLogging=yes
UninstallDisplayName=AllyDeck Spike
VersionInfoVersion={#AppVersion}
VersionInfoProductName=AllyDeck Spike

[Languages]
; ChineseSimplified.isl 不在 Inno Setup 默认语言包里，CI 会尝试下载到本目录；拿不到就用英文界面
#if FileExists(AddBackslash(SourcePath) + "ChineseSimplified.isl")
Name: "zh"; MessagesFile: "ChineseSimplified.isl"
#else
Name: "en"; MessagesFile: "compiler:Default.isl"
#endif

[CustomMessages]
InstallingCert=正在导入签名证书… / Importing certificate...
InstallingPackage=正在安装 AllyDeck Spike 小组件… / Installing AllyDeck Spike package...
DoneHintZh=安装完成！按 Win+G 或手柄上的 Xbox 键打开 Game Bar，在“小组件”菜单里找到 AllyDeck Spike。
DoneHintEn=Installed. Press Win+G or the Xbox button, open the Widgets menu and pick AllyDeck Spike.
FailTitle=安装失败 / Installation failed:
LogLabel=详细日志 / Log:

[Files]
Source: "{#PayloadDir}\*.msix"; DestDir: "{app}"; Flags: ignoreversion
Source: "{#PayloadDir}\AllyDeck.Spike.cer"; DestDir: "{app}"; Flags: ignoreversion
Source: "{#PayloadDir}\install.ps1"; DestDir: "{app}"; Flags: ignoreversion
Source: "{#PayloadDir}\uninstall.ps1"; DestDir: "{app}"; Flags: ignoreversion
Source: "{#PayloadDir}\README.md"; DestDir: "{app}"; Flags: ignoreversion
Source: "{#PayloadDir}\Dependencies\x64\*"; DestDir: "{app}\Dependencies\x64"; Flags: ignoreversion

[UninstallRun]
Filename: "{#PowerShellExe}"; Parameters: "-NoProfile -ExecutionPolicy Bypass -File ""{app}\uninstall.ps1"" -LogPath ""{localappdata}\AllyDeck\setup.log"""; Flags: runhidden waituntilterminated; RunOnceId: "RemoveAllyDeckSpikeAppx"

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
  AppDir, ErrorFile, Params, Detail: String;
begin
  AppDir := ExpandConstant('{app}');
  ErrorFile := ExpandConstant('{tmp}\allydeck-install-error.txt');
  AppendSetupLog('setup {#AppVersion} start, app dir: ' + AppDir);

  WizardForm.StatusLabel.Caption := CustomMessage('InstallingCert');
  if not Exec(ExpandConstant('{sys}\certutil.exe'),
              '-f -addstore TrustedPeople "' + AppDir + '\AllyDeck.Spike.cer"',
              AppDir, SW_HIDE, ewWaitUntilTerminated, ResultCode) then
  begin
    ReportFailure('certutil.exe could not be started: ' + SysErrorMessage(ResultCode));
    Exit;
  end;
  AppendSetupLog('certutil -addstore TrustedPeople exit code ' + IntToStr(ResultCode));
  if ResultCode <> 0 then
  begin
    ReportFailure('certutil -addstore TrustedPeople failed, exit code ' + IntToStr(ResultCode));
    Exit;
  end;

  WizardForm.StatusLabel.Caption := CustomMessage('InstallingPackage');
  Params := '-NoProfile -ExecutionPolicy Bypass -File "' + AppDir + '\install.ps1"' +
            ' -Unattended -SkipCertificateImport' +
            ' -LogPath "' + SetupLogPath() + '"' +
            ' -ErrorFile "' + ErrorFile + '"';
  if not Exec(ExpandConstant('{#PowerShellExe}'), Params, AppDir, SW_HIDE, ewWaitUntilTerminated, ResultCode) then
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
    begin
      WizardForm.FinishedLabel.Caption := DoneText();
      if not WizardSilent() then
        MsgBox(DoneText(), mbInformation, MB_OK);
    end;
  end;
end;
