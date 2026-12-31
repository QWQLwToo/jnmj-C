param([string]$Name='ui-step2-r4-standard')
$ErrorActionPreference='Stop'
$taskRoot=[IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../..'))
if($Name -notmatch '^ui-step2-r4-[a-zA-Z0-9_-]+$'){throw 'Dedicated step2 round4 output required.'}
$taskOutput=Join-Path $taskRoot ('artifacts/'+$Name)
if(Test-Path -LiteralPath $taskOutput){throw 'Fresh output required.'}
function Get-TaskSourceIdentity {
    # Include untracked task sources too, never build output or user data.
    @(git ls-files --cached --others --exclude-standard -- src-csharp src-ui scripts Directory.Build.props Directory.Build.targets NuGet.Config build-csharp.cmd build-csharp.ps1 csharp-components.lock.json | Sort-Object -Unique | ForEach-Object {
        if(Test-Path -LiteralPath $_ -PathType Leaf){
            [ordered]@{path=$_;sha256=(Get-FileHash -LiteralPath $_ -Algorithm SHA256).Hash}
        }
    })
}
Push-Location $taskRoot
try {
    $taskSourceBefore=Get-TaskSourceIdentity
    & 'F:/VisualStudio/Enterprise/MSBuild/Current/Bin/amd64/MSBuild.exe' src-csharp/Jinnangdai.Shell/Jinnangdai.Shell.csproj -restore -target:Rebuild -p:Configuration=Release -p:Platform=x64 -verbosity:minimal -fileLogger ('-fileLoggerParameters:LogFile=artifacts/'+$Name+'-build.log;Verbosity=normal')
    if($LASTEXITCODE -ne 0){throw 'Standard Release build failed.'}
    & 'F:/VisualStudio/Enterprise/MSBuild/Current/Bin/amd64/MSBuild.exe' src-csharp/Jinnangdai.Launcher/Jinnangdai.Launcher.csproj -restore -target:Rebuild -p:Configuration=Release -p:Platform=x64 -verbosity:minimal -fileLogger ('-fileLoggerParameters:LogFile=artifacts/'+$Name+'-build.log;Append;Verbosity=normal')
    if($LASTEXITCODE -ne 0){throw 'Standard launcher build failed.'}
    $taskSourceAfter=Get-TaskSourceIdentity
    if(($taskSourceBefore | ConvertTo-Json -Depth 4 -Compress) -cne ($taskSourceAfter | ConvertTo-Json -Depth 4 -Compress)){
        throw 'Source changed during build; do not label this package as an exact source snapshot.'
    }
    New-Item -ItemType Directory -Path $taskOutput | Out-Null
    Copy-Item -Path 'src-csharp/Jinnangdai.Shell/bin/x64/Release/net8.0-windows10.0.19041.0/*' -Destination $taskOutput -Recurse
    Copy-Item -Path 'src-csharp/Jinnangdai.Launcher/bin/x64/Release/net8.0-windows10.0.19041.0/*' -Destination $taskOutput -Recurse -Force
    $taskDll=Join-Path $taskOutput 'Jinnangdai.Client.dll'
    $taskDllText=[Text.Encoding]::UTF8.GetString([IO.File]::ReadAllBytes($taskDll))
    $taskDiagnosticNames=@('SupplementalAcceptanceSmoke','SystemMenuSmoke','TrustedUpdateWindowSmoke','UpdateWindowSmoke') | Where-Object {
        $taskDllText.Contains($_)
    }
    if($taskDiagnosticNames.Count){throw ('Diagnostic types entered standard Release: '+($taskDiagnosticNames -join ', '))}
    [ordered]@{at=(Get-Date).ToString('o');configuration='Release';diagnosticTypesAbsent=$true;dllSha256=(Get-FileHash -LiteralPath $taskDll).Hash;classification='Unpacked local standard Release layout; no diagnostic fixture define, installer, signing, publication, upload, production update or installation.'} | ConvertTo-Json -Depth 4 | Set-Content -LiteralPath (Join-Path $taskOutput 'build-identity.json') -Encoding UTF8
    [ordered]@{at=(Get-Date).ToString('o');commit=(git rev-parse HEAD);status=@(git status --porcelain=v1);unchangedDuringBuild=$true;source=$taskSourceAfter;classification='Exact pre/post-build hashes of tracked and untracked source inputs; not a clean-commit claim or release authorization.'} | ConvertTo-Json -Depth 5 | Set-Content -LiteralPath (Join-Path $taskOutput 'source-identity.json') -Encoding UTF8
    Write-Output 'Standard local Release layout only; no installer or release publication.'
} finally {Pop-Location}
