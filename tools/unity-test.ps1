# Runs Unity batchmode jobs on a MIRROR of unity/SariDolmus, so tests work while the real project is open
# in the editor (Unity refuses to open the same project twice).
# Usage:
#   powershell -ExecutionPolicy Bypass -File tools/unity-test.ps1 compile
#   powershell -ExecutionPolicy Bypass -File tools/unity-test.ps1 shots  <absOutDir>
#   powershell -ExecutionPolicy Bypass -File tools/unity-test.ps1 method <Namespace.Class.Method>
# The mirror lives in %TEMP%\sari-dolmus-mirror (Library is copied too, so only changed assets reimport).
#   -Gfx d3d12   for CityBake: APV light transport needs D3D12 (under D3D11 the bake "succeeds" without APV data)
#   -Overlay "C:\abs\Dolmus.fbx=Assets/Resources/Models/Dolmus.fbx"   test a file in the mirror only, without
#                touching the real project (an asset reimport during the user's Play session breaks it)
param([Parameter(Mandatory)][ValidateSet("compile", "shots", "method")][string]$Mode, [string]$Arg,
      [ValidateSet("d3d11", "d3d12")][string]$Gfx = "d3d11", [string]$UnityVersion = "6000.6.9f1",
      [string[]]$Overlay = @(), [string[]]$Extra = @())

$ErrorActionPreference = "Stop"
$root = Split-Path $PSScriptRoot -Parent
$src = Join-Path $root "unity\SariDolmus"
$dst = Join-Path $env:TEMP "sari-dolmus-mirror"
$unity = "C:\Program Files\Unity\Hub\Editor\$UnityVersion\Editor\Unity.exe"
$logs = Join-Path $root "unity\Logs"
New-Item -ItemType Directory -Force $dst, $logs | Out-Null

foreach ($d in "Assets", "Packages", "ProjectSettings") {
    robocopy (Join-Path $src $d) (Join-Path $dst $d) /MIR /R:0 /W:0 /NFL /NDL /NJH /NJS /NP | Out-Null
}
# Library: copy once / refresh, skipping files the open editor has locked
robocopy (Join-Path $src "Library") (Join-Path $dst "Library") /E /XO /R:0 /W:0 /NFL /NDL /NJH /NJS /NP /XD "Bee" "TempArtifacts" | Out-Null

foreach ($o in $Overlay) {
    $pair = $o -split "=", 2
    Copy-Item -LiteralPath $pair[0] -Destination (Join-Path $dst $pair[1]) -Force
    Write-Host "overlay: $($pair[0]) -> $($pair[1])"
}

$log = Join-Path $logs "mirror-$Mode.log"
switch ($Mode) {
    "compile" { $args2 = @('-batchmode', '-nographics', '-quit', '-accept-apiupdate', '-executeMethod', 'SariDolmus.EditorTools.BatchTools.CompileCheck') }
    "shots"   { if (-not $Arg) { throw "shots needs an absolute output dir" }
                $args2 = @('-batchmode', '-accept-apiupdate', '-executeMethod', 'SariDolmus.EditorTools.BatchTools.PlaySnapshots', '-sdShots', "`"$Arg`"") }
    "method"  { if (-not $Arg) { throw "method needs Namespace.Class.Method" }
                $args2 = @('-batchmode', '-quit', '-accept-apiupdate', '-executeMethod', $Arg) }
}
# D3D11 by default, like the interactive editor (batch D3D12 hit fence timeouts on baked reflection probes)
$args2 += @("-force-$Gfx", '-projectPath', "`"$dst`"", '-logFile', "`"$log`"")
$args2 += $Extra   # e.g. -Extra '-sdBuildOut','"C:\abs\dir"' for BuildWindows.Build
$p = Start-Process -FilePath $unity -ArgumentList $args2 -PassThru -Wait
Write-Host "unity exit: $($p.ExitCode)  log: $log"
Select-String -Path $log -Pattern "error CS\d+|\[SariDolmus\]|\[AutoShot\]|Scripts have compiler errors|NullReferenceException|Exception: " |
    Select-Object -First 60 | ForEach-Object { $_.Line }
exit $p.ExitCode
