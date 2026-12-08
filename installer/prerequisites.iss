var
  DependencyPage: TWizardPage;
  DependencyLabel: TNewStaticText;
  TransferPage: TOutputProgressWizardPage;
  HostCounter: Integer;
  HostReport, HostExe, PrerequisiteIni, ProbeDirectory: String;
  InstallSessionLog, OriginalLocalRoot, LastDependencyError: String;
  DotNetState, WebViewState, DependencySummary: String;
  CertificateWarning: String;
  DependencyRestartRequired, DependenciesReady, InstallationVerified: Boolean;
  TransferCancelled: Boolean;

function MonotonicMilliseconds: Int64;
  external 'GetTickCount64@kernel32.dll stdcall';

function QuoteArg(Value: String): String;
var
  I, J, Slashes: Integer;
begin
  // Windows argv parsing doubles trailing backslashes and escapes quotes.
  Result := '"';
  Slashes := 0;
  for I := 1 to Length(Value) do
    if Value[I] = '\' then Slashes := Slashes + 1
    else
    begin
      if Value[I] = '"' then
      begin
        for J := 1 to Slashes * 2 + 1 do Result := Result + '\';
      end
      else
        for J := 1 to Slashes do Result := Result + '\';
      Result := Result + Value[I];
      Slashes := 0;
    end;
  for J := 1 to Slashes * 2 do Result := Result + '\';
  Result := Result + '"';
end;

