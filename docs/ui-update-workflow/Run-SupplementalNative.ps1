param([ValidateSet('intent','prewarm','lifecycle','update','feedback','system-menu')][string]$Mode,[Parameter(Mandatory)][string]$Name,[string]$Package='artifacts/ui-step4-supplement-debug',[int]$DebugPort=9188)
$ErrorActionPreference='Stop'
if(-not ('Step2Round4GuiResources' -as [type])){
    Add-Type -TypeDefinition @'
using System;
using System.Runtime.InteropServices;
public static class Step2Round4GuiResources {
    [DllImport("user32.dll")] public static extern uint GetGuiResources(IntPtr process, uint kind);
}
'@
}
$taskRoot=[IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../..'))
if($Name -notmatch '^ui-step4-supplement-[a-zA-Z0-9_-]+$'){throw 'Dedicated evidence name required.'}
$taskData=Join-Path $taskRoot ('artifacts/'+$Name)
if(Test-Path -LiteralPath $taskData){throw 'Fresh evidence output required.'}
New-Item -ItemType Directory -Path (Join-Path $taskData 'report') | Out-Null
New-Item -ItemType File -Path (Join-Path $taskData '.diagnostic-sandbox') | Out-Null
$taskBinary=[IO.Path]::GetFullPath((Join-Path $taskRoot $Package))
if(-not $taskBinary.StartsWith($taskRoot+'\',[StringComparison]::OrdinalIgnoreCase)){throw 'Task-local package required.'}
$taskStart=New-Object Diagnostics.ProcessStartInfo
$taskStart.FileName=Join-Path $taskBinary $(if($Mode -eq 'feedback'){'Jinnangdai.exe'}else{'Jinnangdai.Client.exe'})
$taskStart.Arguments=if($Mode -in 'intent','prewarm','lifecycle','system-menu'){'--hero-settings-smoke --diagnostic-startup'}elseif($Mode -eq 'feedback'){'--diagnostic-startup'}else{'--update-window-smoke --update-window-signed-package-smoke --diagnostic-startup'}
$taskStart.WorkingDirectory=$taskBinary
$taskStart.UseShellExecute=$false
$taskStart.CreateNoWindow=$true
$taskStart.EnvironmentVariables['JND_DATA_ROOT']=$taskData
$taskStart.EnvironmentVariables['JND_WEBVIEW_RUNTIME']='C:\Program Files (x86)\Microsoft\EdgeWebView\Application\159.0.4402.43'
$taskStart.EnvironmentVariables['JND_SUPPLEMENTAL_ACCEPTANCE']='1'
if($Mode -eq 'prewarm'){$taskStart.EnvironmentVariables['JND_PREPARE_EXPIRY_ONLY']='1'}
if($Mode -eq 'intent'){$taskStart.EnvironmentVariables['JND_SETTINGS_INTENT_ONLY']='1'}
if($Mode -eq 'system-menu'){$taskStart.EnvironmentVariables['JND_SYSTEM_MENU_SMOKE']='1'}
$taskStart.EnvironmentVariables['JND_TEST_TRUSTED_BINARY']='C:\Program Files\dotnet\dotnet.exe'
if($Mode -eq 'feedback'){
    if($DebugPort -lt 9100 -or $DebugPort -gt 9199){throw 'Dedicated diagnostic port required.'}
    if(Get-NetTCPConnection -LocalPort $DebugPort -State Listen -ErrorAction SilentlyContinue){throw 'Debug port already in use.'}
    @{Restore=$false;Manager=$false;AutoUpdateBuiltInPlugins=$false;HardwareAccelerationEnabled=$true;LastEntry='guanfu';UiStyle='HeroUI';ConfirmClose=$true} | ConvertTo-Json | Set-Content -LiteralPath (Join-Path $taskData 'shell-settings.json') -Encoding UTF8
    $taskStart.EnvironmentVariables['WEBVIEW2_ADDITIONAL_BROWSER_ARGUMENTS']='--remote-debugging-address=127.0.0.1 --remote-debugging-port='+$DebugPort
    $taskStart.EnvironmentVariables['JND_SECONDS']='240'
    $taskStart.EnvironmentVariables['JND_TABS']='1'
    $taskStart.EnvironmentVariables['JND_INJECTION']='none'
    $taskStart.EnvironmentVariables['JND_GPU']='1'
}
$taskWatch=[Diagnostics.Stopwatch]::StartNew()
$taskProcess=[Diagnostics.Process]::Start($taskStart)
if($Mode -eq 'feedback'){
    $taskIdentity=Join-Path $taskData 'launcher-child.json'
    while(-not (Test-Path -LiteralPath $taskIdentity) -and -not $taskProcess.HasExited -and $taskWatch.Elapsed.TotalSeconds -lt 25){Start-Sleep -Milliseconds 50}
    if(-not (Test-Path -LiteralPath $taskIdentity)){throw 'Launcher child identity missing.'}
    $taskChild=(Get-Content -LiteralPath $taskIdentity -Raw -Encoding UTF8 | ConvertFrom-Json).pid
    $taskDriver=New-Object Diagnostics.ProcessStartInfo
    $taskDriver.FileName='node';$taskDriver.Arguments='docs/ui-update-workflow/drive-native-feedback.cjs '+$DebugPort+' '+$taskChild+' "'+(Join-Path $taskData 'report')+'"'
    $taskDriver.WorkingDirectory=$taskRoot;$taskDriver.UseShellExecute=$false;$taskDriver.CreateNoWindow=$true
    $taskDriverProcess=[Diagnostics.Process]::Start($taskDriver)
}
$taskKnown=@{$taskProcess.Id=$true}; $taskCpu=@{}; $taskPrevious=$taskWatch.Elapsed.TotalMilliseconds
$taskSamples=New-Object 'System.Collections.Generic.List[object]'
[ordered]@{at=(Get-Date).ToString('o');mode=$Mode;pid=$taskProcess.Id;package=$taskBinary;clientSha256=(Get-FileHash -LiteralPath (Join-Path $taskBinary 'Jinnangdai.Client.dll')).Hash;physicalBytes=(Get-CimInstance Win32_ComputerSystem).TotalPhysicalMemory;runtime=$taskStart.EnvironmentVariables['JND_WEBVIEW_RUNTIME'];power=@(& powercfg /getactivescheme);tools=@('Run-SupplementalNative.ps1','Probe-DesktopFeedback.ps1','drive-native-feedback.cjs') | ForEach-Object {@{path=$_;sha256=(Get-FileHash -LiteralPath (Join-Path $PSScriptRoot $_)).Hash}};classification='47.38GiB comparable NOT16GB. Mode lifecycle/update Debug; feedback retained standard Release. Actual WinUI/WebView2/React; controlled data only, not product publisher or installation. External process-group sampler ~1s actual intervals, no trim/GC.'} | ConvertTo-Json -Depth 5 | Set-Content -LiteralPath (Join-Path $taskData 'identity.json') -Encoding UTF8
Write-Output ('Supplement '+$Mode+' PID='+$taskProcess.Id)
while(-not $taskProcess.HasExited -and $taskWatch.Elapsed.TotalSeconds -lt 600){
    $taskTree=@(Get-CimInstance Win32_Process | Select-Object ProcessId,ParentProcessId,Name)
    do { $taskAdded=$false; foreach($taskItem in $taskTree){$taskId=[int]$taskItem.ProcessId;if($taskKnown.ContainsKey([int]$taskItem.ParentProcessId) -and -not $taskKnown.ContainsKey($taskId)){$taskKnown[$taskId]=$true;$taskAdded=$true}} }while($taskAdded)
    $taskMembers=@();$taskPrivate=0L;$taskWorking=0L;$taskDelta=0.0
    foreach($taskItem in $taskTree | Where-Object {$taskKnown.ContainsKey([int]$_.ProcessId)}){
        try{
            $taskMember=Get-Process -Id $taskItem.ProcessId -ErrorAction Stop
            $taskUsed=$taskMember.TotalProcessorTime.TotalMilliseconds
            $taskMemberDelta=if($taskCpu.ContainsKey($taskMember.Id)){[Math]::Max(0,$taskUsed-$taskCpu[$taskMember.Id])}else{0.0}
            $taskCpu[$taskMember.Id]=$taskUsed
            $taskPrivate+=$taskMember.PrivateMemorySize64;$taskWorking+=$taskMember.WorkingSet64;$taskDelta+=$taskMemberDelta
            $taskMembers+= [ordered]@{pid=$taskMember.Id;name=$taskMember.ProcessName;privateBytes=$taskMember.PrivateMemorySize64;workingSetBytes=$taskMember.WorkingSet64;cpuDeltaMs=$taskMemberDelta;handles=$taskMember.HandleCount;gdi=$(if($taskMember.ProcessName -eq 'Jinnangdai.Client'){[Step2Round4GuiResources]::GetGuiResources($taskMember.Handle,0)}else{$null});user=$(if($taskMember.ProcessName -eq 'Jinnangdai.Client'){[Step2Round4GuiResources]::GetGuiResources($taskMember.Handle,1)}else{$null})}
        }catch [Microsoft.PowerShell.Commands.ProcessCommandException]{}
    }
    $taskNow=$taskWatch.Elapsed.TotalMilliseconds;$taskInterval=$taskNow-$taskPrevious;$taskPrevious=$taskNow
    $taskPhase='startup';try{if(Test-Path -LiteralPath (Join-Path $taskData 'report/phase.json')){$taskPhase=(Get-Content -LiteralPath (Join-Path $taskData 'report/phase.json') -Raw -Encoding UTF8 | ConvertFrom-Json).phase}}catch{}
    $taskSamples.Add([ordered]@{at=(Get-Date).ToString('o');elapsedMs=$taskNow;intervalMs=$taskInterval;phase=$taskPhase;privateBytes=$taskPrivate;workingSetBytes=$taskWorking;cpuDeltaMs=$taskDelta;cpuOneCorePercent=100*$taskDelta/$taskInterval;processCount=$taskMembers.Count;members=$taskMembers})
    Start-Sleep -Milliseconds 1000
}
ConvertTo-Json -InputObject @($taskSamples.ToArray()) -Depth 6 | Set-Content -LiteralPath (Join-Path $taskData 'samples.json') -Encoding UTF8
if(-not $taskProcess.HasExited){throw ('Isolated diagnostic timeout; inspect PID '+$taskProcess.Id)}
$taskProcess.WaitForExit()
$taskReport=Join-Path $taskData 'report/result.txt'
$taskMarker=if($Mode -in 'intent','prewarm','lifecycle','system-menu'){'HERO_SETTINGS_PASSED'}else{'UPDATE_WINDOW_PASSED'}
$taskPassed=(Test-Path -LiteralPath $taskReport) -and (Get-Content -LiteralPath $taskReport -Raw -Encoding UTF8).Contains($taskMarker) -and $taskProcess.ExitCode -eq 0
if($Mode -eq 'feedback'){
    $taskDriverResult=Join-Path $taskData 'report/driver-result.json'
    $taskDiagnosticResult=Join-Path $taskData 'diagnostic-result.json'
    $taskPassed=(Test-Path -LiteralPath $taskDriverResult) -and (Test-Path -LiteralPath $taskDiagnosticResult) -and $taskProcess.ExitCode -eq 0
    if($taskPassed){$taskPassed=(Get-Content -LiteralPath $taskDriverResult -Raw -Encoding UTF8 | ConvertFrom-Json).passed -and (Get-Content -LiteralPath $taskDiagnosticResult -Raw -Encoding UTF8 | ConvertFrom-Json).passed}
    if(-not $taskDriverProcess.HasExited){throw ('Driver still running; inspect PID '+$taskDriverProcess.Id)}
}
[ordered]@{mode=$Mode;pid=$taskProcess.Id;exitCode=$taskProcess.ExitCode;passed=$taskPassed;wallMs=$taskWatch.Elapsed.TotalMilliseconds} | ConvertTo-Json | Set-Content -LiteralPath (Join-Path $taskData 'launch-result.json') -Encoding UTF8
if(Test-Path -LiteralPath $taskReport){Get-Content -LiteralPath $taskReport -Encoding UTF8}
if(-not $taskPassed){throw ('Supplement failed; evidence preserved at '+$taskData)}
