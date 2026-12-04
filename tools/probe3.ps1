$id = '54cb50c76803fa8b248b4571'
$pats = @(
 "https://assets.tarkov.dev/$id.jpg",
 "https://assets.tarkov.dev/traders/$id.jpg",
 "https://assets.tarkov.dev/trader/$id.jpg",
 "https://assets.tarkov.dev/$id-portrait.webp",
 "https://assets.tarkov.dev/$id-icon.webp",
 "https://assets.tarkov.dev/$id-image.jpg",
 "https://assets.tarkov.dev/$id-grid-image.jpg"
)
foreach ($u in $pats) {
  try { $r = Invoke-WebRequest $u -Method Head -UseBasicParsing -TimeoutSec 15; "$($r.StatusCode) $u $($r.Headers['Content-Type']) $($r.Headers['Content-Length'])" }
  catch { "ERR $u $($_.Exception.Response.StatusCode.value__)" }
}
