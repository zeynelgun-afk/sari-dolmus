# Runs every Blender generator headless and exports FBX files into the Unity project.
# Usage (repo root):  powershell -ExecutionPolicy Bypass -File blender/build_all.ps1
# Set $env:BLENDER to blender.exe if it is not in the default install folder or on PATH.
$ErrorActionPreference = "Stop"
$root = Split-Path $PSScriptRoot -Parent
$blender = $env:BLENDER
if (-not $blender) {
    $cmd = Get-Command blender -ErrorAction SilentlyContinue
    if ($cmd) { $blender = $cmd.Source }
}
if (-not $blender) {
    $blender = Get-ChildItem "C:\Program Files\Blender Foundation" -Recurse -Filter blender.exe -ErrorAction SilentlyContinue |
        Sort-Object FullName -Descending | Select-Object -First 1 -ExpandProperty FullName
}
if (-not $blender) { throw "Blender not found. Install it from https://www.blender.org/download/ or set `$env:BLENDER." }

$models = Join-Path $root "unity\SariDolmus\Assets\Resources\Models"
$jobs = @(
    @{ script = "make_dolmus.py"; args = @("--out", (Join-Path $models "Dolmus.fbx"), "--blend", (Join-Path $PSScriptRoot "out\Dolmus.blend")) },
    @{ script = "make_ejest.py"; args = @("--out", (Join-Path $models "EJest.fbx"), "--blend", (Join-Path $PSScriptRoot "out\EJest.blend")) },
    @{ script = "make_car.py";    args = @("--out", (Join-Path $models "Car.fbx")) },
    @{ script = "make_van.py";    args = @("--kind", "van", "--out", (Join-Path $models "Van.fbx")) },
    @{ script = "make_van.py";    args = @("--kind", "pickup", "--out", (Join-Path $models "Pickup.fbx")) },
    @{ script = "make_trees.py";  args = @("--outdir", $models) },
    @{ script = "make_building_kit.py"; args = @("--out", (Join-Path $models "BuildingKit.fbx")) },
    @{ script = "make_street_kit.py";   args = @("--out", (Join-Path $models "StreetKit.fbx")) },
    @{ script = "make_mosque.py";       args = @("--out", (Join-Path $models "Mosque.fbx")) },
    @{ script = "make_park_kit.py";     args = @("--out", (Join-Path $models "ParkKit.fbx")) },
    @{ script = "make_garden_kit.py";   args = @("--out", (Join-Path $models "GardenKit.fbx")) }
)
# The mosques' placements (Resources/Map/HuzurevleriTamCamiler.json) come from blender/mosque_layout.py through
# tools/osm_mosques.py: run that too when the mosque part sizes change.
# make_driver_arms.py (DriverArms.fbx) and make_people.py (People.fbx) are not in this list: they read CC0 source models
# from assets-staging/ (not in git).
foreach ($j in $jobs) {
    $script = Join-Path $PSScriptRoot $j.script
    Write-Host "== $($j.script)"
    & $blender --background --factory-startup --python-exit-code 1 --python $script -- @($j.args)
    if ($LASTEXITCODE -ne 0) { throw "$($j.script) failed (exit $LASTEXITCODE)" }
}
Write-Host "All models exported."
