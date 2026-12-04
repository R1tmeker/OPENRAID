$files = @('lib-react.b2b86d3fc6.js','lib-router.9065267478.js','tj.b65a041517.js','index.87683de6a6.js')
foreach ($f in $files) {
    $js = (Invoke-WebRequest "https://tarkov.dev/static/js/$f" -UseBasicParsing -TimeoutSec 40).Content
    Write-Host "=== $f len=$($js.Length) ==="
    $m = [regex]::Matches($js, 'assets\.tarkov\.dev[^"''\s\\]{0,80}')
    $vals = @()
    foreach ($x in $m) { if ($vals -notcontains $x.Value) { $vals += $x.Value } }
    $vals | Select-Object -First 40
    $m2 = [regex]::Matches($js, '[A-Za-z0-9_\-/\.\$\[\]]{0,60}(icon\.jpg|portrait)[A-Za-z0-9_\-/\.\$\[\]]{0,60}')
    $vals2 = @()
    foreach ($x in $m2) { if ($vals2 -notcontains $x.Value) { $vals2 += $x.Value } }
    $vals2 | Select-Object -First 40
}
