$names = @('kollontay','cultist-priest','big-pipe','partisan','kaban','reshala','zryachiy','the-wedge','basmach','gus','shadow-of-tagilla','infected-tagilla','vengeful-killa','raider','rogue')
$ua = 'Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/120.0 Safari/537.36'
foreach ($n in $names) {
  foreach ($ext in @('jpg','png')) {
    $u = "https://assets.tarkov.dev/$n.$ext"
    try {
      $r = Invoke-WebRequest $u -UseBasicParsing -TimeoutSec 15 -Headers @{ 'User-Agent' = $ua; 'Accept' = 'image/avif,image/webp,image/jpeg,*/*' }
      "$($r.StatusCode) $n.$ext len=$($r.RawContentLength) type=$($r.Headers['Content-Type'])"
    } catch { }
  }
}
