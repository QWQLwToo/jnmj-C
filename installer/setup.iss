; 锦囊妙计 - 三国杀桌面微端
; Inno Setup 7 现代化版本迭代覆盖安装脚本

#define MyAppName "锦囊妙计"
#ifndef MyAppVersion
  #error Pass MyAppVersion from csharp-client-version.txt when compiling this installer.
#endif
#define MyAppPublisher "Clarrycy"
#define MyAppURL "https://github.com/Clarrycy/jinnangmiaoji"
#define MyAppExeName "Jinnangdai.exe"
#define MyAppId "{{D37F624C-8C1B-4E7B-9A2E-9D72A3C9861A}"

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
ArchitecturesInstallIn64BitMode=x64compatible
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

[Tasks]
Name: "desktopicon"; Description: "{cm:CreateDesktopIcon}"; GroupDescription: "{cm:AdditionalIcons}"

[Files]
; 复制主发布目录全部文件；严格剔除工程调试文件 (*.pdb, *.ilk, *.cs, *.csproj, *.sln, *.log) 与散乱原始语言子文件夹
Source: "..\dist-win-x64\*"; DestDir: "{app}"; Flags: ignoreversion recursesubdirs createallsubdirs; Excludes: "*.pdb,*.ilk,*.exp,*.lib,*.map,*.log,*.cs,*.csx,*.csproj,*.sln,*.slnx,*.props,*.targets,*.user.js,*.js,*.js.map,*.ts,*.tsx,*.jsx,*.mjs,*.py,*.ps1,*.bat,*.cmd,*.yml,*.yaml,Installer.exe,*.dev,AGENTS.md,README.md,CONTRIBUTING.md,.editorconfig,Directory.Build.props,Directory.Build.targets,global.json,nuget.config,package.json,tsconfig.json,src\*,test\*,tests\*,obj\*,bin\*,.git\*,.vs\*,af-ZA,am-ET,ar-SA,as-IN,az-Latn-AZ,bg-BG,bn-IN,bs-Latn-BA,ca-ES,ca-Es-VALENCIA,cs-CZ,cy-GB,da-DK,de-DE,el-GR,en-GB,en-us,es-ES,es-MX,et-EE,eu-ES,fa-IR,fi-FI,fil-PH,fr-CA,fr-FR,ga-IE,gd-gb,gl-ES,gu-IN,he-IL,hi-IN,hr-HR,hu-HU,hy-AM,id-ID,is-IS,it-IT,ja-JP,ka-GE,kk-KZ,km-KH,kn-IN,ko-KR,kok-IN,lb-LU,lo-LA,lt-LT,lv-LV,mi-NZ,mk-MK,ml-IN,mr-IN,ms-MY,mt-MT,nb-NO,ne-NP,nl-NL,nn-NO,or-IN,pa-IN,pl-PL,pt-BR,pt-PT,quz-PE,ro-RO,ru-RU,sk-SK,sl-SI,sq-AL,sr-Cyrl-BA,sr-Cyrl-RS,sr-Latn-RS,sv-SE,ta-IN,te-IN,th-TH,tr-TR,tt-RU,ug-CN,uk-UA,ur-PK,uz-Latn-UZ,vi-VN,zh-CN,zh-TW"
; 数字签名证书（临时解压至 {tmp} 用于注册到用户证书管理器，安装后自动清除）
Source: "..\installer_output\Jinnangdai_RootCA.cer"; DestDir: "{tmp}"; Flags: ignoreversion deleteafterinstall

[Icons]
Name: "{autoprograms}\{#MyAppName}"; Filename: "{app}\{#MyAppExeName}"; IconFilename: "{app}\{#MyAppExeName}"
Name: "{autodesktop}\{#MyAppName}"; Filename: "{app}\{#MyAppExeName}"; IconFilename: "{app}\{#MyAppExeName}"; Tasks: desktopicon

[Run]
; 合规导入微端签名数字证书至当前用户受信任发布者证书存储（免管理员提权，杜绝 SmartScreen 报毒与安全拦截）
Filename: "certutil.exe"; Parameters: "-user -addstore ""TrustedPublisher"" ""{tmp}\Jinnangdai_RootCA.cer"""; Flags: runhidden; StatusMsg: "正在配置当前用户安全数字证书..."
Filename: "{app}\{#MyAppExeName}"; Description: "{cm:LaunchProgram,{#StringChange(MyAppName, '&', '&&')}}"; Flags: nowait postinstall skipifsilent

[UninstallRun]
; 卸载时从用户证书存储中合规清理发布者证书
Filename: "certutil.exe"; Parameters: "-user -delstore ""TrustedPublisher"" ""Jinnangdai Secure Client"""; Flags: runhidden

[Code]
var
  InstalledVersionStr: String;
  IsUpgradeInstall: Boolean;

// 提取版本号数字与渠道
procedure ParseVersion(VStr: String; var Major, Minor, Patch, ChannelRank: Integer);
var
  P, DotPos: Integer;
  PartStr: String;
begin
  Major := 0; Minor := 0; Patch := 0; ChannelRank := 3; // 3 = Stable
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
  Maj1, Min1, Pat1, Ch1: Integer;
  Maj2, Min2, Pat2, Ch2: Integer;
begin
  ParseVersion(V1, Maj1, Min1, Pat1, Ch1);
  ParseVersion(V2, Maj2, Min2, Pat2, Ch2);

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
  Result := Ch1 - Ch2;
end;

// 初始化安装时检测已安装版本并比对
function InitializeSetup(): Boolean;
var
  AppKey: String;
  CompRes: Integer;
begin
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

// 在准备安装前检测并强制终止正在运行的旧版本进程，确保覆盖升级无文件占用冲突
function PrepareToInstall(var NeedsRestart: Boolean): String;
var
  ResultCode: Integer;
begin
  Result := '';
  Exec('taskkill.exe', '/F /IM Jinnangdai.exe', '', SW_HIDE, ewWaitUntilTerminated, ResultCode);
  Exec('taskkill.exe', '/F /IM Jinnangdai.Client.exe', '', SW_HIDE, ewWaitUntilTerminated, ResultCode);
end;
