# Test partner for online play: joins the same Supabase Realtime channel as the game, drives a fake dolmus in a
# slow circle and counts the position messages it receives from real games.
#   powershell -ExecutionPolicy Bypass -File tools/online-bot.ps1 [-Seconds 240] [-X 3.4] [-Z -30] [-Name Bot]
param([int]$Seconds = 240, [double]$X = 3.4, [double]$Z = -30, [string]$Name = "Test Botu", [double]$Radius = 6)

$ErrorActionPreference = "Stop"
$ref = "hdnqxfjvjekwehtnhdjg"; $key = "sb_publishable_bV9cE4i-4JG_Dvx1Xw6p-Q_eHpqS4B0"; $topic = "realtime:sari-dolmus-v1"
$ws = New-Object System.Net.WebSockets.ClientWebSocket
$ct = [Threading.CancellationToken]::None
$ws.ConnectAsync([Uri]"wss://$ref.supabase.co/realtime/v1/websocket?apikey=$key&vsn=1.0.0", $ct).Wait()
function Send([string]$s) { $b = [Text.Encoding]::UTF8.GetBytes($s); $ws.SendAsync((New-Object ArraySegment[byte] -ArgumentList (, $b)), 'Text', $true, $ct).Wait() }
Send "{""topic"":""$topic"",""event"":""phx_join"",""payload"":{""config"":{""broadcast"":{""self"":false,""ack"":false},""presence"":{""key"":""""},""private"":false}},""ref"":""1"",""join_ref"":""1""}"

$buf = New-Object byte[] 16384
$recv = $null; $got = @{}; $joined = $false; $n = 1
$id = "bot" + (Get-Random -Maximum 99999)
$inv = [Globalization.CultureInfo]::InvariantCulture
$sw = [Diagnostics.Stopwatch]::StartNew(); $lastSend = -1.0; $lastHb = 0.0; $lastVoice = -1
$voice = [Convert]::ToBase64String([byte[]](@(255) * 800))
while ($sw.Elapsed.TotalSeconds -lt $Seconds -and $ws.State -eq 'Open') {
    if ($recv -eq $null) { $recv = $ws.ReceiveAsync((New-Object ArraySegment[byte] -ArgumentList (, $buf)), $ct) }
    if ($recv.Wait(20)) {
        $txt = [Text.Encoding]::UTF8.GetString($buf, 0, $recv.Result.Count); $recv = $null
        if ($txt -match '"event":"phx_reply"' -and $txt -match '"status":"ok"' -and -not $joined) { $joined = $true; Write-Host "BOT joined channel" }
        if ($txt -match '"event":"pos"' -and $txt -match '"id":"([^"]+)"[^}]*"n":"([^"]*)"') { $got[$matches[1]] = $matches[2] }
    }
    $t = $sw.Elapsed.TotalSeconds
    if ($joined -and $t - $lastSend -ge 0.125) {
        $lastSend = $t; $a = $t * 0.25
        $px = ($X + [Math]::Sin($a) * $Radius).ToString("F2", $inv); $pz = ($Z + [Math]::Cos($a) * $Radius).ToString("F2", $inv)
        $ph = ($a + [Math]::PI / 2).ToString("F3", $inv); $n++
        Send "{""topic"":""$topic"",""event"":""broadcast"",""payload"":{""type"":""broadcast"",""event"":""pos"",""payload"":{""id"":""$id"",""n"":""$Name"",""x"":$px,""z"":$pz,""h"":$ph,""v"":1.5,""p"":5}},""ref"":""$n"",""join_ref"":""1""}"
    }
    # every 5 s: one second of "voice" (10 chunks of 800 μ-law bytes; 0xFF = silence) to test the radio path
    if ($joined -and [int]($t * 10) % 50 -lt 10 -and [int]($t * 10) -ne $lastVoice) {
        $lastVoice = [int]($t * 10); $n++
        Send "{""topic"":""$topic"",""event"":""broadcast"",""payload"":{""type"":""broadcast"",""event"":""v"",""payload"":{""id"":""$id"",""s"":$n,""d"":""$voice""}},""ref"":""$n"",""join_ref"":""1""}"
    }
    if ($t - $lastHb -ge 25) { $lastHb = $t; $n++; Send "{""topic"":""phoenix"",""event"":""heartbeat"",""payload"":{},""ref"":""$n""}" }
}
$n++; Send "{""topic"":""$topic"",""event"":""broadcast"",""payload"":{""type"":""broadcast"",""event"":""bye"",""payload"":{""id"":""$id""}},""ref"":""$n"",""join_ref"":""1""}"
Write-Host ("BOT done: joined={0} saw {1} game(s): {2}" -f $joined, $got.Count, (($got.Values) -join ", "))
