$names = @('killa','reshala','glukhar','shturman','sanitar','tagilla','knight','zryachiy','partisan','kolontay','priest')
$pats = @('https://assets.tarkov.dev/{0}.jpg','https://assets.tarkov.dev/{0}-portrait.jpg','https://assets.tarkov.dev/{0}-image.jpg','https://assets.tarkov.dev/{0}-grid-image.jpg','https://assets.tarkov.dev/{0}-icon.webp','https://assets.tarkov.dev/{0}-icon.png')
foreach ($n in $names) {
  foreach ($p in $pats) {
    $u = $p -f $n
    try { $r = Invoke-WebRequest $u -Method Head -UseBasicParsing -TimeoutSec 10; "$($r.StatusCode) $u $($r.Headers['Content-Length'])" } catch { }
  }
}
