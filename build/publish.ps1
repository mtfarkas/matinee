<#
.SYNOPSIS
  Builds the portable Windows package: a self-contained, ReadyToRun win-x64 folder and its zip.

.DESCRIPTION
  Runs in Windows PowerShell 5.1 and in PowerShell 7. Needs only the .NET SDK. Writes
  artifacts/publish/Matinee/ and artifacts/Matinee-<version>-win-x64.zip, then checks the result:
  the exe and the pinned libmpv are there, no debug symbols or diagnostics files, the GPL text is
  included, and the libmpv source copy for this build is kept (see THIRD-PARTY-NOTICES.md).
#>
$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest

$repo = Split-Path -Parent $PSScriptRoot
$pinnedLibmpvSha256 = '88504ee5560942a955405e99dfb5971368e4cf851321f36565bf2a667271db1b'
$sourceArchives = @('mpv-bcde6b93cc.tar.gz', 'mpv-winbuild-cmake-20261111.tar.gz')

function Fail([string] $reason) {
    Write-Host "publish failed: $reason" -ForegroundColor Red
    exit 1
}

Push-Location $repo
try {
    # The first <Version> element anywhere in the project (a PropertyGroup pipeline breaks on groups without one under
    # StrictMode).
    $versionNode = Select-Xml -Path 'src/Matinee.App/Matinee.App.csproj' -XPath '//Version' | Select-Object -First 1
    $version = if ($versionNode) { $versionNode.Node.InnerText.Trim() } else { $null }
    if (-not $version) { Fail 'no <Version> in src/Matinee.App/Matinee.App.csproj' }

    $out = Join-Path $repo 'artifacts/publish/Matinee'
    if (Test-Path $out) { Remove-Item $out -Recurse -Force }

    & dotnet publish 'src/Matinee.App/Matinee.App.csproj' -c Release -r win-x64 --self-contained true `
        -p:PublishReadyToRun=true -p:DebugType=none -o $out
    if ($LASTEXITCODE -ne 0) { Fail "dotnet publish exited with $LASTEXITCODE" }

    # DebugType=none covers our assemblies, so none of our symbols may be here; SkiaSharp and HarfBuzzSharp ship native
    # .pdb files of their own, which are removed.
    $ours = @(Get-ChildItem $out -Recurse -Filter 'Matinee*.pdb')
    if ($ours.Count -gt 0) { Fail "our debug symbols in the package: $($ours.Name -join ', ')" }
    Get-ChildItem $out -Recurse -Filter '*.pdb' | Remove-Item -Force

    foreach ($file in 'LICENSE', 'THIRD-PARTY-NOTICES.md', 'COPYING.GPL.txt', 'README.md') {
        if (-not (Test-Path $file)) { Fail "$file is missing from the repository" }
        Copy-Item $file $out
    }
    Copy-Item 'licenses' (Join-Path $out 'licenses') -Recurse

    # Checks.
    if (-not (Test-Path (Join-Path $out 'Matinee.exe'))) { Fail 'Matinee.exe is missing' }
    $libmpv = Join-Path $out 'libmpv-2.dll'
    if (-not (Test-Path $libmpv)) { Fail 'libmpv-2.dll is missing' }
    $hash = (Get-FileHash $libmpv -Algorithm SHA256).Hash.ToLowerInvariant()
    if ($hash -ne $pinnedLibmpvSha256) { Fail "libmpv-2.dll has sha256 $hash, expected the pinned $pinnedLibmpvSha256" }
    foreach ($name in 'mpv.log', 'trace.log', 'perf-probe.json') {
        if (@(Get-ChildItem $out -Recurse -Filter $name).Count -gt 0) { Fail "$name must not be in the package" }
    }

    # Every shipped DLL that isn't ours or the .NET runtime's must have a notice (its licence travels with it).
    $noticed = @{
        'Avalonia*.dll' = 'Avalonia'; 'av_libglesv2.dll' = 'ANGLE'; 'CommunityToolkit.Mvvm.dll' = 'CommunityToolkit.Mvvm'
        'SkiaSharp.dll' = 'SkiaSharp'; 'libSkiaSharp.dll' = 'Skia'; 'HarfBuzzSharp.dll' = 'HarfBuzzSharp'
        'libHarfBuzzSharp.dll' = 'HarfBuzz'; 'MicroCom.Runtime.dll' = 'MicroCom'; 'Tmds.DBus.Protocol.dll' = 'Tmds.DBus'
        'msquic.dll' = 'MsQuic'; 'libmpv-2.dll' = 'libmpv'
    }
    $notices = Get-Content 'THIRD-PARTY-NOTICES.md' -Raw
    $framework = '^(System\.|Microsoft\.|mscorlib|netstandard|WindowsBase|clr|coreclr|hostfxr|hostpolicy|mscordaccore|mscordbi|mscorrc|createdump|api-ms-|ucrtbase|Matinee)'
    foreach ($dll in Get-ChildItem $out -Filter '*.dll') {
        if ($dll.Name -match $framework) { continue }
        $component = $null
        foreach ($pattern in $noticed.Keys) { if ($dll.Name -like $pattern) { $component = $noticed[$pattern]; break } }
        if (-not $component) { Fail "$($dll.Name) ships without a third-party notice: add it to THIRD-PARTY-NOTICES.md and this script" }
        if ($notices -notmatch "(?m)^## $([regex]::Escape($component))\b") { Fail "THIRD-PARTY-NOTICES.md has no '## $component' section (for $($dll.Name))" }
    }
    if (-not (Test-Path (Join-Path $out 'licenses'))) { Fail 'the licenses folder is missing from the package' }

    $mpvDir = (& dotnet msbuild 'src/Matinee.Mpv/Matinee.Mpv.csproj' -getProperty:MpvDir)
    if ($LASTEXITCODE -ne 0 -or -not $mpvDir) { Fail 'could not read MpvDir from src/Matinee.Mpv' }
    $mpvDir = "$mpvDir".Trim()
    $sourceDir = Join-Path $mpvDir 'source'
    foreach ($archive in $sourceArchives) {
        if (-not (Test-Path (Join-Path $sourceDir $archive))) {
            Fail "Keep the libmpv source for this build next to the release: $archive is missing from $sourceDir (see THIRD-PARTY-NOTICES.md)."
        }
    }

    $zip = Join-Path $repo "artifacts/Matinee-$version-win-x64.zip"
    if (Test-Path $zip) { Remove-Item $zip -Force }
    # ZipFile, not Compress-Archive: Windows PowerShell 5.1's Compress-Archive writes backslashes into entry names.
    Add-Type -AssemblyName System.IO.Compression.FileSystem
    [System.IO.Compression.ZipFile]::CreateFromDirectory($out, $zip)
    $sizeMb = [math]::Round((Get-Item $zip).Length / 1MB, 1)
    Write-Host "$zip ($sizeMb MB)"
}
finally {
    Pop-Location
}
