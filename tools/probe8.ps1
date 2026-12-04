$names = @('Reshala','Kaban','Zryachiy','Partisan','Kollontay','Cultist-Priest','cultist_priest','cultistpriest','sectant-priest','SectantPriest','Priest','kollontay','Kollontay')
$ua = 'Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/120.0 Safari/537.36'
foreach ($n in $names) {
  $u = "https://assets.tarkov.dev/$n.jpg"
  try {
    $r = Invoke-WebRequest $u -UseBasicParsing -TimeoutSec 15 -Headers @{ 'User-Agent' = $ua; 'Accept' = 'image/avif,image/webp,image/jpeg,*/*' }
    "$($r.StatusCode) $n len=$($r.RawContentLength) type=$($r.Headers['Content-Type'])"
  } catch { }
}
