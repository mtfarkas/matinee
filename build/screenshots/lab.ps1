<#
.SYNOPSIS
    A throwaway Jellyfin server with a realistic-looking library, for taking Matinee's README screenshots.

.DESCRIPTION
    Builds a fake library from titles.json (every file a hard link to one video, so it costs no disk space), runs a
    pinned Jellyfin image in Podman on localhost, finishes Jellyfin's setup with a "demo" user, scans the library
    (Jellyfin fetches the real artwork and metadata from TMDB), and marks some items watched or half-watched so Home
    has Continue Watching and Next Up rows. Safe to run again. See README.md next to this script.

.EXAMPLE
    .\lab.ps1 -Source 'D:\videos\Sol Levante.mov' -LabRoot 'D:\matinee-screenshot-lab'

.EXAMPLE
    .\lab.ps1 -Remove -LabRoot 'D:\matinee-screenshot-lab'
#>
[CmdletBinding(DefaultParameterSetName = 'Up')]
param(
    [Parameter(Mandatory, ParameterSetName = 'Up')]
    [string] $Source,

    [Parameter(Mandatory, ParameterSetName = 'Remove')]
    [switch] $Remove,

    [string] $LabRoot = (Join-Path $env:LOCALAPPDATA 'matinee-screenshot-lab'),

    [Parameter(ParameterSetName = 'Up')]
    [int] $Port = 8096
)

$ErrorActionPreference = 'Stop'
Set-StrictMode -Version 3.0

$Image = 'docker.io/jellyfin/jellyfin:10.11.11'
$Container = 'matinee-screenshot-lab'
$ConfigVolume = 'matinee-screenshot-lab-config'
$CacheVolume = 'matinee-screenshot-lab-cache'
$Marker = '.matinee-screenshot-lab'
$UserName = 'demo'
$ClientHeader = 'MediaBrowser Client="Matinee screenshot lab", Device="lab", DeviceId="matinee-screenshot-lab", Version="1"'

