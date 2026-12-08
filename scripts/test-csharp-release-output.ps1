$ErrorActionPreference = 'Stop'
. (Join-Path $PSScriptRoot 'csharp-build-diagnostics.ps1')
. (Join-Path $PSScriptRoot 'csharp-release-output.ps1')
$testRoot = Join-Path (Split-Path -Parent $PSScriptRoot) ('artifacts\release-output-tests\' + [Guid]::NewGuid().ToString('N'))
[void][IO.Directory]::CreateDirectory($testRoot)
$script:releaseCases = 0

function New-ReleaseFixture {
    $root = Join-Path $testRoot ([Guid]::NewGuid().ToString('N'))
    $candidate = Join-Path $root ('artifacts\release-staging\' + [Guid]::NewGuid().ToString('N'))
    $dist = Join-Path $root 'dist-win-x64'
    [void][IO.Directory]::CreateDirectory($candidate)
    [void][IO.Directory]::CreateDirectory($dist)
    [IO.File]::WriteAllText((Join-Path $candidate 'release-manifest.json'), '{}')
    [IO.File]::WriteAllText((Join-Path $candidate 'client.dll'), 'new')
    [IO.File]::WriteAllText((Join-Path $dist 'client.dll'), 'old')
    [IO.File]::WriteAllText((Join-Path $dist 'keep.txt'), 'old companion')
    [pscustomobject]@{ Root = $root; Candidate = $candidate; Dist = $dist }
}

function Assert-ReleaseRejected {
    param([scriptblock]$Action, [string]$Expected, [string]$Name)
    $message = $null
    try { & $Action | Out-Null } catch { $message = $_.Exception.Message }
    if ($null -eq $message -or $message -notmatch $Expected) { throw "Unexpected ${Name}: $message" }
    $script:releaseCases++
    Write-Host "PASS $Name"
}

function Assert-OldRelease {
    param($Fixture)
    if ([IO.File]::ReadAllText((Join-Path $Fixture.Dist 'client.dll')) -ne 'old' -or
        [IO.File]::ReadAllText((Join-Path $Fixture.Dist 'keep.txt')) -ne 'old companion') {
        throw 'Previous release was modified by a failed promotion.'
    }
}

# These fixtures test promotion mechanics, not manifest parsing. The production
# callback invokes the real packager; C# tests cover hashes and permitted files.
$validate = { param($directory)
    if ([IO.File]::ReadAllText((Join-Path $directory 'client.dll')) -ne 'new') { throw 'Invalid candidate fixture.' }
}
$fixture = New-ReleaseFixture
$locked = [IO.File]::Open((Join-Path $fixture.Dist 'client.dll'), [IO.FileMode]::Open, [IO.FileAccess]::Read, [IO.FileShare]::Read)
try {
    Assert-ReleaseRejected { Publish-CSharpReleaseDirectory $fixture.Root $fixture.Candidate $validate } 'output is in use.*OS error 32' 'LockedReleasePreserved'
    Assert-OldRelease $fixture
}
finally { $locked.Dispose() }

$attributes = [IO.File]::GetAttributes((Join-Path $fixture.Dist 'client.dll'))
try {
    [IO.File]::SetAttributes((Join-Path $fixture.Dist 'client.dll'), ($attributes -bor [IO.FileAttributes]::ReadOnly))
    Assert-ReleaseDirectoryUnlocked $fixture.Dist
    $script:releaseCases++; Write-Host 'PASS ReadOnlyFileIsNotALiveLock'
}
finally { [IO.File]::SetAttributes((Join-Path $fixture.Dist 'client.dll'), $attributes) }

$promotion = Publish-CSharpReleaseDirectory $fixture.Root $fixture.Candidate $validate
if ([IO.File]::ReadAllText((Join-Path $promotion.Directory 'client.dll')) -ne 'new' -or
    [IO.File]::ReadAllText((Join-Path $promotion.Backup 'client.dll')) -ne 'old' -or
    -not (Test-Path -LiteralPath (Join-Path $promotion.Backup 'keep.txt'))) { throw 'Successful promotion lost old/new output.' }
$script:releaseCases++; Write-Host 'PASS ValidatedCandidatePromotedWithRecoverableBackup'

$fixture = New-ReleaseFixture
Assert-ReleaseRejected {
    Publish-CSharpReleaseDirectory $fixture.Root $fixture.Candidate { throw 'invalid manifest fixture' }
} 'invalid manifest fixture' 'ValidationFailurePreservesOldDirectory'
Assert-OldRelease $fixture

# A missing marker and an outside path must be rejected before any rename.
Move-Item -LiteralPath (Join-Path $fixture.Candidate 'release-manifest.json') -Destination (Join-Path $fixture.Candidate 'manifest.fixture')
Assert-ReleaseRejected { Publish-CSharpReleaseDirectory $fixture.Root $fixture.Candidate $validate } 'manifest is missing' 'MissingManifestPreservesOldDirectory'
Assert-OldRelease $fixture
Assert-ReleaseRejected { Publish-CSharpReleaseDirectory $fixture.Root $fixture.Dist $validate } 'generated child' 'OutsideCandidateRejected'
Assert-OldRelease $fixture

$fixture = New-ReleaseFixture
$originalMove = (Get-Item Function:\Move-ReleaseOutputDirectory).ScriptBlock
$script:failingCandidate = $fixture.Candidate
try {
    function Move-ReleaseOutputDirectory {
        param([string]$Source, [string]$Destination)
        if ($Source -eq $script:failingCandidate) { throw 'injected promotion I/O failure' }
        [IO.Directory]::Move($Source, $Destination)
    }
    Assert-ReleaseRejected { Publish-CSharpReleaseDirectory $fixture.Root $fixture.Candidate $validate } 'promotion failed; previous output was preserved' 'PromotionFailureRollsBackOldDirectory'
    Assert-OldRelease $fixture
}
finally { Set-Item Function:\Move-ReleaseOutputDirectory -Value $originalMove }

$firstLock = Enter-CSharpBuildLock $fixture.Root
try {
    Assert-ReleaseRejected { Enter-CSharpBuildLock $fixture.Root } 'Another C# build' 'ConcurrentBuildRejected'
    $other = New-ReleaseFixture
    $otherLock = Enter-CSharpBuildLock $other.Root
    $otherLock.Dispose()
    $script:releaseCases++; Write-Host 'PASS SeparateWorkspaceBuildAllowed'
}
finally { $firstLock.Dispose() }
$releasedLock = Enter-CSharpBuildLock $fixture.Root
$releasedLock.Dispose()
$script:releaseCases++; Write-Host 'PASS BuildLockReleasedForNextRun'

$fixture = New-ReleaseFixture
$junction = Join-Path $fixture.Candidate 'linked'
New-Item -ItemType Junction -Path $junction -Target $fixture.Dist | Out-Null
Assert-ReleaseRejected { Publish-CSharpReleaseDirectory $fixture.Root $fixture.Candidate $validate } 'cannot contain links' 'LinkedCandidateRejectedWithoutTouchingTarget'
Assert-OldRelease $fixture
Write-Host "RELEASE_OUTPUT_OK cases=$script:releaseCases fixtures=$testRoot"
