# Generates the Turkish voice lines (WAV) used by Voice.cs with the built-in Windows OneCore voice
# "Microsoft Tolga" (tr-TR). Offline, free, no downloads. Variants get different pitch/rate via SSML so the
# passengers do not all sound identical (there is only one Turkish voice installed).
# Usage (repo root):  powershell -ExecutionPolicy Bypass -File tools/make-voices.ps1
$ErrorActionPreference = "Stop"
$out = Join-Path (Split-Path $PSScriptRoot -Parent) "unity\SariDolmus\Assets\Resources\Voice"
New-Item -ItemType Directory -Force $out | Out-Null

Add-Type -AssemblyName System.Runtime.WindowsRuntime
$asTaskGeneric = [System.WindowsRuntimeSystemExtensions].GetMethods() | Where-Object {
    $_.Name -eq 'AsTask' -and $_.GetParameters().Count -eq 1 -and $_.GetParameters()[0].ParameterType.Name -eq 'IAsyncOperation`1' } | Select-Object -First 1
function Wait-WinRt($op, [Type]$type) {
    $task = $asTaskGeneric.MakeGenericMethod($type).Invoke($null, @($op)); $task.Wait(-1) | Out-Null; $task.Result
}
[Windows.Media.SpeechSynthesis.SpeechSynthesizer, Windows.Media.SpeechSynthesis, ContentType = WindowsRuntime] | Out-Null
[Windows.Storage.Streams.DataReader, Windows.Storage.Streams, ContentType = WindowsRuntime] | Out-Null
$synth = New-Object Windows.Media.SpeechSynthesis.SpeechSynthesizer
$voice = [Windows.Media.SpeechSynthesis.SpeechSynthesizer]::AllVoices | Where-Object { $_.Language -eq 'tr-TR' } | Select-Object -First 1
if (-not $voice) { throw "No tr-TR voice installed (Settings > Time & language > Speech)." }
$synth.Voice = $voice
Write-Host "voice: $($voice.DisplayName)"

# key = what Voice.Play() asks for; each entry: text, pitch, rate.
# Rate MUST be relative ("-10%", "+0%"): OneCore reads an unsigned "100%" as +100%, i.e. double speed.
$lines = [ordered]@{
    "inecek_1" = @("İnecek var!", "+12%", "-5%")
    "inecek_2" = @("Müsait bir yerde inebilir miyim?", "-6%", "-10%")
    "inecek_3" = @("Şurada inelim kaptan!", "+20%", "+0%")
    "inecek_4" = @("Durakta inecek var!", "+4%", "-10%")
    "kolay_1"  = @("Kolay gelsin kaptan!", "+8%", "-10%")
    "kolay_2"  = @("Sağ ol abi, iyi çalışmalar.", "-4%", "-10%")
    "kolay_3"  = @("Teşekkürler, kolay gelsin.", "+18%", "-5%")
    "para_1"   = @("Şu parayı öne uzatır mısınız?", "+6%", "-10%")
    "para_2"   = @("Al kardeşim, öne gönder. Üç kişi.", "-8%", "-10%")
    "para_3"   = @("İki tam, bir öğrenci lütfen.", "+16%", "-5%")
    "selam_1"  = @("Merhaba, Beşiktaş'a gidiyor musun?", "+10%", "-10%")
    "selam_2"  = @("Kaptan, Taksim'e gider mi?", "-5%", "-10%")
    "selam_3"  = @("Hayırlı işler.", "+15%", "-10%")
    "hey_1"    = @("Dolmuş! Dolmuş!", "+10%", "+0%")
    "hey_2"    = @("Kaptan! Bekle!", "-4%", "+0%")
    "eyvah_1"  = @("Eyvah! Dikkat!", "+0%", "+0%")
    # passenger mood (Mission.TrackMood): hard braking / fast cornering, speeding, long wait, missed hail, smooth ride
    "yavas_1"  = @("Yavaş kaptan, yumurta taşımıyorsun!", "+10%", "+0%")
    "yavas_2"  = @("Ağır ol abi, düşeceğiz!", "-6%", "+0%")
    "yavas_3"  = @("Kaptan, frene böyle basılır mı?", "+16%", "-5%")
    "hiz_1"    = @("Kaptan, uçuyoruz ama!", "+8%", "+0%")
    "hiz_2"    = @("Biraz yavaş git kardeşim, acelemiz yok.", "-4%", "-10%")
    "gec_1"    = @("Nerede kaldın kaptan, yarım saattir bekliyorum!", "+6%", "-5%")
    "gec_2"    = @("Hele şükür, geldin sonunda.", "-8%", "-10%")
    "durmadi_1" = @("Hay aksi, bu da durmadı!", "+12%", "+0%")
    "durmadi_2" = @("Dolmuş! Ya, görmedi bile.", "-4%", "+0%")
    "rahat_1"  = @("Ellerine sağlık kaptan, rahat geldik.", "+6%", "-10%")
    "rahat_2"  = @("Güzel sürdün abi, sağ ol.", "-6%", "-10%")
    # real map (Adana, İTİMAT 4: Çarşı – Tellidere – Huzurevi – Esentepe – Kurttepe)
    "selamadana_1" = @("Kaptan, Çarşıya gider mi?", "+8%", "-5%")
    "selamadana_2" = @("Abi, Kurttepeye gidiyor musun?", "-6%", "-10%")
    "selamadana_3" = @("Tellidere'den geçiyor mu bu?", "+14%", "-5%")
    "selamadana_4" = @("Esentepe'ye bir kişi kaptan.", "-2%", "-10%")
}
foreach ($k in $lines.Keys) {
    $t, $pitch, $rate = $lines[$k]
    $ssml = "<speak version='1.0' xmlns='http://www.w3.org/2001/10/synthesis' xml:lang='tr-TR'><prosody pitch='$pitch' rate='$rate'>$t</prosody></speak>"
    $stream = Wait-WinRt ($synth.SynthesizeSsmlToStreamAsync($ssml)) ([Windows.Media.SpeechSynthesis.SpeechSynthesisStream])
    $reader = New-Object Windows.Storage.Streams.DataReader($stream.GetInputStreamAt(0))
    $n = Wait-WinRt ($reader.LoadAsync([uint32]$stream.Size)) ([uint32])
    $bytes = New-Object byte[] $n
    $reader.ReadBytes($bytes)
    $path = Join-Path $out "$k.wav"
    [IO.File]::WriteAllBytes($path, $bytes)
    Write-Host ("{0,-10} {1,7:N0} bytes  {2}" -f $k, $n, $t)
}
