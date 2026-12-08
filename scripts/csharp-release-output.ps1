# Build output is promoted by same-volume directory renames, never recursive
# deletion. A rejected candidate must not destroy the last runnable release.
function Assert-ReleasePathWithoutLinks {
    param([Parameter(Mandatory = $true)][string]$Path)
    $current = [IO.Path]::GetFullPath($Path)
    while ($current) {
        if ((Test-Path -LiteralPath $current) -and
            ((Get-Item -LiteralPath $current -Force).Attributes -band [IO.FileAttributes]::ReparsePoint)) {
            throw "Release paths cannot contain links: $current"
        }
        $current = Split-Path -Parent $current
    }
}

function Enter-CSharpBuildLock {
    param([Parameter(Mandatory = $true)][string]$Workspace)
    $artifacts = Join-Path ([IO.Path]::GetFullPath($Workspace)) 'artifacts'
    Assert-ReleasePathWithoutLinks $artifacts
    [void][IO.Directory]::CreateDirectory($artifacts)
    $lockPath = Join-Path $artifacts 'csharp-build.lock'
    Assert-ReleasePathWithoutLinks $lockPath
    try {
        return [IO.File]::Open($lockPath, [IO.FileMode]::OpenOrCreate, [IO.FileAccess]::ReadWrite, [IO.FileShare]::None)
    }
    catch {
        $cause = $_.Exception.GetBaseException()
        if (($cause.HResult -band 0xffff) -in @(32, 33)) {
            throw "Another C# build is using this workspace. Wait for it to finish before rebuilding. Lock: $lockPath"
        }
        throw "Cannot acquire the C# build lock: $lockPath. $($cause.Message)"
    }
}

function Assert-ReleaseTreeWithoutLinks {
    param([Parameter(Mandatory = $true)][string]$Directory)
    Assert-ReleasePathWithoutLinks $Directory
    $pending = [Collections.Generic.Stack[IO.DirectoryInfo]]::new()
    $pending.Push([IO.DirectoryInfo]::new($Directory))
    while ($pending.Count) {
        foreach ($entry in $pending.Pop().EnumerateFileSystemInfos()) {
            if ($entry.Attributes -band [IO.FileAttributes]::ReparsePoint) {
                throw "Release directories cannot contain links: $($entry.FullName)"
            }
            if ($entry -is [IO.DirectoryInfo]) { $pending.Push($entry) }
        }
    }
}

function Move-ReleaseOutputDirectory {
    param([string]$Source, [string]$Destination)
    [IO.Directory]::Move($Source, $Destination)
}

function Publish-CSharpReleaseDirectory {
    [CmdletBinding()]
    param(
        [Parameter(Mandatory = $true)][string]$Workspace,
        [Parameter(Mandatory = $true)][string]$Candidate,
        [Parameter(Mandatory = $true)][scriptblock]$Validate
    )
    $root = [IO.Path]::GetFullPath($Workspace).TrimEnd('\', '/')
    $source = [IO.Path]::GetFullPath($Candidate).TrimEnd('\', '/')
    $stagingRoot = Join-Path $root 'artifacts\release-staging'
    $destination = Join-Path $root 'dist-win-x64'
    if ((Split-Path -Parent $source) -ne $stagingRoot -or
        (Split-Path -Leaf $source) -notmatch '^[a-fA-F0-9]{32}$') {
        throw "Candidate must be a generated child of the workspace release-staging directory: $source"
    }
    if (-not (Test-Path -LiteralPath $source -PathType Container)) { throw "Candidate is missing: $source" }
    Assert-ReleaseTreeWithoutLinks $source
    if (-not (Test-Path -LiteralPath (Join-Path $source 'release-manifest.json') -PathType Leaf)) {
        throw 'Candidate release manifest is missing. Existing output was preserved.'
    }
    # Validation includes the native archive and complete release manifest.
    & $Validate $source | Out-Host
    Assert-ReleasePathWithoutLinks $destination
    if (Test-Path -LiteralPath $destination) {
        if (-not (Test-Path -LiteralPath $destination -PathType Container)) {
            throw "Release output is not a directory: $destination"
        }
        Assert-ReleaseTreeWithoutLinks $destination
        Assert-ReleaseDirectoryUnlocked -Directory $destination
    }
    $backupRoot = Join-Path $root 'artifacts\release-backups'
    Assert-ReleasePathWithoutLinks $backupRoot
    [void][IO.Directory]::CreateDirectory($backupRoot)
    $backup = Join-Path $backupRoot ([Guid]::NewGuid().ToString('N'))
    $previousMoved = $false
    if (Test-Path -LiteralPath $destination) {
        Move-ReleaseOutputDirectory $destination $backup
        $previousMoved = $true
    }
    try {
        Move-ReleaseOutputDirectory $source $destination
    }
    catch {
        $promotionFailure = $_.Exception.Message
        if ($previousMoved) {
            try { Move-ReleaseOutputDirectory $backup $destination }
            catch {
                throw "Release promotion failed: $promotionFailure. Previous output is safe at $backup; automatic rollback failed: $($_.Exception.Message)"
            }
        }
        throw "Release promotion failed; previous output was preserved. $promotionFailure"
    }
    # Keep the exact previous directory recoverable, including on later ZIP or
    # installer failures. No user program is killed and no old file is deleted.
    [pscustomobject]@{ Directory = $destination; Backup = $(if ($previousMoved) { $backup } else { $null }) }
}
