# Converts a raw Overpass JSON extract into the compact map file the game reads (docs/HARITA_OSM.md).
# Local metres: x east, z north, origin at (Lat0, Lon0), equirectangular projection (fine at this scale).
# Usage (repo root):  powershell -ExecutionPolicy Bypass -File tools/osm-convert.ps1
# Data © OpenStreetMap katkıda bulunanlar, ODbL 1.0.
param(
    [string]$In = "data/osm/huzurevleri.osm.json",
    [string]$Out = "unity/SariDolmus/Assets/Resources/Map/Huzurevleri.json",
    [string]$Name = "Huzurevleri",
    [double]$Lat0 = 37.0381461,
    [double]$Lon0 = 35.2789157,
    [double]$Half = 300        # playable half-size in metres (content is cut a little beyond it)
)
$ErrorActionPreference = "Stop"
$root = Split-Path $PSScriptRoot -Parent
if (-not [IO.Path]::IsPathRooted($In)) { $In = Join-Path $root $In }
if (-not [IO.Path]::IsPathRooted($Out)) { $Out = Join-Path $root $Out }
$j = [IO.File]::ReadAllText($In, [Text.Encoding]::UTF8) | ConvertFrom-Json

$kx = 111320.0 * [Math]::Cos($Lat0 * [Math]::PI / 180); $kz = 110574.0
$byId = @{}
# nodes come twice (tagged "out body" and bare "out skel" for way members): keep the tagged copy
foreach ($e in $j.elements) { if ($e.type -eq "node" -and ($e.tags -or -not $byId.ContainsKey([long]$e.id))) { $byId[[long]$e.id] = $e } }
function Get-XZ($n) { @([Math]::Round(($n.lon - $Lon0) * $kx, 2), [Math]::Round(($n.lat - $Lat0) * $kz, 2)) }
function Test-In($x, $z, $m) { [Math]::Abs($x) -le $Half + $m -and [Math]::Abs($z) -le $Half + $m }

$carKinds = @("motorway", "trunk", "primary", "secondary", "tertiary", "residential", "unclassified", "living_street",
              "motorway_link", "trunk_link", "primary_link", "secondary_link", "tertiary_link")
$nodes = New-Object System.Collections.ArrayList
$nodeIndex = @{}
function Get-NodeIndex([long]$id) {
    if ($nodeIndex.ContainsKey($id)) { return $nodeIndex[$id] }
    $n = $byId[$id]; $p = Get-XZ $n
    $t = $n.tags
    $o = [ordered]@{ x = $p[0]; z = $p[1]; sig = [bool]($t -and $t.highway -eq "traffic_signals"); cross = [bool]($t -and ($t.highway -eq "crossing" -or $t.crossing)) }
    $k = $nodes.Add($o); $nodeIndex[$id] = $k; return $k
}

$roads = New-Object System.Collections.ArrayList
$buildings = New-Object System.Collections.ArrayList
$areas = New-Object System.Collections.ArrayList
$areaKind = @{ park = "park"; grass = "grass"; playground = "playground"; pitch = "pitch"; garden = "park"; recreation_ground = "park";
               cemetery = "cemetery"; construction = "construction"; farmland = "farmland"; meadow = "grass"; parking = "parking"; scrub = "grass" }