procedure SessionLog(Value: String);
begin
  Log(Value);
  if InstallSessionLog <> '' then
    SaveStringToFile(InstallSessionLog, UTF8Encode(GetDateTimeString('yyyy-mm-dd hh:nn:ss', '-', ':') + ' ' + Value + #13#10), True);
end;

procedure NextReport;
begin
  HostCounter := HostCounter + 1;
  HostReport := ExpandConstant('{tmp}\setup-result-') + IntToStr(HostCounter) + '.ini';
end;

function ReportValue(Name: String): String;
begin
  Result := GetIniString('result', Name, '', HostReport);
end;

function RunHost(Arguments: String; AsOriginalUser: Boolean): Boolean;
var
  ExitCode: Integer;
  Started: Boolean;
  Details: AnsiString;
  Operation, Status: String;
begin
  NextReport;
  ExitCode := -1;
  LastDependencyError := '';
  SessionLog('维护开始：' + Arguments);
  if AsOriginalUser then
    Started := ExecAsOriginalUser(HostExe, Arguments + ' ' + QuoteArg(HostReport), '', SW_HIDE, ewWaitUntilTerminated, ExitCode)
  else
    Started := Exec(HostExe, Arguments + ' ' + QuoteArg(HostReport), '', SW_HIDE, ewWaitUntilTerminated, ExitCode);
  Operation := Copy(Arguments, 1, Pos(' ', Arguments + ' ') - 1);
  Status := ReportValue('status');
  Result := Started and (ExitCode = 0) and FileExists(HostReport) and
    ((Status = 'ok') or (((Operation = 'install') or (Operation = 'wait-installer')) and
    ((Status = 'restart') or (Status = 'cancel') or (Status = 'busy') or
     (Status = 'timeout') or (Status = 'finished'))));
  if LoadStringFromFile(HostReport + '.log', Details) then SessionLog(UTF8Decode(Details));
  if not Result then
  begin
    LastDependencyError := ReportValue('message');
    if LastDependencyError = '' then LastDependencyError := '安装维护检查无法完成，请重新运行安装器。';
    SessionLog(LastDependencyError + '；返回码：' + IntToStr(ExitCode));
  end;
end;

function ProbeDependencies(Directory: String): Boolean;
begin
  Result := RunHost('probe ' + QuoteArg(Directory), True);
  if not Result then Exit;
  if (ReportValue('localRoot') <> '') and (OriginalLocalRoot <> ReportValue('localRoot')) then
  begin
    OriginalLocalRoot := ReportValue('localRoot');
    ForceDirectories(OriginalLocalRoot + '\diagnostics');
    InstallSessionLog := OriginalLocalRoot + '\diagnostics\install-' +
      GetDateTimeString('yyyymmdd-hhnnss', '-', ':') + '-' + ExtractFileName(ExpandConstant('{tmp}')) + '.log';
    SessionLog('锦囊妙计 {#MyAppVersion} 安装会话；日志：' + InstallSessionLog);
  end;
  DotNetState := ReportValue('dotnet');
  WebViewState := ReportValue('webview');
  if ((DotNetState <> 'ready') and (DotNetState <> 'missing')) or
     ((WebViewState <> 'ready') and (WebViewState <> 'missing')) then
  begin
    LastDependencyError := '运行环境检测结果无效，请重新运行安装器或查看日志。';
    SessionLog(LastDependencyError);
    Result := False;
    Exit;
  end;
  if DotNetState = 'ready' then DependencySummary := '.NET：已就绪'
  else DependencySummary := '.NET：需要安装';
  if WebViewState = 'ready' then
    DependencySummary := DependencySummary + #13#10 + 'WebView2：' + ReportValue('webviewSource') + '（' + ReportValue('webviewVersion') + '）'
  else DependencySummary := DependencySummary + #13#10 + 'WebView2：需要安装';
  DependencyLabel.Caption := DependencySummary + #13#10#13#10 +
    '已就绪的组件将直接跳过；缺少组件时，会在征得同意后下载并打开微软官方安装向导。';
  SessionLog(DependencySummary);
  DependenciesReady := (DotNetState = 'ready') and (WebViewState = 'ready');
end;

procedure TransferCancel(Page: TWizardPage; var Cancel, Confirm: Boolean);
begin
  Cancel := False;
  Confirm := False;
  TransferCancelled := True;
  SaveStringToFile(HostReport + '.cancel', 'cancel', False);
end;

function DownloadComponent(Component: String; var LocalFile: String): Boolean;
var
  Url, State, Details: String;
  LogDetails: AnsiString;
  Code, Position, Maximum: Integer;
  Started: Int64;
begin
  Result := False;
  Url := GetIniString(Component, 'url', '', PrerequisiteIni);
  LocalFile := ExpandConstant('{tmp}\') + GetIniString(Component, 'filename', '', PrerequisiteIni);
  NextReport;
  TransferCancelled := False;
  TransferPage.SetText('正在从微软下载 ' + GetIniString(Component, 'name', Component, PrerequisiteIni), '正在连接，请稍候...');
  TransferPage.SetProgress(0, 100);
  TransferPage.Show;
  WizardForm.CancelButton.Enabled := True;
  try
    if not ExecAsOriginalUser(HostExe, 'download ' + QuoteArg(Url) + ' ' + QuoteArg(LocalFile) + ' ' + QuoteArg(HostReport),
        '', SW_HIDE, ewNoWait, Code) then
    begin
      LastDependencyError := '无法启动依赖下载，请重试。';
      Exit;
    end;
    Started := MonotonicMilliseconds;
    repeat
      State := ReportValue('status');
      Position := StrToIntDef(ReportValue('received'), 0) div 1024;
      Maximum := StrToIntDef(ReportValue('total'), 0) div 1024;
      if Maximum > 0 then Details := Format('%d KB / %d KB（%d%%）', [Position, Maximum, (Int64(Position) * 100) div Maximum])
      else Details := Format('已下载 %d KB', [Position]);
      if TransferCancelled then Details := '正在取消下载并清理临时文件...';
      TransferPage.SetText('正在下载运行环境', Details);
      TransferPage.SetProgress(Position, Maximum);
      if MonotonicMilliseconds - Started > 915000 then
      begin
        SaveStringToFile(HostReport + '.cancel', 'cancel', False);
        LastDependencyError := '下载超过时间限制，请检查网络后重试。';
        Exit;
      end;
      if (State <> '') and (State <> 'running') then Break;
      Sleep(100);
    until False;
    Result := (State = 'ok') and (not TransferCancelled);
    if not Result then
    begin
      LastDependencyError := ReportValue('message');
      if TransferCancelled then LastDependencyError := '已取消下载，尚未安装缺失的运行组件。';
      if LastDependencyError = '' then LastDependencyError := '未收到有效下载结果，请检查网络后重试。';
    end;
    if LoadStringFromFile(HostReport + '.log', LogDetails) then SessionLog(UTF8Decode(LogDetails));
  finally
    TransferPage.Hide;
  end;
end;

function InstallComponent(Component: String): Boolean;
var
  LocalFile, Hash, Status, Pid, Ticks: String;
  RetryAnswer: Integer;
begin
  Result := False;
  repeat
    if not DownloadComponent(Component, LocalFile) then
    begin
      if TransferCancelled then Exit;
      RetryAnswer := SuppressibleMsgBox(LastDependencyError + #13#10#13#10 +
        '点击重试重新下载，或取消返回。也可手动下载：' + GetIniString(Component, 'url', '', PrerequisiteIni),
        mbError, MB_RETRYCANCEL, IDCANCEL);
      if RetryAnswer <> IDRETRY then Exit;
    end else Break;
  until False;
  Hash := GetIniString(Component, 'sha512', '-', PrerequisiteIni);
  TransferPage.SetText('等待微软官方安装向导完成', '请在打开的微软窗口中完成安装；完成后将自动重新检测。');
  TransferPage.SetProgress(0, 0);
  TransferPage.Show;
  WizardForm.CancelButton.Enabled := False;
  try
    if not RunHost('install ' + QuoteArg(LocalFile) + ' ' + QuoteArg(Hash) + ' ' + QuoteArg(Component), True) then Exit;
    while ReportValue('status') = 'timeout' do
    begin
      Pid := ReportValue('pid');
      Ticks := ReportValue('creationTicks');
      if SuppressibleMsgBox('微软安装向导仍在运行。是否继续等待？' + #13#10 +
          '选择“否”将返回锦囊妙计安装器，不会强制关闭微软安装程序。', mbConfirmation, MB_YESNO, IDNO) <> IDYES then
      begin
        LastDependencyError := '运行环境安装尚未完成，请完成微软安装向导后重试。';
        Exit;
      end;
      if not RunHost('wait-installer ' + Pid + ' ' + Ticks, True) then Exit;
    end;
    Status := ReportValue('status');
    if (Status = 'cancel') or (Status = 'busy') then
    begin
      LastDependencyError := ReportValue('message');
      Exit;
    end;
    LastDependencyError := ReportValue('message');
    if Status = 'restart' then DependencyRestartRequired := True;
    if not ProbeDependencies(ProbeDirectory) then Exit;
    if Component = 'dotnet' then Result := DotNetState = 'ready'
    else Result := WebViewState = 'ready';
    if not Result then
    begin
      if DependencyRestartRequired then LastDependencyError := '运行环境需要重启电脑后才能使用，请重启后重新运行安装器。'
      else if LastDependencyError = '' then LastDependencyError := '尚未检测到可用运行环境，请完成微软安装向导后重试。';
    end;
  finally
    TransferPage.Hide;
  end;
end;

function EnsurePrerequisites: Boolean;
begin
  Result := False;
  if not ProbeDependencies(ProbeDirectory) then Exit;
  if DependenciesReady then begin Result := True; Exit; end;
  LastDependencyError := '缺少必要运行环境，请使用交互安装完成 .NET / WebView2 安装。';
  if WizardSilent then begin SessionLog(LastDependencyError); Exit; end;
  if SuppressibleMsgBox(DependencySummary + #13#10#13#10 +
      '是否下载缺失组件并打开微软官方安装向导？已就绪的组件不会重复安装。',
      mbConfirmation, MB_YESNO, IDNO) <> IDYES then Exit;
  if (DotNetState <> 'ready') and (not InstallComponent('dotnet')) then Exit;
  if (WebViewState <> 'ready') and (not InstallComponent('webview')) then Exit;
  Result := DependenciesReady;
end;

procedure InitializeWizard;
begin
  OriginalLocalRoot := ExpandConstant('{localappdata}\jinnangdai-micro');
  ForceDirectories(OriginalLocalRoot + '\diagnostics');
  InstallSessionLog := OriginalLocalRoot + '\diagnostics\install-' +
    GetDateTimeString('yyyymmdd-hhnnss', '-', ':') + '-' + ExtractFileName(ExpandConstant('{tmp}')) + '.log';
  SessionLog('锦囊妙计 {#MyAppVersion} 安装会话开始。');
  ExtractTemporaryFile('Jinnangdai.SetupHost.exe');
  ExtractTemporaryFile('prerequisites.ini');
  ExtractTemporaryFile('install-maintenance.json');
  ExtractTemporaryFile('Jinnangdai.Client.runtimeconfig.json');
  ExtractTemporaryFile('release-manifest.json');
  ExtractTemporaryFile('SetupWebView2Loader.dll');
  HostExe := ExpandConstant('{tmp}\Jinnangdai.SetupHost.exe');
  PrerequisiteIni := ExpandConstant('{tmp}\prerequisites.ini');
  ProbeDirectory := ExpandConstant('{tmp}');
  ForceDirectories(ProbeDirectory + '\runtimes\win-x64\native');
  if not CopyFile(ProbeDirectory + '\SetupWebView2Loader.dll', ProbeDirectory + '\runtimes\win-x64\native\WebView2Loader.dll', False) then
    RaiseException('无法准备 WebView2 检测组件。');
  DependencyPage := CreateCustomPage(wpSelectTasks, '检查运行环境', '自动复用已有运行环境，只安装缺失的组件。');
  DependencyLabel := TNewStaticText.Create(DependencyPage);
  DependencyLabel.Parent := DependencyPage.Surface;
  DependencyLabel.AutoSize := False;
  DependencyLabel.WordWrap := True;
  DependencyLabel.SetBounds(0, 0, DependencyPage.SurfaceWidth, DependencyPage.SurfaceHeight);
  DependencyLabel.Caption := '点击下一步检查 .NET 和 WebView2。';
  TransferPage := CreateOutputProgressPage('准备运行环境', '依赖下载与微软官方安装向导');
  TransferPage.OnCancelButtonClick := @TransferCancel;
end;

function NextButtonClick(CurPageID: Integer): Boolean;
begin
  Result := True;
  if CurPageID = DependencyPage.ID then
  begin
    Result := ProbeDependencies(ProbeDirectory);
    if not Result then SuppressibleMsgBox(LastDependencyError, mbError, MB_OK, IDOK);
  end;
  if CurPageID = wpReady then
  begin
    Result := EnsurePrerequisites;
    if not Result then SuppressibleMsgBox(LastDependencyError + #13#10 + '安装日志：' + InstallSessionLog, mbError, MB_OK, IDOK);
  end;
end;

function CanLaunchClient: Boolean;
begin
  Result := InstallationVerified and (not DependencyRestartRequired);
end;

function NeedRestart: Boolean;
begin
  Result := DependencyRestartRequired;
end;

procedure CurStepChanged(CurStep: TSetupStep);
begin
  if CurStep = ssPostInstall then
  begin
    WizardForm.StatusLabel.Caption := '正在确认安装文件与运行环境...';
    while not ProbeDependencies(ExpandConstant('{app}')) or (not DependenciesReady) do
    begin
      if LastDependencyError = '' then LastDependencyError := '安装后的运行环境未通过检查。';
      if SuppressibleMsgBox(LastDependencyError + #13#10 + '安装日志：' + InstallSessionLog,
          mbError, MB_RETRYCANCEL, IDCANCEL) <> IDRETRY then RaiseException(LastDependencyError);
    end;
    WizardForm.StatusLabel.Caption := '正在配置当前用户发布者证书...';
    if not RunHost('certificate ' + QuoteArg(ExpandConstant('{tmp}\Jinnangdai_RootCA.cer')), True) then
    begin
      SessionLog('非阻断警告：发布者证书未配置。');
      CertificateWarning := '发布者证书配置未完成，详情请查看安装日志。';
    end;
    InstallationVerified := True;
    SessionLog('所有必要安装步骤完成。');
  end;
end;

procedure CurPageChanged(CurPageID: Integer);
begin
  if CurPageID = DependencyPage.ID then
    if not ProbeDependencies(ProbeDirectory) then DependencyLabel.Caption := LastDependencyError + #13#10 + '安装日志：' + InstallSessionLog;
  if CurPageID = wpFinished then
    WizardForm.FinishedLabel.Caption := WizardForm.FinishedLabel.Caption + #13#10#13#10 +
      CertificateWarning + #13#10 + '安装日志：' + InstallSessionLog;
end;
