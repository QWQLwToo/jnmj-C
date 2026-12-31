# Shared by the full release build, isolated package build, and validation scripts.
function Get-CSharpClientVersion {
    param([string]$Path = (Join-Path (Split-Path -Parent $PSScriptRoot) 'version.props'))
    if (-not (Test-Path -LiteralPath $Path -PathType Leaf)) { throw "Client version file missing: $Path" }
    $document = [xml][IO.File]::ReadAllText($Path)
    $nodes = $document.SelectNodes('/Project/PropertyGroup/CSharpClientVersion')
    if ($nodes.Count -ne 1) { throw 'version.props must contain exactly one CSharpClientVersion.' }
    $version = $nodes[0].InnerText
    if ($version -notmatch '^[0-9]+\.[0-9]+\.[0-9]+(\.[0-9]+)?((Beta|Dev)[0-9]*)?$') {
        throw "Invalid client version '$version'. Use x.y.z, x.y.z.r, or the corresponding Beta/Dev version in version.props."
    }
    $numeric = $version -replace '(Beta|Dev)[0-9]*$', ''
    $assembly = if ($numeric -match '^[0-9]+\.[0-9]+\.[0-9]+$') { "$numeric.0" } else { $numeric }
    $semVer = $version -replace '(?i)(\.0)?(Beta|Dev)([0-9]*)$', '-$2$3'
    [pscustomobject]@{
        Raw = $version
        Numeric = $numeric
        Assembly = $assembly
        SemVer = $semVer
    }
}
