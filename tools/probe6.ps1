$names = @('glukhar','zryachiy','kaban','boar','priest','sectantpriest','reshala','knight','tagilla','shturman','kolontay','sanitar','killa','bigpipe','birdeye','kojaniy','bully','partisan')
$ua = 'Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/120.0 Safari/537.36'
foreach ($n in $names) {
  $u = "https://assets.tarkov.dev/$n.jpg"
  try {
    $r = Invoke-WebRequest $u -UseBasicParsing -TimeoutSec 15 -Headers @{ 'User-Agent' = $ua; 'Accept' = 'image/avif,image/webp,image/jpeg,*/*' }
    $b = $r.Content
    $magic = ''
    if ($b -is [byte[]]) { $magic = (($b[0..7] | ForEach-Object { $_.ToString('X2') }) -join ' ') }
    "$($r.StatusCode) $n len=$($b.Length) type=$($r.Headers['Content-Type']) magic=$magic"
  } catch { "ERR $n $($_.Exception.Response.StatusCode.value__)" }
}