if (-not ('MatineeLab.HardLink' -as [type])) {
    Add-Type -Namespace MatineeLab -Name HardLink -MemberDefinition @'
[DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
public static extern bool CreateHardLink(string lpFileName, string lpExistingFileName, IntPtr lpSecurityAttributes);
'@
}

function Find-Podman {
    $command = Get-Command podman -ErrorAction SilentlyContinue
    if ($command) { return $command.Source }
    $installed = Join-Path $env:LOCALAPPDATA 'Programs\Podman\podman.exe'
    if (Test-Path $installed) { return $installed }
    throw 'Podman is not installed (not on PATH, nor in %LOCALAPPDATA%\Programs\Podman).'
}

function Invoke-Podman {
    # Plain $args, no param block: an advanced function would read podman's own flags (-p, -v, -d) as PowerShell's.
    # Continue: Windows PowerShell 5.1 turns a native command's stderr (podman's pull progress) into a terminating
    # error under Stop; the exit code is what says whether it failed.
    $ErrorActionPreference = 'Continue'
    $output = & $script:Podman @args 2>&1 | ForEach-Object { "$_" }
    if ($LASTEXITCODE -ne 0) { throw "podman $($args -join ' ') failed: $($output -join "`n")" }
    $output
}

function Test-Podman {
    $ErrorActionPreference = 'Continue'
    & $script:Podman @args *> $null
    $LASTEXITCODE -eq 0
}

function Initialize-Podman {
    if (Test-Podman info) { return }
    Write-Host 'Starting the Podman machine...'
    Test-Podman machine start | Out-Null
    if (-not (Test-Podman info)) { throw 'The Podman machine did not start; run "podman machine start" and look at its error.' }
}

function Test-ContainerExists { Test-Podman container exists $Container }

function Remove-Lab {
    $script:Podman = Find-Podman
    Initialize-Podman
    if (Test-ContainerExists) { Invoke-Podman rm -f $Container | Out-Null }
    foreach ($volume in $ConfigVolume, $CacheVolume) {
        if (Test-Podman volume exists $volume) { Invoke-Podman volume rm -f $volume | Out-Null }
    }
    if (Test-Path $LabRoot) {
        if (-not (Test-Path (Join-Path $LabRoot $Marker))) {
            throw "$LabRoot is not a screenshot lab folder (no $Marker file); not deleting it."
        }
        # The library is hard links: deleting them leaves the source video alone.
        Remove-Item -LiteralPath $LabRoot -Recurse -Force
    }
    Write-Host 'Screenshot lab removed.'
}

function New-LabLink([string] $Path) {
    if (Test-Path -LiteralPath $Path) { return }
    New-Item -ItemType Directory -Force -Path ([IO.Path]::GetDirectoryName($Path)) | Out-Null
    # Not New-Item -ItemType HardLink: it reads its target as a wildcard pattern, so a source named with [brackets]
    # (common for release names) fails.
    if (-not [MatineeLab.HardLink]::CreateHardLink($Path, $script:SourcePath, [IntPtr]::Zero)) {
        throw "Could not link $Path to the source: $([ComponentModel.Win32Exception]::new([Runtime.InteropServices.Marshal]::GetLastWin32Error()).Message)"
    }
}

function Build-Library($titles) {
    $extension = [IO.Path]::GetExtension($script:SourcePath)
    $media = Join-Path $LabRoot 'media'
    foreach ($movie in $titles.movies) {
        $name = "$($movie.title) ($($movie.year))"
        New-LabLink (Join-Path $media "Movies\$name\$name$extension")
    }
    foreach ($show in $titles.shows) {
        $folder = Join-Path $media "Shows\$($show.title) ($($show.year))"
        for ($s = 1; $s -le $show.seasons.Count; $s++) {
            for ($e = 1; $e -le $show.seasons[$s - 1]; $e++) {
                $code = 'S{0:D2}E{1:D2}' -f $s, $e
                New-LabLink (Join-Path $folder ('Season {0:D2}\{1} {2}{3}' -f $s, $show.title, $code, $extension))
            }
        }
    }
}

function Start-Container {
    if (Test-ContainerExists) {
        Invoke-Podman start $Container | Out-Null
        return
    }
    Write-Host "Starting $Image..."
    Invoke-Podman run -d --name $Container -p "${Port}:8096" `
        -v "${ConfigVolume}:/config" -v "${CacheVolume}:/cache" `
        -v "$(Join-Path $LabRoot 'media'):/media:ro" $Image | Out-Null
}

function Invoke-Jellyfin([string] $Method, [string] $Path, $Body, [string] $Token) {
    $header = $ClientHeader
    if ($Token) { $header += ", Token=`"$Token`"" }
    $request = @{ Method = $Method; Uri = "$script:BaseUri$Path"; Headers = @{ Authorization = $header }; UseBasicParsing = $true }
    if ($null -ne $Body) {
        $request.Body = [Text.Encoding]::UTF8.GetBytes(($Body | ConvertTo-Json -Depth 5 -Compress))
        $request.ContentType = 'application/json'
    }
    # A fresh Jellyfin answers /System/Info/Public while it is still starting and returns 503 to the rest for a while.
    $deadline = (Get-Date).AddSeconds(120)
    while ($true) {
        try { return Invoke-RestMethod @request }
        catch {
            $response = $_.Exception.PSObject.Properties['Response']
            $starting = $response -and $response.Value -and [int]$response.Value.StatusCode -eq 503
            if (-not $starting -or (Get-Date) -gt $deadline) { throw }
            Start-Sleep -Seconds 2
        }
    }
}

function Wait-Server {
    $deadline = (Get-Date).AddSeconds(120)
    while ($true) {
        try { return Invoke-Jellyfin GET '/System/Info/Public' }
        catch {
            if ((Get-Date) -gt $deadline) { throw "Jellyfin did not answer on $script:BaseUri within 2 minutes." }
            Start-Sleep -Seconds 2
        }
    }
}

function Get-Password {
    $file = Join-Path $LabRoot 'demo-password.txt'
    if (Test-Path $file) { return (Get-Content -LiteralPath $file -Raw).Trim() }
    $alphabet = 'abcdefghijkmnopqrstuvwxyzABCDEFGHJKLMNPQRSTUVWXYZ23456789'.ToCharArray()
    $bytes = New-Object byte[] 16
    [Security.Cryptography.RandomNumberGenerator]::Create().GetBytes($bytes)
    $password = -join ($bytes | ForEach-Object { $alphabet[$_ % $alphabet.Length] })
    Set-Content -LiteralPath $file -Value $password -NoNewline
    $password
}

function Complete-Wizard([string] $Password) {
    Write-Host 'Finishing Jellyfin setup...'
    Invoke-Jellyfin POST '/Startup/Configuration' @{ UICulture = 'en-US'; MetadataCountryCode = 'US'; PreferredMetadataLanguage = 'en' } | Out-Null
    Invoke-Jellyfin GET '/Startup/User' | Out-Null
    Invoke-Jellyfin POST '/Startup/User' @{ Name = $UserName; Password = $Password } | Out-Null
    Invoke-Jellyfin POST '/Startup/RemoteAccess' @{ EnableRemoteAccess = $true; EnableAutomaticPortMapping = $false } | Out-Null
    Invoke-Jellyfin POST '/Startup/Complete' | Out-Null
}

function Add-Libraries([string] $Token) {
    # Assigned before use: Windows PowerShell 5.1 pipes Invoke-RestMethod's JSON array as one object.
    $folders = Invoke-Jellyfin GET '/Library/VirtualFolders' -Token $Token
    $existing = @($folders | ForEach-Object { $_.Name })
    $options = @{ LibraryOptions = @{ PreferredMetadataLanguage = 'en'; MetadataCountryCode = 'US' } }
    foreach ($library in @(@('Movies', 'movies', '/media/Movies'), @('Shows', 'tvshows', '/media/Shows'))) {
        if ($existing -contains $library[0]) { continue }
        $query = "?name=$($library[0])&collectionType=$($library[1])&paths=$([Uri]::EscapeDataString($library[2]))&refreshLibrary=false"
        Invoke-Jellyfin POST "/Library/VirtualFolders$query" $options -Token $Token | Out-Null
    }
}

function Invoke-Scan([string] $Token) {
    Write-Host 'Scanning the library (Jellyfin downloads artwork and metadata; a few minutes)...'
    $started = (Get-Date).ToUniversalTime()
    Invoke-Jellyfin POST '/Library/Refresh' -Token $Token | Out-Null
    $deadline = (Get-Date).AddMinutes(15)
    while ($true) {
        Start-Sleep -Seconds 3
        $tasks = Invoke-Jellyfin GET '/ScheduledTasks' -Token $Token
        $task = $tasks | Where-Object { $_.Key -eq 'RefreshLibrary' }
        if ($task.State -eq 'Running') {
            Write-Host ('  {0:N0} %' -f $task.CurrentProgressPercentage)
        }
        elseif ($task.PSObject.Properties['LastExecutionResult'] -and $task.LastExecutionResult -and
            ([datetime]$task.LastExecutionResult.EndTimeUtc).ToUniversalTime() -gt $started) {
            return
        }
        if ((Get-Date) -gt $deadline) { throw 'The library scan did not finish within 15 minutes.' }
    }
}

function Get-ItemsByFile([string] $Type, [string] $UserId, [string] $Token) {
    $items = (Invoke-Jellyfin GET "/Items?userId=$UserId&Recursive=true&IncludeItemTypes=$Type&Fields=Path" -Token $Token).Items
    $map = @{}
    foreach ($item in $items) { $map[[IO.Path]::GetFileNameWithoutExtension(($item.Path -split '/')[-1])] = $item }
    $map
}

function Set-Watched($item, [string] $UserId, [string] $Token) {
    Invoke-Jellyfin POST "/UserPlayedItems/$($item.Id)?userId=$UserId" -Token $Token | Out-Null
}

function Set-Resume($item, [string] $UserId, [string] $Token) {
    if (-not $item.PSObject.Properties['RunTimeTicks']) {
        Write-Warning "Jellyfin has no runtime for $($item.Name) (it could not read the video), so it gets no resume point."
        return
    }
    $ticks = [long]($item.RunTimeTicks * 0.4)
    $body = @{ PlaybackPositionTicks = $ticks; LastPlayedDate = (Get-Date).ToUniversalTime().ToString('o') }
    Invoke-Jellyfin POST "/UserItems/$($item.Id)/UserData?userId=$UserId" $body -Token $Token | Out-Null
}

function Set-States($titles, [string] $UserId, [string] $Token) {
    $movies = Get-ItemsByFile 'Movie' $UserId $Token
    foreach ($movie in $titles.movies) {
        $state = $movie.PSObject.Properties['state']
        if (-not $state) { continue }
        $item = $movies["$($movie.title) ($($movie.year))"]
        if (-not $item) { Write-Warning "Jellyfin has no movie for $($movie.title) ($($movie.year))."; continue }
        if ($state.Value -eq 'watched') { Set-Watched $item $UserId $Token } else { Set-Resume $item $UserId $Token }
    }
    $episodes = Get-ItemsByFile 'Episode' $UserId $Token
    foreach ($show in $titles.shows) {
        $through = $show.PSObject.Properties['watchedThrough']
        if ($through) {
            $last = [int]$through.Value.Substring(1, 2) * 100 + [int]$through.Value.Substring(4, 2)
            for ($s = 1; $s -le $show.seasons.Count; $s++) {
                for ($e = 1; $e -le $show.seasons[$s - 1] -and ($s * 100 + $e) -le $last; $e++) {
                    $key = '{0} S{1:D2}E{2:D2}' -f $show.title, $s, $e
                    if ($episodes[$key]) { Set-Watched $episodes[$key] $UserId $Token } else { Write-Warning "Jellyfin has no episode $key." }
                }
            }
        }
        $resume = $show.PSObject.Properties['resume']
        if ($resume) {
            $key = "$($show.title) $($resume.Value)"
            if ($episodes[$key]) { Set-Resume $episodes[$key] $UserId $Token } else { Write-Warning "Jellyfin has no episode $key." }
        }
    }
}

if ($Remove) {
    Remove-Lab
    return
}

$script:SourcePath = (Resolve-Path -LiteralPath $Source).ProviderPath
$labFull = [IO.Path]::GetFullPath($LabRoot)
if ((Split-Path -Qualifier $script:SourcePath) -ne (Split-Path -Qualifier $labFull)) {
    throw "The library is made of hard links to $script:SourcePath, which only work on the same drive. Pass -LabRoot on $(Split-Path -Qualifier $script:SourcePath), e.g. -LabRoot '$(Split-Path -Qualifier $script:SourcePath)\matinee-screenshot-lab'."
}
try {
    # Jellyfin can't read a file another program still has open for writing (a copy in progress, say): it would
    # scan every title without a runtime and with no audio or video streams.
    [IO.File]::Open($script:SourcePath, 'Open', 'Read', 'Read').Dispose()
}
catch {
    throw "Can't read $script:SourcePath; another program has it open (is it still being copied?). Try again when it's done."
}
$LabRoot = $labFull
$script:BaseUri = "http://localhost:$Port"
$titles = Get-Content -LiteralPath (Join-Path $PSScriptRoot 'titles.json') -Raw | ConvertFrom-Json

$script:Podman = Find-Podman
Initialize-Podman

New-Item -ItemType Directory -Force -Path $LabRoot | Out-Null
New-Item -ItemType File -Force -Path (Join-Path $LabRoot $Marker) | Out-Null
Build-Library $titles
Start-Container
$info = Wait-Server
$password = Get-Password
if (-not $info.StartupWizardCompleted) { Complete-Wizard $password }

$auth = Invoke-Jellyfin POST '/Users/AuthenticateByName' @{ Username = $UserName; Pw = $password }
Add-Libraries $auth.AccessToken
Invoke-Scan $auth.AccessToken
Set-States $titles $auth.User.Id $auth.AccessToken

Write-Host ''
Write-Host "Screenshot lab ready: http://localhost:$Port"
Write-Host "  user:     $UserName"
Write-Host "  password: in $(Join-Path $LabRoot 'demo-password.txt')"
