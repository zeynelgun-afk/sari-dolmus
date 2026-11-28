# One-command release: version bump -> compile check -> Windows build -> setup exe -> git commit/tag/push ->
# GitHub release with the setup as an asset. Installed games find it at start-up (Updater.cs) and offer
# "Güncelle", which downloads and silently installs it.
#   powershell -ExecutionPolicy Bypass -File tools/release.ps1 -Version 0.2.1 [-Notes "Neler değişti"]
# Needs: git, GitHub CLI (gh) signed in (gh auth login), GameVersion.UpdateRepo set in GameSettings.cs.
# Builds run on the project mirror (tools/unity-test.ps1), so the editor may stay open.
# This file contains Turkish text: keep it UTF-8 WITH BOM.
param([Parameter(Mandatory)][string]$Version, [string]$Notes = "")

$ErrorActionPreference = "Stop"
$root = Split-Path $PSScriptRoot -Parent
Set-Location $root
if ($Version -notmatch '^\d+\.\d+\.\d+$') { throw "Version must look like 1.2.3" }
foreach ($tool in "git", "gh") { if (-not (Get-Command $tool -ErrorAction SilentlyContinue)) { throw "$tool is not installed" } }

# 1) version: GameVersion.Current is the single source (menus, updater, installer, Application.version)
$gs = Join-Path $root "unity\SariDolmus\Assets\Scripts\Core\GameSettings.cs"
$text = [IO.File]::ReadAllText($gs, [Text.Encoding]::UTF8)
$text = [regex]::Replace($text, 'Current\s*=\s*"[^"]+"', "Current = `"$Version`"")
[IO.File]::WriteAllText($gs, $text, (New-Object System.Text.UTF8Encoding($false)))
if ($text -notmatch 'UpdateRepo\s*=\s*"[^"]+/[^"]+"') { Write-Warning "GameVersion.UpdateRepo is empty: installed games will not see this release" }

# 2) compile check, 3) build, 4) installer
powershell -ExecutionPolicy Bypass -File tools/compile-check.ps1
if ($LASTEXITCODE -ne 0) { throw "compile check failed" }
$build = Join-Path $root "Build\SariDolmus"
$env:SD_BUILD_OUT = $build   # BuildWindows.Build reads it (the build runs in the project mirror under %TEMP%)
powershell -ExecutionPolicy Bypass -File tools/unity-test.ps1 method SariDolmus.EditorTools.BuildWindows.Build
if ($LASTEXITCODE -ne 0) { throw "Unity build failed (unity/Logs/mirror-method.log)" }
powershell -ExecutionPolicy Bypass -File tools/make-installer.ps1 -BuildDir $build -Version $Version
if ($LASTEXITCODE -ne 0) { throw "installer failed" }
$setup = Join-Path $root "dist\SariDolmus_Kurulum_$Version.exe"

# 5) git + GitHub release
git add -A
git commit -m "Sürüm $Version"
git tag "v$Version"
git push
git push --tags
if (-not $Notes) { $Notes = "Sarı Dolmuş $Version. Kurmak için SariDolmus_Kurulum_$Version.exe dosyasını indirip çalıştır; kurulu oyun bu sürümü kendisi bulur ve menüden güncellenir." }
gh release create "v$Version" $setup --title "Sarı Dolmuş $Version" --notes $Notes
Write-Host "RELEASE OK: v$Version"
