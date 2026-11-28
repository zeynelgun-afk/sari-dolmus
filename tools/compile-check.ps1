# Compiles every .cs under unity/SariDolmus/Assets with the Roslyn compiler bundled in the Unity editor,
# against Unity's reference DLLs. Works without a Unity license or an open editor.
# Note: ENABLE_INPUT_SYSTEM is not defined here, so the legacy-input branch of Inp.cs is what gets checked.
# Usage:  powershell -ExecutionPolicy Bypass -File tools/compile-check.ps1
param([string]$UnityVersion = "6000.6.9f1")

$ErrorActionPreference = "Stop"
$root = Split-Path $PSScriptRoot -Parent
$ed = "C:\Program Files\Unity\Hub\Editor\$UnityVersion\Editor\Data"
$csc = Get-ChildItem "$ed\DotNetSdk\sdk" -Recurse -Filter csc.dll | Where-Object FullName -match "bincore" | Select-Object -First 1
if (-not $csc) { throw "csc.dll not found under $ed\DotNetSdk" }

$out = Join-Path $env:TEMP "sari-dolmus-check"
New-Item -ItemType Directory -Force $out | Out-Null
$rsp = New-Object System.Collections.Generic.List[string]
$rsp.Add('-nologo'); $rsp.Add('-target:library'); $rsp.Add('-langversion:9'); $rsp.Add('-nowarn:1701,1702')
$rsp.Add("-out:`"$out\check.dll`"")
$rsp.Add("-r:`"$ed\NetStandard\ref\2.1.0\netstandard.dll`"")
$rsp.Add("-r:`"$ed\Managed\UnityEditor.dll`"")
Get-ChildItem "$ed\Managed\UnityEngine" -Filter *.dll | ForEach-Object { $rsp.Add("-r:`"$($_.FullName)`"") }
# package assemblies (URP, Input System, ...) compiled by Unity into Library/ScriptAssemblies; skip our own
$sa = "$root\unity\SariDolmus\Library\ScriptAssemblies"
if (Test-Path $sa) {
    Get-ChildItem $sa -Filter *.dll | Where-Object { $_.Name -notmatch "^Assembly-CSharp" } | ForEach-Object { $rsp.Add("-r:`"$($_.FullName)`"") }
}
Get-ChildItem "$root\unity\SariDolmus\Assets" -Recurse -Filter *.cs | ForEach-Object { $rsp.Add("`"$($_.FullName)`"") }
$rsp | Set-Content "$out\args.rsp" -Encoding ascii

& "$ed\DotNetSdk\dotnet.exe" $csc.FullName "@$out\args.rsp"
if ($LASTEXITCODE -eq 0) { Write-Host "COMPILE OK" } else { Write-Host "COMPILE FAILED"; exit 1 }
