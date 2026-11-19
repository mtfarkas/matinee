<#
.SYNOPSIS
  Appends the libmpv source note to a release body.

.DESCRIPTION
  Runs in Windows PowerShell 5.1 and in PowerShell 7. Reads the release body from -BodyFile (UTF-8) and writes it to
  -OutFile (UTF-8, no BOM) with one closing line pointing at the dependency release that holds the libmpv source, named
  in build/deps.json for -Platform. A body that already links that release is written back unchanged, so a rebuild
  doesn't add the line twice. The body's own lines and characters are kept as they are.
#>
param(
    [Parameter(Mandatory = $true)] [string] $BodyFile,
    [Parameter(Mandatory = $true)] [string] $OutFile,
    [string] $Manifest,
    [string] $Platform = 'win-x64'
)
$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest

try {
    if (-not $Manifest) { $Manifest = Join-Path (Split-Path -Parent $PSScriptRoot) 'build/deps.json' }
    $deps = Get-Content -LiteralPath $Manifest -Raw | ConvertFrom-Json
    if (-not ($deps.platforms.PSObject.Properties.Name -contains $Platform)) { throw "$Manifest has no platform '$Platform'" }
    $release = $deps.platforms.$Platform.release
    $url = "https://github.com/$($deps.repository)/releases/tag/$release"

    $utf8 = New-Object System.Text.UTF8Encoding($false)
    $body = [System.IO.File]::ReadAllText([System.IO.Path]::GetFullPath($BodyFile), $utf8)
    if ($body.Contains($url)) {
        $notes = $body
    }
    else {
        $note = "The libmpv in this package is GPL-3.0-or-later; its source is in the [$release]($url) release."
        $notes = $body.TrimEnd() + "`n`n" + $note + "`n"
    }
    [System.IO.File]::WriteAllText([System.IO.Path]::GetFullPath($OutFile), $notes, $utf8)
}
catch {
    Write-Host "release-notes failed: $($_.Exception.Message)" -ForegroundColor Red
    exit 1
}
