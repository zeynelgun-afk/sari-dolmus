# Packs a Windows build (BuildWindows.Build output) into ONE setup exe. No extra tools: the setup program
# (tools/installer/Setup.cs) is compiled with the .NET Framework C# compiler that ships with Windows, and the game
# is embedded in it as a zip resource. (IExpress was tried first and failed silently even with a tiny payload.)
# The setup installs per user (no admin) to %LOCALAPPDATA%\Programs\SariDolmus, creates desktop + Start Menu
# shortcuts and an "Apps & features" entry with an uninstaller.
#   powershell -ExecutionPolicy Bypass -File tools/make-installer.ps1 [-BuildDir Build\SariDolmus] [-OutDir dist]
# Quiet mode (used by the in-game updater): <setup>.exe /Q  -> installs silently and starts the game.
param([string]$BuildDir = "", [string]$OutDir = "", [string]$Version = "")

$ErrorActionPreference = "Stop"
$root = Split-Path $PSScriptRoot -Parent
if (-not $BuildDir) { $BuildDir = Join-Path $root "Build\SariDolmus" }
if (-not $OutDir) { $OutDir = Join-Path $root "dist" }
if (-not $Version) {
    # single source of truth: GameVersion.Current in GameSettings.cs
    $m = Select-String -Path (Join-Path $root "unity\SariDolmus\Assets\Scripts\Core\GameSettings.cs") -Pattern 'Current\s*=\s*"([^"]+)"'
    $Version = $m.Matches[0].Groups[1].Value
}
$gameExe = Join-Path $BuildDir "SariDolmus.exe"
if (-not (Test-Path $gameExe)) { throw "SariDolmus.exe not found in $BuildDir (run BuildWindows.Build first)" }
$csc = Join-Path $env:WINDIR "Microsoft.NET\Framework64\v4.0.30319\csc.exe"
if (-not (Test-Path $csc)) { throw ".NET Framework 4 compiler not found: $csc" }

$stage = Join-Path $env:TEMP "sari-dolmus-installer"
if (Test-Path $stage) { Remove-Item $stage -Recurse -Force }
New-Item -ItemType Directory -Force $stage, $OutDir | Out-Null

# 1) the game as one zip (Unity's "DoNotShip" / "DontShipItWithYourGame" debug folders are left out)
Add-Type -AssemblyName System.IO.Compression.FileSystem
$clean = Join-Path $stage "game"
robocopy $BuildDir $clean /E /XD "*DoNotShip*" "*DontShipItWithYourGame*" /NFL /NDL /NJH /NJS /NP | Out-Null
$zip = Join-Path $stage "game.zip"
[System.IO.Compression.ZipFile]::CreateFromDirectory($clean, $zip, [System.IO.Compression.CompressionLevel]::Optimal, $false)
$sizeKb = [int]((Get-ChildItem $clean -Recurse -File | Measure-Object Length -Sum).Sum / 1KB)
Remove-Item $clean -Recurse -Force

# 2) icon = the game's own icon
Add-Type -AssemblyName System.Drawing
$ico = Join-Path $stage "setup.ico"
$icon = [System.Drawing.Icon]::ExtractAssociatedIcon($gameExe)
$fs = [IO.File]::Create($ico); $icon.Save($fs); $fs.Close()

# 3) setup program with the version and size filled in, compiled with the game zip as a resource
$src = [IO.File]::ReadAllText((Join-Path $PSScriptRoot "installer\Setup.cs"), [Text.Encoding]::UTF8)
$src = $src.Replace("__VERSION__", $Version).Replace("__SIZEKB__", "$sizeKb")
$cs = Join-Path $stage "Setup.cs"
[IO.File]::WriteAllText($cs, $src, (New-Object System.Text.UTF8Encoding($true)))
$target = Join-Path (Resolve-Path $OutDir) "SariDolmus_Kurulum_$Version.exe"
$fw = Join-Path $env:WINDIR "Microsoft.NET\Framework64\v4.0.30319"
& $csc /nologo /target:winexe /optimize+ /codepage:65001 "/out:$target" "/win32icon:$ico" "/resource:$zip,game.zip" `
    /r:System.dll /r:System.Core.dll /r:Microsoft.CSharp.dll /r:System.Windows.Forms.dll /r:System.Drawing.dll `
    "/r:$fw\System.IO.Compression.dll" "/r:$fw\System.IO.Compression.FileSystem.dll" $cs
if ($LASTEXITCODE -ne 0 -or -not (Test-Path $target)) { throw "setup compile failed" }
Write-Host ("INSTALLER OK: {0} ({1:F0} MB, game {2:F0} MB unpacked)" -f $target, ((Get-Item $target).Length / 1MB), ($sizeKb / 1024))
