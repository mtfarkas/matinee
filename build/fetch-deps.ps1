<#
.SYNOPSIS
  Fetches the pinned build dependencies (libmpv and its source archives) into lib/.

.DESCRIPTION
  Runs in Windows PowerShell 5.1 and in PowerShell 7, on Windows, macOS and Linux. Reads build/deps.json, the single pin:
  for the chosen platform, every file and archive is taken from the repository's dependency release, checked against its
  SHA-256, and put where the build expects it. Files already in place with the right hash are left alone, so a second
  run (or a warm CI cache) does nothing. Nothing is written to its final place before it is verified.

  Downloads use `gh release download` when gh is on PATH (it works while the repository is private; CI sets GH_TOKEN),
  otherwise plain HTTPS. -AssetsDir takes the assets from a local folder instead.

.EXAMPLE
  .\build\fetch-deps.ps1
#>
param(
    [string] $Platform = 'win-x64',
    [string] $Manifest,
    [string] $Root,
    [string] $AssetsDir,
    # Where release assets are served over HTTPS (tests point it at a local server).
    [string] $DownloadBase = 'https://github.com'
)
$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest

$repo = Split-Path -Parent $PSScriptRoot
if (-not $Root) { $Root = $repo }
if (-not $Manifest) { $Manifest = Join-Path $repo 'build/deps.json' }
$Root = [System.IO.Path]::GetFullPath($Root)

function Fail([string] $reason) { throw "fetch-deps failed: $reason" }

function Get-Sha256([string] $path) { (Get-FileHash -LiteralPath $path -Algorithm SHA256).Hash.ToLowerInvariant() }

function Test-Pinned([string] $path, [string] $sha256) {
    (Test-Path -LiteralPath $path -PathType Leaf) -and ((Get-Sha256 $path) -eq $sha256)
}

function Resolve-Target([string] $relative) { [System.IO.Path]::GetFullPath((Join-Path $Root $relative)) }

function Find-Tool([string] $name) {
    $command = Get-Command $name -CommandType Application -ErrorAction SilentlyContinue | Select-Object -First 1
    if ($command) { $command.Source } else { $null }
}

# Copies a verified file into place: to a temp name beside the target first, so the target is never half-written.
function Install-File([string] $from, [string] $to) {
    $dir = Split-Path -Parent $to
    New-Item -ItemType Directory -Force -Path $dir | Out-Null
    $temp = "$to.fetch-tmp"
    [System.IO.File]::Copy($from, $temp, $true)
    if (Test-Path -LiteralPath $to) { Remove-Item -LiteralPath $to -Force }
    [System.IO.File]::Move($temp, $to)
}

# Extracts an archive (.7z included). Windows' own tar.exe is bsdtar, which reads .7z; Git's GNU tar can't, so it's named
# by path. Elsewhere bsdtar from PATH (macOS ships it), then 7z.
function Expand-Archive7([string] $archive, [string] $destination) {
    $tar = $null
    if ([System.Environment]::OSVersion.Platform -eq [System.PlatformID]::Win32NT) {
        $candidate = Join-Path $env:SystemRoot 'System32\tar.exe'
        if (Test-Path -LiteralPath $candidate) { $tar = $candidate }
    }
    else {
        $tar = Find-Tool 'bsdtar'
    }
    if ($tar) {
        & $tar -xf $archive -C $destination
        if ($LASTEXITCODE -ne 0) { Fail "$tar could not extract $archive (exit $LASTEXITCODE)" }
        return
    }
    $sevenZip = Find-Tool '7z'
    if ($sevenZip) {
        & $sevenZip x -y "-o$destination" $archive | Out-Null
        if ($LASTEXITCODE -ne 0) { Fail "7z could not extract $archive (exit $LASTEXITCODE)" }
        return
    }
    Fail "no bsdtar or 7z to extract $archive"
}

