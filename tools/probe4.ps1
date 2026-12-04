$names = @('killa','reshala','bosskilla','glukhar','shturman','sanitar','tagilla','knight','zryachiy','partisan','kolontay')
$pats = @('https://assets.tarkov.dev/{0}-icon.jpg','https://assets.tarkov.dev/{0}-portrait.jpg','https://assets.tarkov.dev/bosses/{0}.jpg','https://assets.tarkov.dev/bosses/{0}-icon.jpg')
foreach ($n in $names) {
  foreach ($p in $pats) {
    $u = $p -f $n
    try { $r = Invoke-WebRequest $u -Method Head -UseBasicParsing -TimeoutSec 10; "$($r.StatusCode) $u $($r.Headers['Content-Length'])" } catch { }
  }
}
