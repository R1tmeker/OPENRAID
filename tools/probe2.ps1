$urls = @(
 'https://assets.tarkov.dev/maps/customs.jpg',
 'https://assets.tarkov.dev/maps/customs_thumb.jpg',
 'https://assets.tarkov.dev/maps/customs_0.16.jpg',
 'https://assets.tarkov.dev/maps/customs_0.16_thumb.jpg',
 'https://assets.tarkov.dev/maps/factory.jpg',
 'https://assets.tarkov.dev/maps/factory_thumb.jpg',
 'https://assets.tarkov.dev/maps/streets.jpg',
 'https://assets.tarkov.dev/maps/streets_thumb.jpg'
)
foreach ($u in $urls) {
  try { $r = Invoke-WebRequest $u -Method Head -UseBasicParsing -TimeoutSec 15; "$($r.StatusCode) $u $($r.Headers['Content-Type']) $($r.Headers['Content-Length'])" }
  catch { "ERR $u $($_.Exception.Response.StatusCode.value__)" }
}
