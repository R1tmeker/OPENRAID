$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $MyInvocation.MyCommand.Path
$tmp = "$env:TEMP\openraid-build"

$sc = "$tmp\.rustup-home\toolchains\stable-x86_64-pc-windows-gnu\lib\rustlib\x86_64-pc-windows-gnu\bin\self-contained"
$wb = "$tmp\winlibs\mingw64\bin"
if ((Test-Path $sc) -and (Test-Path $wb)) {
    $env:PATH = "$sc;$wb;$env:PATH"
}
if (Test-Path "$tmp\.rustup-home") {
    $env:RUSTUP_HOME = "$tmp\.rustup-home"
}
$cargoLink = "$env:TEMP\openraid-build\cargo-link"
if (-not (Test-Path $cargoLink)) {
    New-Item -ItemType Junction -Path $cargoLink -Target (Join-Path $root ".cargo") | Out-Null
}
$env:CARGO_HOME = $cargoLink
$env:CARGO_TARGET_DIR = "$tmp\target"
$env:RUSTFLAGS = "-C link-self-contained=yes"
$env:OPENRAID_BUILD_UTC = (Get-Date).ToUniversalTime().ToString("yyyy-MM-dd HH:mm 'UTC'")

Push-Location (Join-Path $root "src-tauri")
try {
    cargo build --release
    if ($LASTEXITCODE -ne 0) { throw "Cargo build failed with exit code $LASTEXITCODE" }
} finally {
    Pop-Location
}

$binDir = Join-Path $root "bin"
New-Item -ItemType Directory -Force -Path $binDir | Out-Null

$exeSrc = "$tmp\target\release\openraid.exe"
$dllSrc = "$tmp\target\release\WebView2Loader.dll"
$exeMainDst = Join-Path $binDir "OpenRaid.exe"
$exeCompatDst = Join-Path $binDir "OpenRaid-Tauri.exe"
$exeStaged = Join-Path $binDir "OpenRaid.next.exe"
$dllDst = Join-Path $binDir "WebView2Loader.dll"

function Test-FileLocked([string]$PathToCheck) {
    if (-not (Test-Path $PathToCheck)) { return $false }
    try {
        $stream = [System.IO.File]::Open($PathToCheck, 'Open', 'ReadWrite', 'None')
        $stream.Close()
        return $false
    } catch {
        return $true
    }
}

# Всегда сохраняем свежую сборку во временный staging-файл
Copy-Item $exeSrc $exeStaged -Force

$runningProcs = @(Get-Process -Name "OpenRaid", "OpenRaid-Tauri", "openraid" -ErrorAction SilentlyContinue)
$mainLocked = Test-FileLocked $exeMainDst
$compatLocked = Test-FileLocked $exeCompatDst

if ($runningProcs.Count -gt 0 -or $mainLocked) {
    Write-Warning "OpenRaid сейчас запущен (PID: $(($runningProcs | Select-Object -ExpandProperty Id) -join ', '))."
    Write-Warning "Основной файл НЕ перезаписан. Новая версия сохранена в: $exeStaged"
    $switchCmd = Join-Path $binDir "apply-update.ps1"
    @"
`$ErrorActionPreference = 'Stop'
`$bin = Split-Path -Parent `$MyInvocation.MyCommand.Path
`$next = Join-Path `$bin 'OpenRaid.next.exe'
`$main = Join-Path `$bin 'OpenRaid.exe'
`$compat = Join-Path `$bin 'OpenRaid-Tauri.exe'
if (-not (Test-Path `$next)) { Write-Host 'Нет отложенного обновления.'; exit 0 }
while (Get-Process -Name 'OpenRaid','OpenRaid-Tauri','openraid' -ErrorAction SilentlyContinue) {
    Write-Host 'Ожидание закрытия OpenRaid...'
    Start-Sleep -Seconds 1
}
Copy-Item `$next `$main -Force
Copy-Item `$next `$compat -Force -ErrorAction SilentlyContinue
Remove-Item `$next -Force
Write-Host 'Обновление успешно применено -> ' `$main
"@ | Set-Content -Path $switchCmd -Encoding UTF8
    Write-Host "После закрытия приложения выполните: powershell -ExecutionPolicy Bypass -File `"$switchCmd`""
} else {
    $tmpSwap = Join-Path $binDir "OpenRaid.swap.exe"
    Copy-Item $exeStaged $tmpSwap -Force
    Move-Item $tmpSwap $exeMainDst -Force
    if (-not $compatLocked) {
        Copy-Item $exeStaged $exeCompatDst -Force
    }
    Remove-Item $exeStaged -Force -ErrorAction SilentlyContinue
    if ((Test-Path $dllSrc) -and -not (Test-FileLocked $dllDst)) {
        Copy-Item $dllSrc $dllDst -Force
    }
    Write-Host "Build OK -> $exeMainDst (build: $env:OPENRAID_BUILD_UTC)"
}
