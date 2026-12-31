$ErrorActionPreference = 'Stop'
$repo = Split-Path -Parent $PSScriptRoot
. (Join-Path $PSScriptRoot 'client-version.ps1')
$dotnet = (Get-Command dotnet -CommandType Application -ErrorAction Stop).Source

function Invoke-VersionMSBuild {
    param([string[]]$Arguments)
    $previousErrorAction = $ErrorActionPreference
    try {
        # Invalid/missing fixtures intentionally write to stderr and exit nonzero.
        # PS 5.1 must drain their diagnostics before we check that exit code.
        $ErrorActionPreference = 'Continue'
        $output = & $dotnet msbuild @Arguments 2>&1 | ForEach-Object { $_.ToString() } | Out-String
        $exitCode = $LASTEXITCODE
    }
    finally { $ErrorActionPreference = $previousErrorAction }
    [pscustomobject]@{ Output = $output; ExitCode = $exitCode }
}

$work = Join-Path ([IO.Path]::GetTempPath()) ('jnd-version-' + [Guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory -Path $work | Out-Null
try {
    $probe = Join-Path $work 'version.proj'
    $props = [Security.SecurityElement]::Escape((Join-Path $repo 'Directory.Build.props'))
    [IO.File]::WriteAllText($probe, "<Project><Import Project=`"$props`" /></Project>")
    $cases = @(
        @{Value='1.0.4';Valid=$true},
        @{Value='1.0.4.0';Valid=$true},
        @{Value='1.0.5.1';Valid=$true},
        @{Value='1.0.5.1Beta2';Valid=$true},
        @{Value='2.3.4Beta';Valid=$true},
        @{Value='2.3.4Beta12';Valid=$true},
        @{Value='2.3.4Dev';Valid=$true},
        @{Value='2.3.4Dev8';Valid=$true},
        @{Value='';Valid=$false},
        @{Value='v1.0.4';Valid=$false},
        @{Value='1.0.4-rc1';Valid=$false},
        @{Value=' 1.0.4 ';Valid=$false},
        @{Value='1.0.4Beta-2';Valid=$false}
    )
    $paths = @((Join-Path $repo 'version.props'))
    foreach ($case in $cases) {
        $path = Join-Path $work ("version-{0}.props" -f $paths.Count)
        [IO.File]::WriteAllText($path, "<Project><PropertyGroup><CSharpClientVersion>$($case.Value)</CSharpClientVersion></PropertyGroup></Project>")
        $paths += $path
    }
    for ($i = 0; $i -lt $paths.Count; $i++) {
        $valid = if ($i -eq 0) { $true } else { $cases[$i - 1].Valid }
        $parsed = $null; $parseError = $null
        try { $parsed = Get-CSharpClientVersion -Path $paths[$i] } catch { $parseError = $_ }
        if (($null -eq $parseError) -ne $valid) { throw "PowerShell version validation mismatch: $($paths[$i])" }
        $result = Invoke-VersionMSBuild -Arguments @($probe, '-nologo', '-v:quiet', '-t:ValidateCSharpClientVersion', "-p:CSharpClientVersionFile=$($paths[$i])", '-getProperty:CSharpClientVersion,Version,AssemblyVersion,FileVersion,InformationalVersion')
        if (($result.ExitCode -eq 0) -ne $valid) { throw "MSBuild version validation mismatch: $($paths[$i]): $($result.Output)" }
        if ($valid) {
            $properties = ($result.Output | ConvertFrom-Json).Properties
            if ($properties.CSharpClientVersion -ne $parsed.Raw -or $properties.Version -ne $parsed.SemVer -or
                $properties.AssemblyVersion -ne $parsed.Assembly -or $properties.FileVersion -ne $parsed.Assembly -or
                $properties.InformationalVersion -ne $parsed.Raw) { throw "MSBuild/PowerShell version mapping mismatch: $($result.Output)" }
        }
    }
    $missing = Join-Path $work 'missing.props'
    $missingRejected = $false
    try { Get-CSharpClientVersion -Path $missing | Out-Null } catch { $missingRejected = $true }
    if (-not $missingRejected) { throw 'Missing version.props was accepted.' }
    $result = Invoke-VersionMSBuild -Arguments @($probe, '-nologo', '-v:quiet', '-t:ValidateCSharpClientVersion', "-p:CSharpClientVersionFile=$missing")
    if ($result.ExitCode -eq 0) { throw 'MSBuild accepted missing version.props.' }
    Write-Output "CLIENT_VERSION_PASSED current version plus $($cases.Count) stable/prerelease/invalid cases; missing file rejected; MSBuild and PowerShell agree."
}
finally {
    # Only remove the exact temporary child created by this test.
    $resolved = [IO.Path]::GetFullPath($work)
    if ((Split-Path -Parent $resolved) -ne [IO.Path]::GetTempPath().TrimEnd('\','/') -or
        (Split-Path -Leaf $resolved) -notlike 'jnd-version-*') { throw 'Unexpected version test path.' }
    Remove-Item -LiteralPath $resolved -Recurse -Force
}