try {
    if (-not (Test-Path -LiteralPath $Manifest)) { Fail "no manifest at $Manifest" }
    $deps = Get-Content -LiteralPath $Manifest -Raw | ConvertFrom-Json
    if (-not ($deps.platforms.PSObject.Properties.Name -contains $Platform)) { Fail "$Manifest has no platform '$Platform'" }
    $pin = $deps.platforms.$Platform
    $download = Join-Path $Root 'lib/mpv/_download'

    # The verified local copy of a release asset, fetched when it's missing or its hash is wrong.
    function Get-Asset([string] $name, [string] $sha256) {
        $cached = Join-Path $download $name
        if (Test-Pinned $cached $sha256) { return $cached }
        New-Item -ItemType Directory -Force -Path $download | Out-Null
        if (Test-Path -LiteralPath $cached) { Remove-Item -LiteralPath $cached -Force }

        if ($AssetsDir) {
            $source = Join-Path $AssetsDir $name
            if (-not (Test-Path -LiteralPath $source)) { Fail "$name is not in $AssetsDir" }
            Copy-Item -LiteralPath $source -Destination $cached
        }
        else {
            # gh first (it can read a private repository's releases); when it's missing, signed out or fails, HTTPS.
            $viaGh = $false
            if (Find-Tool 'gh') {
                Write-Host "downloading $name from $($deps.repository) release $($pin.release)"
                & gh release download $pin.release -R $deps.repository -p $name -D $download --clobber | Out-Host
                if ($LASTEXITCODE -eq 0 -and (Test-Path -LiteralPath $cached)) { $viaGh = $true }
                else {
                    Write-Host "gh could not download $name (exit $LASTEXITCODE); trying HTTPS"
                    if (Test-Path -LiteralPath $cached) { Remove-Item -LiteralPath $cached -Force }
                }
            }
            if (-not $viaGh) {
                $url = "$DownloadBase/$($deps.repository)/releases/download/$($pin.release)/$name"
                Write-Host "downloading $url"
                try { Invoke-WebRequest -Uri $url -OutFile $cached -UseBasicParsing }
                catch { Fail "could not download $name from ${url}: $($_.Exception.Message)" }
            }
        }

        if (-not (Test-Path -LiteralPath $cached)) { Fail "$name was not downloaded" }
        $actual = Get-Sha256 $cached
        if ($actual -ne $sha256) {
            Remove-Item -LiteralPath $cached -Force
            Fail "$name has sha256 $actual, expected the pinned $sha256"
        }
        return $cached
    }

    foreach ($file in @($pin.files)) {
        $to = Resolve-Target $file.to
        if (Test-Pinned $to $file.sha256) { continue }
        Install-File (Get-Asset $file.name $file.sha256) $to
        Write-Host "fetched $($file.to)"
    }

    foreach ($archive in @($pin.archives)) {
        $missing = @($archive.extract | Where-Object { -not (Test-Pinned (Resolve-Target $_.to) $_.sha256) })
        if ($missing.Count -eq 0) { continue }
        $local = Get-Asset $archive.name $archive.sha256
        $temp = Join-Path $Root "lib/.fetch-$([guid]::NewGuid().ToString('N'))"
        try {
            New-Item -ItemType Directory -Force -Path $temp | Out-Null
            Expand-Archive7 $local $temp
            foreach ($entry in $missing) {
                $extracted = Join-Path $temp $entry.path
                if (-not (Test-Path -LiteralPath $extracted -PathType Leaf)) { Fail "$($entry.path) is not in $($archive.name)" }
                $actual = Get-Sha256 $extracted
                if ($actual -ne $entry.sha256) { Fail "$($entry.path) in $($archive.name) has sha256 $actual, expected the pinned $($entry.sha256)" }
                Install-File $extracted (Resolve-Target $entry.to)
                Write-Host "fetched $($entry.to)"
            }
        }
        finally {
            if (Test-Path -LiteralPath $temp) { Remove-Item -LiteralPath $temp -Recurse -Force }
        }
    }
    Write-Host "dependencies for $Platform are in place"
}
catch {
    Write-Host $_.Exception.Message -ForegroundColor Red
    exit 1
}
