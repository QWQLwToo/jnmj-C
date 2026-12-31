#define MyAppName "锦囊妙计 Windows 7 专版"
#ifndef MyAppVersion
  #error Pass MyAppVersion from version.props.
#endif
#ifndef MyAppNumericVersion
  #error Pass the numeric build version.
#endif
#ifndef MyAppBuildDir
  #error Pass the generated Win7 file list directory.
#endif
#ifndef MyAppEntryPoint
  #error Pass the validated Win7 entry point.
#endif
#define MyAppPublisher "Clarrycy"
#define MyAppURL "https://github.com/Clarrycy/jinnangmiaoji"
#define MyAppId "{{5B1651B8-39B1-4D85-A774-1AC2D278C9F4}"

[Setup]
AppId={#MyAppId}
AppName={#MyAppName}
AppVersion={#MyAppVersion}
VersionInfoVersion={#MyAppNumericVersion}
VersionInfoProductTextVersion={#MyAppVersion}
AppPublisher={#MyAppPublisher}
AppPublisherURL={#MyAppURL}
AppSupportURL={#MyAppURL}
DefaultDirName={autopf}\Jinnangdai-Win7
DefaultGroupName={#MyAppName}
MinVersion=6.1sp1
SetupArchitecture=x86
ArchitecturesInstallIn64BitMode=x64os
ArchitecturesAllowed=x64os
OutputBaseFilename=Jinnangdai_Win7_Setup_v{#MyAppVersion}
OutputDir=.
SetupLogging=yes
WizardStyle=modern
Uninstallable=yes
PrivilegesRequired=admin

[Languages]
Name: "chinesesimplified"; MessagesFile: "compiler:Languages\ChineseSimplified.isl"

[Messages]
WindowsVersionNotSupported=Windows 7 专版需要 Windows 7 SP1 x64。32 位 Windows 不受支持。
OnlyOnTheseArchitectures=此安装包仅支持 x64 Windows。Windows 7 x86（32 位）不受支持。%n支持的架构：%1

[Files]
#include MyAppBuildDir + "\win7-files.iss"

[Icons]
Name: "{autoprograms}\{#MyAppName}"; Filename: "{app}\{#MyAppEntryPoint}"
Name: "{autodesktop}\{#MyAppName}"; Filename: "{app}\{#MyAppEntryPoint}"; Tasks: desktopicon

[Tasks]
Name: "desktopicon"; Description: "{cm:CreateDesktopIcon}"; GroupDescription: "{cm:AdditionalIcons}"

[Code]
function InitializeSetup(): Boolean;
var
  Release: Cardinal;
begin
  Result := False;
  if RegQueryDWordValue(HKLM32, 'SOFTWARE\Microsoft\NET Framework Setup\NDP\v4\Full', 'Release', Release) then
    Result := Release >= 528040;
  if not Result then
    SuppressibleMsgBox('请先安装 .NET Framework 4.8，再运行 Windows 7 专版安装程序。', mbError, MB_OK, IDOK);
end;