foreach ($w in $j.elements) {
    if ($w.type -ne "way" -or -not $w.tags) { continue }
    $t = $w.tags
    if ($t.highway -and $carKinds -contains $t.highway -and $t.area -ne "yes") {
        # keep runs of nodes inside the cut (+60 m so roads leave the map instead of ending at its edge)
        $run = New-Object System.Collections.ArrayList
        $flush = {
            if ($run.Count -ge 2) {
                $lanes = 0; if ($t.lanes) { [int]::TryParse(($t.lanes -split ';')[0], [ref]$lanes) | Out-Null }
                [void]$roads.Add([ordered]@{ name = [string]$t.name; kind = [string]$t.highway; lanes = $lanes;
                    oneway = [bool]($t.oneway -eq "yes" -or $t.junction -eq "roundabout"); nodes = @($run | ForEach-Object { $_ }) })
            }
            $run.Clear()
        }
        foreach ($id in $w.nodes) {
            $n = $byId[[long]$id]; if (-not $n) { & $flush; continue }
            $p = Get-XZ $n
            if (Test-In $p[0] $p[1] 60) { [void]$run.Add((Get-NodeIndex ([long]$id))) } else { & $flush }
        }
        & $flush
        continue
    }
    $closed = $w.nodes.Count -ge 4 -and $w.nodes[0] -eq $w.nodes[-1]
    if (-not $closed) { continue }
    $pts = New-Object System.Collections.ArrayList; $cx = 0; $cz = 0; $ok = $true
    for ($i = 0; $i -lt $w.nodes.Count - 1; $i++) {
        $n = $byId[[long]$w.nodes[$i]]; if (-not $n) { $ok = $false; break }
        $p = Get-XZ $n; [void]$pts.Add($p[0]); [void]$pts.Add($p[1]); $cx += $p[0]; $cz += $p[1]
    }
    if (-not $ok) { continue }
    $cnt = $pts.Count / 2; $cx /= $cnt; $cz /= $cnt
    if ($t.building) {
        if (-not (Test-In $cx $cz 0)) { continue }
        $lv = 0; if ($t.'building:levels') { [int]::TryParse($t.'building:levels', [ref]$lv) | Out-Null }
        [void]$buildings.Add([ordered]@{ kind = [string]$t.building; name = [string]$t.name; levels = $lv; pts = @($pts | ForEach-Object { $_ }) })
        continue
    }
    $k = $null
    foreach ($key in @($t.leisure, $t.landuse, $t.natural, $t.amenity)) { if ($key -and $areaKind.ContainsKey($key)) { $k = $areaKind[$key]; break } }
    if ($k -and (Test-In $cx $cz 40)) {
        # clamp far-out vertices of big parks to the map edge
        for ($i = 0; $i -lt $pts.Count; $i++) { $pts[$i] = [Math]::Max(-$Half - 40, [Math]::Min($Half + 40, $pts[$i])) }
        [void]$areas.Add([ordered]@{ kind = $k; name = [string]$t.name; levels = 0; pts = @($pts | ForEach-Object { $_ }) })
    }
}

$trees = New-Object System.Collections.ArrayList; $lamps = New-Object System.Collections.ArrayList
$stops = New-Object System.Collections.ArrayList; $shops = New-Object System.Collections.ArrayList
foreach ($n in $j.elements) {
    if ($n.type -ne "node" -or -not $n.tags) { continue }
    $p = Get-XZ $n; if (-not (Test-In $p[0] $p[1] 0)) { continue }
    $t = $n.tags
    if ($t.natural -eq "tree") { [void]$trees.Add($p[0]); [void]$trees.Add($p[1]) }
    elseif ($t.highway -eq "street_lamp") { [void]$lamps.Add($p[0]); [void]$lamps.Add($p[1]) }
    elseif ($t.highway -eq "bus_stop" -or $t.public_transport -eq "platform") { [void]$stops.Add([ordered]@{ x = $p[0]; z = $p[1]; kind = "bus_stop"; name = [string]$t.name }) }
    elseif ($t.shop -or $t.amenity) {
        $k = if ($t.shop) { [string]$t.shop } else { [string]$t.amenity }
        [void]$shops.Add([ordered]@{ x = $p[0]; z = $p[1]; kind = $k; name = "" })   # brand names are not used in the game
    }
}

$map = [ordered]@{ name = $Name; source = "© OpenStreetMap katkıda bulunanlar (ODbL)"; lat0 = $Lat0; lon0 = $Lon0; half = $Half;
    nodes = @($nodes); roads = @($roads); buildings = @($buildings); areas = @($areas);
    trees = @($trees); lamps = @($lamps); stops = @($stops); shops = @($shops) }
$json = $map | ConvertTo-Json -Depth 6 -Compress
New-Item -ItemType Directory -Force (Split-Path $Out) | Out-Null
[IO.File]::WriteAllText($Out, $json, (New-Object Text.UTF8Encoding($false)))
"map: nodes=$($nodes.Count) roads=$($roads.Count) buildings=$($buildings.Count) areas=$($areas.Count) trees=$($trees.Count / 2) stops=$($stops.Count) shops=$($shops.Count) -> $Out ($([Math]::Round($json.Length / 1024)) KB)"
