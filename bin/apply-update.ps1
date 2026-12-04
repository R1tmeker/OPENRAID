$ErrorActionPreference = 'Stop'
$bin = Split-Path -Parent $MyInvocation.MyCommand.Path
$next = Join-Path $bin 'OpenRaid.next.exe'
$main = Join-Path $bin 'OpenRaid.exe'
$compat = Join-Path $bin 'OpenRaid-Tauri.exe'
if (-not (Test-Path $next)) { Write-Host 'Нет отложенного обновления.'; exit 0 }
while (Get-Process -Name 'OpenRaid','OpenRaid-Tauri','openraid' -ErrorAction SilentlyContinue) {
    Write-Host 'Ожидание закрытия OpenRaid...'
    Start-Sleep -Seconds 1
}
Copy-Item $next $main -Force
Copy-Item $next $compat -Force -ErrorAction SilentlyContinue
Remove-Item $next -Force
Write-Host 'Обновление успешно применено -> ' $main
