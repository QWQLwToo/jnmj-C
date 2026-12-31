; 锦囊妙计 - 三国杀桌面微端
; Inno Setup 7 现代化版本迭代覆盖安装脚本

#define MyAppName "锦囊妙计"
#ifndef MyAppVersion
  #error Pass MyAppVersion from version.props using build-csharp.ps1 when compiling this installer.
#endif
#define MyAppPublisher "Clarrycy"
#define MyAppURL "https://github.com/Clarrycy/jinnangmiaoji"
#define MyAppExeName "Jinnangdai.exe"
#ifndef MyAppId
  #define MyAppId "{{D37F624C-8C1B-4E7B-9A2E-9D72A3C9861A}"
#endif
#ifndef MyAppPayloadDir
  #define MyAppPayloadDir "..\dist-win-x64"
#endif
#ifndef MyAppBuildDir
  #define MyAppBuildDir "obj"
#endif
#ifndef MyAppArchitectures
  #define MyAppArchitectures "x64compatible"
#endif
#ifndef MyAppCertificateFile
  #define MyAppCertificateFile "..\installer_output\Jinnangdai_RootCA.cer"
#endif

[Setup]
AppId={#MyAppId}
AppName={#MyAppName}
AppVersion={#MyAppVersion}
AppPublisher={#MyAppPublisher}
AppPublisherURL={#MyAppURL}
AppSupportURL={#MyAppURL}
AppUpdatesURL={#MyAppURL}
DefaultDirName={autopf}\Jinnangdai
DefaultGroupName={#MyAppName}
AllowNoIcons=yes
; 64位现代架构
ArchitecturesInstallIn64BitMode={#MyAppArchitectures}
ArchitecturesAllowed={#MyAppArchitectures}
SetupLogging=yes
; 核心要求 1：用户必须可自主选择安装目录（界面明确呈现路径选择页）
DisableDirPage=no
DirExistsWarning=yes
EnableDirDoesntExistWarning=yes
; 核心：版本迭代覆盖安装支持，升级时自动记忆并默认选择上次安装目录
UsePreviousAppDir=yes
; 自动关闭占用进程
CloseApplications=yes
CloseApplicationsFilter=*Jinnangdai.exe*,*Jinnangdai.Client.exe*
; 界面样式与压缩设置
WizardStyle=modern
Compression=lzma2/ultra64
SolidCompression=yes
OutputDir=..\installer_output
OutputBaseFilename=Jinnangdai_Setup_v{#MyAppVersion}
SetupIconFile=..\src-csharp\Jinnangdai.Shell\icon.ico
UninstallDisplayIcon={app}\{#MyAppExeName}
DisableProgramGroupPage=yes
PrivilegesRequired=lowest
PrivilegesRequiredOverridesAllowed=dialog

[Languages]
Name: "chinesesimplified"; MessagesFile: "compiler:Languages\ChineseSimplified.isl"

[Messages]
WindowsVersionNotSupported=此安装包需要 64 位 Windows 10 或更高版本。Windows 7 SP1 x64 请使用专用安装包。32 位 Windows 不受支持。

[Tasks]
Name: "desktopicon"; Description: "{cm:CreateDesktopIcon}"; GroupDescription: "{cm:AdditionalIcons}"

[Files]
; Native AOT helper runs even when .NET and WebView2 are both absent.
Source: "{#MyAppBuildDir}\Jinnangdai.SetupHost.exe"; Flags: dontcopy
Source: "{#MyAppBuildDir}\prerequisites.ini"; Flags: dontcopy
Source: "{#MyAppBuildDir}\install-maintenance.json"; Flags: dontcopy
Source: "{#MyAppPayloadDir}\runtimes\win-x64\native\WebView2Loader.dll"; DestName: "SetupWebView2Loader.dll"; Flags: dontcopy
; 复制主发布目录全部文件；严格剔除工程调试文件 (*.pdb, *.ilk, *.cs, *.csproj, *.sln, *.log) 与散乱原始语言子文件夹
#include MyAppBuildDir + "\release-files.iss"
; 数字签名证书（临时解压至 {tmp} 用于注册到用户证书管理器，安装后自动清除）
Source: "{#MyAppCertificateFile}"; DestDir: "{tmp}"; Flags: ignoreversion deleteafterinstall

[Icons]
Name: "{autoprograms}\{#MyAppName}"; Filename: "{app}\{#MyAppExeName}"; IconFilename: "{app}\{#MyAppExeName}"
Name: "{autodesktop}\{#MyAppName}"; Filename: "{app}\{#MyAppExeName}"; IconFilename: "{app}\{#MyAppExeName}"; Tasks: desktopicon

[Run]
Filename: "{app}\{#MyAppExeName}"; Description: "{cm:LaunchProgram,{#StringChange(MyAppName, '&', '&&')}}"; Flags: nowait postinstall skipifsilent; Check: CanLaunchClient

[UninstallRun]
; 卸载时从用户证书存储中合规清理发布者证书
Filename: "certutil.exe"; Parameters: "-user -delstore ""TrustedPublisher"" ""Jinnangdai Secure Client"""; Flags: runhidden; RunOnceId: "Jinnangdai.RemoveTrustedPublisher"

[Code]
#include MyAppBuildDir + "\release-policy.iss"
#include "prerequisites.iss"
var
  InstalledVersionStr: String;
  IsUpgradeInstall: Boolean;

// 提取版本号数字与渠道
procedure ParseVersion(VStr: String; var Major, Minor, Patch, Revision, ChannelRank: Integer);
var
  P, DotPos: Integer;
  PartStr: String;
begin
  Major := 0; Minor := 0; Patch := 0; Revision := 0; ChannelRank := 3; // 3 = Stable
  if Length(VStr) = 0 then Exit;
  if (VStr[1] = 'v') or (VStr[1] = 'V') then
    Delete(VStr, 1, 1);

  // 检查渠道标识
  if Pos('dev', Lowercase(VStr)) > 0 then ChannelRank := 1
  else if Pos('beta', Lowercase(VStr)) > 0 then ChannelRank := 2;

  // 提取 Major
  DotPos := Pos('.', VStr);
  if DotPos > 0 then
  begin
    Major := StrToIntDef(Copy(VStr, 1, DotPos - 1), 0);
    Delete(VStr, 1, DotPos);
    // 提取 Minor
    DotPos := Pos('.', VStr);
    if DotPos > 0 then
    begin
      Minor := StrToIntDef(Copy(VStr, 1, DotPos - 1), 0);
      Delete(VStr, 1, DotPos);
      // 提取 Patch (过滤非数字)
      P := 1;
      PartStr := '';
      while (P <= Length(VStr)) and (VStr[P] >= '0') and (VStr[P] <= '9') do
      begin
        PartStr := PartStr + VStr[P];
        P := P + 1;
      end;
      Patch := StrToIntDef(PartStr, 0);
      if P <= Length(VStr) then
      begin
        if VStr[P] = '.' then
        begin
          Delete(VStr, 1, P);
          P := 1;
          PartStr := '';
          while (P <= Length(VStr)) and (VStr[P] >= '0') and (VStr[P] <= '9') do
          begin
            PartStr := PartStr + VStr[P];
            P := P + 1;
          end;
          Revision := StrToIntDef(PartStr, 0);
        end;
      end;
    end
    else
    begin
      Minor := StrToIntDef(VStr, 0);
    end;
  end;
end;

// 比较版本号：返回值 > 0 表示 V1 > V2，< 0 表示 V1 < V2，= 0 表示相同
function CompareAppVersions(V1, V2: String): Integer;
var
  Maj1, Min1, Pat1, Rev1, Ch1: Integer;
  Maj2, Min2, Pat2, Rev2, Ch2: Integer;
begin
  ParseVersion(V1, Maj1, Min1, Pat1, Rev1, Ch1);
  ParseVersion(V2, Maj2, Min2, Pat2, Rev2, Ch2);

  if Maj1 <> Maj2 then
  begin
    Result := Maj1 - Maj2;
    Exit;
  end;
  if Min1 <> Min2 then
  begin
    Result := Min1 - Min2;
    Exit;
  end;
  if Pat1 <> Pat2 then
  begin
    Result := Pat1 - Pat2;
    Exit;
  end;
  if Rev1 <> Rev2 then
  begin
    Result := Rev1 - Rev2;
    Exit;
  end;
  Result := Ch1 - Ch2;
end;

// 初始化安装时检测已安装版本并比对
function InitializeSetup(): Boolean;
var
  AppKey: String;
  CompRes: Integer;
  WindowsVersion: TWindowsVersion;
begin
  GetWindowsVersionEx(WindowsVersion);
  if WindowsVersion.Major < 10 then
  begin
    SuppressibleMsgBox(SetupMessage(msgWindowsVersionNotSupported), mbError, MB_OK, IDOK);
    Result := False;
    Exit;
  end;
  Result := True;
  IsUpgradeInstall := False;
  InstalledVersionStr := '';
  AppKey := 'Software\Microsoft\Windows\CurrentVersion\Uninstall\{#MyAppId}_is1';

  if not RegQueryStringValue(HKCU, AppKey, 'DisplayVersion', InstalledVersionStr) then
    RegQueryStringValue(HKLM, AppKey, 'DisplayVersion', InstalledVersionStr);

  if Length(InstalledVersionStr) > 0 then
  begin
    CompRes := CompareAppVersions('{#MyAppVersion}', InstalledVersionStr);
    if CompRes > 0 then
    begin
      // 当前安装包比系统已安装版本更新：支持覆盖升级
      IsUpgradeInstall := True;
      Log('检测到系统中已安装版本: ' + InstalledVersionStr + '，将平滑覆盖升级至 {#MyAppVersion}。');
    end
    else if CompRes < 0 then
    begin
      // 系统已安装更高版本：提示降级确认
      if MsgBox('检测到系统中已安装更高版本的锦囊妙计 (版本: ' + InstalledVersionStr + ')。' + #13#10 +
                '当前安装包版本为: {#MyAppVersion}。' + #13#10#13#10 +
                '是否仍要继续降级覆盖安装？', mbConfirmation, MB_YESNO) = IDNO then
      begin
        Result := False;
        Exit;
      end;
      IsUpgradeInstall := True;
    end
    else
    begin
      // 相同版本：执行修复性覆盖安装
      IsUpgradeInstall := True;
      Log('检测到相同版本已安装，将执行修复性覆盖安装。');
    end;
  end;
end;

// All prerequisites and maintenance are bounded; never run the WinUI client here.
function PrepareToInstall(var NeedsRestart: Boolean): String;
var
  BlockedFile: String;
begin
  Result := '';
  BlockedFile := FindEngineeringFile(ExpandConstant('{app}'));
  if BlockedFile <> '' then
  begin
    Result := '目标目录包含工程文件、用户数据或链接，请选择干净目录：' + BlockedFile;
    Exit;
  end;
  if not EnsurePrerequisites then
  begin
    NeedsRestart := DependencyRestartRequired;
    Result := LastDependencyError;
    Exit;
  end;
  if not RunHost('check-target ' + QuoteArg(ExpandConstant('{app}')), False) then
  begin
    Result := LastDependencyError;
    Exit;
  end;
  if StrToIntDef(ReportValue('processCount'), 0) > 0 then
  begin
    if WizardSilent or (SuppressibleMsgBox('该安装目录的客户端正在运行。请先保存游戏进度。' + #13#10 +
        '是否关闭这些客户端并继续安装？其他安装目录的客户端不会被关闭。', mbConfirmation, MB_YESNO, IDNO) <> IDYES) then
    begin
      Result := '客户端正在运行，请关闭该安装目录的客户端后重试。';
      Exit;
    end;
    if not RunHost('close-target ' + QuoteArg(ExpandConstant('{app}')), False) then
    begin
      Result := LastDependencyError;
      Exit;
    end;
  end;
  WizardForm.StatusLabel.Caption := '正在整理旧资源并保留回退备份...';
  if not RunHost('retire ' + QuoteArg(ExpandConstant('{app}')) + ' ' +
      QuoteArg(ExpandConstant('{tmp}\install-maintenance.json')) + ' ' +
      QuoteArg(OriginalLocalRoot + '\retired-assets'), False) then
    Result := LastDependencyError;
end;
