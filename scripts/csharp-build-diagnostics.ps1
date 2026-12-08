function Assert-ReleaseDirectoryUnlocked {
    [CmdletBinding()]
    param([Parameter(Mandatory = $true)][string]$Directory)
    if (-not (Test-Path -LiteralPath $Directory -PathType Container)) { return }
    # Detect active diagnostic/client binaries before deleting any output. A
    # failed rebuild must not leave a partly removed candidate distribution.
    foreach ($file in Get-ChildItem -LiteralPath $Directory -Recurse -File) {
        $handle = $null
        try {
            $handle = [IO.File]::Open($file.FullName, [IO.FileMode]::Open, [IO.FileAccess]::ReadWrite, [IO.FileShare]::None)
        }
        catch {
            throw "Release output is in use or not writable: $($file.FullName). Close clients/test processes using this directory before rebuilding. Existing output was preserved."
        }
        finally { if ($null -ne $handle) { $handle.Dispose() } }
    }
}

function Invoke-InnoSetupChecked {
    [CmdletBinding()]
    param(
        [Parameter(Mandatory = $true)][string]$Compiler,
        [Parameter(Mandatory = $true)][string]$Script,
        [string[]]$CompilerArguments = @()
    )

    if (-not (Test-Path -LiteralPath $Compiler -PathType Leaf)) {
        throw "Inno Setup compiler not found: $Compiler"
    }
    if (-not (Test-Path -LiteralPath $Script -PathType Leaf)) {
        throw "Inno Setup script not found: $Script"
    }

    $diagnostics = [Collections.Generic.List[string]]::new()
    $invalidDiagnostics = [Collections.Generic.List[string]]::new()
    # Drain both native streams, retaining the complete output even on compiler
    # failure. PowerShell 5.1 otherwise turns stderr into a terminating error.
    $previousErrorAction = $ErrorActionPreference
    try {
        $ErrorActionPreference = 'Continue'
        & $Compiler --messages-jsonl @CompilerArguments $Script 2>&1 | ForEach-Object {
            $line = $_.ToString()
            Write-Host $line
            if ($line.TrimStart().StartsWith('{')) {
                try {
                    $entry = $line | ConvertFrom-Json -ErrorAction Stop
                    if ($entry.severity -in @('warning', 'error', 'fatal')) {
                        $diagnostics.Add([string]$entry.message)
                    }
                }
                catch { $invalidDiagnostics.Add($line) }
            }
        }
        $compilerExitCode = $LASTEXITCODE
    }
    finally { $ErrorActionPreference = $previousErrorAction }

    if ($compilerExitCode -ne 0) {
        throw "Inno Setup compilation failed (exit $compilerExitCode). See compiler diagnostics above."
    }
    if ($invalidDiagnostics.Count -gt 0) {
        throw "Inno Setup emitted invalid structured diagnostics: $($invalidDiagnostics -join [Environment]::NewLine)"
    }
    if ($diagnostics.Count -gt 0) {
        throw "Inno Setup release blocked by diagnostics: $($diagnostics -join [Environment]::NewLine)"
    }
}
