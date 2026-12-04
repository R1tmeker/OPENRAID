$ua = 'Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/120.0 Safari/537.36'
$ids = @{
  '54cb50c76803fa8b248b4571'='prapor'
  '54cb57776803fa99248b456e'='therapist'
  '579dc571d53a0658a154fbec'='fence'
  '58330581ace78e27b8b10cee'='skier'
  '5935c25fb3acc3127c3d8cd9'='peacekeeper'
  '5a7c2eca46aef81a7ca2145d'='mechanic'
  '5ac3b934156ae10c4430e83c'='ragman'
  '5c0647fdd443bc013ea855dc'='jaeger'
  '638f541a29ffd1183d187f57'='lightkeeper'
  '656f0f98d80a697f855d34b1'='btr'
  '6617beeaa9cfa777ca915b7c'='ref'
}
foreach ($id in $ids.Keys) {
  $u = "https://assets.tarkov.dev/$id-icon.jpg"
  try {
    $r = Invoke-WebRequest $u -UseBasicParsing -TimeoutSec 15 -Headers @{ 'User-Agent' = $ua; 'Accept' = 'image/avif,image/webp,image/jpeg,*/*' }
    "$($r.StatusCode) $($ids[$id]) $id len=$($r.RawContentLength) type=$($r.Headers['Content-Type'])"
  } catch { "ERR $($ids[$id]) $id $($_.Exception.Response.StatusCode.value__)" }
}
