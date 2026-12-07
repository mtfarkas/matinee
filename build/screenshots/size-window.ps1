<#
.SYNOPSIS
    Sizes the throwaway Matinee's window so a window capture (Alt+PrtScn) comes out at exactly -Width x -Height pixels.

.DESCRIPTION
    Only touches Matinee windows run from this repository's build output (the screenshot lab's throwaway instance),
    never an installed Matinee. Sizes the visible frame: Windows adds invisible resize borders around a window, which a
    window capture leaves out.

.EXAMPLE
    .\size-window.ps1
#>
param(
    [int] $Width = 1600,
    [int] $Height = 1000
)

$ErrorActionPreference = 'Stop'
Set-StrictMode -Version 3.0

if (-not ('MatineeLab.Window' -as [type])) {
    Add-Type -Namespace MatineeLab -Name Window -MemberDefinition @'
public struct RECT { public int Left, Top, Right, Bottom; }
[DllImport("user32.dll")] public static extern bool GetWindowRect(IntPtr hWnd, out RECT rect);
[DllImport("user32.dll")] public static extern bool ShowWindow(IntPtr hWnd, int cmd);
[DllImport("user32.dll")] public static extern bool SetWindowPos(IntPtr hWnd, IntPtr after, int x, int y, int cx, int cy, uint flags);
[DllImport("dwmapi.dll")] public static extern int DwmGetWindowAttribute(IntPtr hWnd, int attribute, out RECT rect, int size);
'@
}

$repo = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..\..'))
$windows = @(Get-Process Matinee -ErrorAction SilentlyContinue | Where-Object {
        $_.MainWindowHandle -ne [IntPtr]::Zero -and $_.Path -and
        $_.Path.StartsWith($repo, [StringComparison]::OrdinalIgnoreCase)
    })
if ($windows.Count -eq 0) { throw "No Matinee from $repo is open. Start the lab's throwaway Matinee first (see README.md)." }

foreach ($process in $windows) {
    $handle = $process.MainWindowHandle
    [MatineeLab.Window]::ShowWindow($handle, 9) | Out-Null # SW_RESTORE: a maximized window can't be sized.
    $outer = New-Object MatineeLab.Window+RECT
    $visible = New-Object MatineeLab.Window+RECT
    [MatineeLab.Window]::GetWindowRect($handle, [ref]$outer) | Out-Null
    # DWMWA_EXTENDED_FRAME_BOUNDS (9): the frame without the invisible borders.
    [MatineeLab.Window]::DwmGetWindowAttribute($handle, 9, [ref]$visible, 16) | Out-Null
    $extraWidth = ($outer.Right - $outer.Left) - ($visible.Right - $visible.Left)
    $extraHeight = ($outer.Bottom - $outer.Top) - ($visible.Bottom - $visible.Top)
    # SWP_NOZORDER (4) | SWP_NOACTIVATE (16)
    [MatineeLab.Window]::SetWindowPos($handle, [IntPtr]::Zero, $outer.Left, $outer.Top,
        $Width + $extraWidth, $Height + $extraHeight, 20) | Out-Null
    [MatineeLab.Window]::DwmGetWindowAttribute($handle, 9, [ref]$visible, 16) | Out-Null
    Write-Host ('Matinee (pid {0}): {1}x{2}' -f $process.Id, ($visible.Right - $visible.Left), ($visible.Bottom - $visible.Top))
}
