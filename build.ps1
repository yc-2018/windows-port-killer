# Build script: compiles a zero-dependency single-file Win32 exe using the
# .NET Framework compiler that ships with Windows.
# NOTE: keep this file pure ASCII (PS 5.1 reads .ps1 as ANSI when there is no BOM).
$ErrorActionPreference = 'Stop'

$root   = Split-Path -Parent $MyInvocation.MyCommand.Path
$src    = Join-Path $root 'src'
$test   = Join-Path $root 'test'
$dist   = Join-Path $root 'dist'
$csc    = 'C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe'

New-Item -ItemType Directory -Force -Path $dist | Out-Null

$common = @(
    (Join-Path $src 'Native.cs'),
    (Join-Path $src 'PortScanner.cs'),
    (Join-Path $src 'FileLockFinder.cs'),
    (Join-Path $src 'ProcessKiller.cs'),
    (Join-Path $src 'PathInput.cs'),
    (Join-Path $src 'DragFiles.cs')
)

$refs = @('/r:System.dll', '/r:System.Core.dll', '/r:System.Drawing.dll', '/r:System.Windows.Forms.dll')

# ---------- 1. GUI main program ----------
# Chinese display name, built from code points so this script stays ASCII:
#   端口占用助手  =  U+7AEF U+53E3 U+5360 U+7528 U+52A9 U+624B
$zhName = -join @(0x7AEF, 0x53E3, 0x5360, 0x7528, 0x52A9, 0x624B | ForEach-Object { [char]$_ })
$final = Join-Path $dist ($zhName + '.exe')

$icon = Join-Path $src 'app.ico'
$iconArg = @()
if (Test-Path $icon) { $iconArg = @("/win32icon:$icon") }

# 直接输出为中文名，只产出一个 exe
& $csc /nologo /langversion:5 /target:winexe /platform:anycpu /optimize+ /utf8output `
    "/win32manifest:$src\app.manifest" "/out:$final" $iconArg $refs `
    (Join-Path $src 'Program.cs') (Join-Path $src 'MainForm.cs') $common
if ($LASTEXITCODE -ne 0) { throw "GUI build failed ($LASTEXITCODE)" }
Write-Output ("built: " + $final)

# ---------- 2. console self-test helper ----------
& $csc /nologo /langversion:5 /target:exe /platform:anycpu /optimize+ /utf8output `
    "/out:$test\TestApp.exe" $refs (Join-Path $test 'TestMain.cs') $common
if ($LASTEXITCODE -ne 0) { throw "test build failed ($LASTEXITCODE)" }
Write-Output ("built: " + (Join-Path $test 'TestApp.exe'))
