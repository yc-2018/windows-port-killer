param(
    [Parameter(Mandatory = $true)][string]$Exe,
    [Parameter(Mandatory = $true)][string]$Out,
    [string]$ArgsLine = ''
)

Add-Type -AssemblyName System.Drawing
Add-Type @"
using System;
using System.Runtime.InteropServices;
public class DpiAware {
    [DllImport("user32.dll")] public static extern bool SetProcessDpiAwarenessContext(IntPtr v);
    [DllImport("shcore.dll")] public static extern int SetProcessDpiAwareness(int a);
}
"@
# The capture process intentionally stays DPI-unaware so that PrintWindow
# renders the window in logical (virtualized) pixels - exactly the layout
# the user sees. Do not enable DPI awareness here.
Add-Type @"
using System;
using System.Runtime.InteropServices;
public class WinCap {
    [StructLayout(LayoutKind.Sequential)] public struct RECT { public int Left, Top, Right, Bottom; }
    [DllImport("user32.dll")] public static extern bool GetWindowRect(IntPtr h, out RECT r);
    [DllImport("user32.dll")] public static extern bool PrintWindow(IntPtr h, IntPtr hdc, uint flags);
    [DllImport("user32.dll")] public static extern bool SetForegroundWindow(IntPtr h);
    [DllImport("user32.dll")] public static extern bool ShowWindow(IntPtr h, int n);
    [DllImport("user32.dll")] public static extern uint GetDpiForWindow(IntPtr h);
    [DllImport("user32.dll")] public static extern bool GetClientRect(IntPtr h, out RECT r);
}
"@

$psi = New-Object System.Diagnostics.ProcessStartInfo
$psi.FileName = $Exe
if ($ArgsLine -ne '') { $psi.Arguments = $ArgsLine }
$psi.UseShellExecute = $false
$p = [System.Diagnostics.Process]::Start($psi)

for ($i = 0; $i -lt 60; $i++) {
    Start-Sleep -Milliseconds 250
    $p.Refresh()
    if ($p.MainWindowHandle -ne [IntPtr]::Zero) { break }
}
if ($p.MainWindowHandle -eq [IntPtr]::Zero) { Write-Output 'no window'; $p.Kill(); exit 1 }

[WinCap]::ShowWindow($p.MainWindowHandle, 1) | Out-Null   # SW_NORMAL
Start-Sleep -Milliseconds 900
[WinCap]::SetForegroundWindow($p.MainWindowHandle) | Out-Null
Start-Sleep -Milliseconds 600

$r = New-Object WinCap+RECT
[WinCap]::GetWindowRect($p.MainWindowHandle, [ref]$r) | Out-Null
$c = New-Object WinCap+RECT
[WinCap]::GetClientRect($p.MainWindowHandle, [ref]$c) | Out-Null
$dpi = [WinCap]::GetDpiForWindow($p.MainWindowHandle)
if ($dpi -le 0) { $dpi = 96 }
Write-Output "window: $(($r.Right-$r.Left))x$(($r.Bottom-$r.Top)) client: $($c.Right)x$($c.Bottom) dpi=$dpi"

# Render the window itself (works even when it is behind other windows)
$w = $r.Right - $r.Left
$h = $r.Bottom - $r.Top
$bmp = New-Object System.Drawing.Bitmap($w, $h)
$g = [System.Drawing.Graphics]::FromImage($bmp)
$hdc = $g.GetHdc()
[WinCap]::PrintWindow($p.MainWindowHandle, $hdc, 2) | Out-Null
$g.ReleaseHdc($hdc)
$g.Dispose()
$bmp.Save($Out, [System.Drawing.Imaging.ImageFormat]::Png)
$bmp.Dispose()
$p.Kill()
Write-Output "saved: $Out"
