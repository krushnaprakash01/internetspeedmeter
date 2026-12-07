$ErrorActionPreference = 'Stop'
$rootDir = Split-Path -Parent (Split-Path -Parent $MyInvocation.MyCommand.Path)
$nativeDir = Join-Path $rootDir 'native'

$sources = @(
  (Join-Path $nativeDir 'TelemetryModels.cs'),
  (Join-Path $nativeDir 'NetworkMonitor.cs'),
  (Join-Path $nativeDir 'CustomVisuals.cs'),
  (Join-Path $nativeDir 'SpeedMeterApp.cs')
)
$refs = @(
  'System.dll',
  'System.Core.dll',
  'System.Drawing.dll',
  'System.Windows.Forms.dll',
  'System.Net.Http.dll',
  'System.Web.Extensions.dll'
)

Write-Host "1. Compiling C# native desktop modules..."
Add-Type -Path $sources -ReferencedAssemblies $refs
Write-Host "   PASS: All 4 C# source files compiled cleanly."

Write-Host "2. Verifying multi-unit conversions..."
$bps = 12500000.0 # 100 Mbps
$mbps = [LaptopSpeedMeter.SpeedUnits]::ConvertFromBytesPerSec($bps, 'Mbps')
$kbps = [LaptopSpeedMeter.SpeedUnits]::ConvertFromBytesPerSec($bps, 'Kbps')
$mbs  = [LaptopSpeedMeter.SpeedUnits]::ConvertFromBytesPerSec($bps, 'MB/s')
$kbs  = [LaptopSpeedMeter.SpeedUnits]::ConvertFromBytesPerSec($bps, 'KB/s')
$mibs = [LaptopSpeedMeter.SpeedUnits]::ConvertFromBytesPerSec($bps, 'MiB/s')
if ([Math]::Abs($mbps - 100.0) -gt 0.001) { throw "Mbps mismatch: $mbps" }
if ([Math]::Abs($kbps - 100000.0) -gt 0.001) { throw "Kbps mismatch: $kbps" }
if ([Math]::Abs($mbs - 12.5) -gt 0.001) { throw "MB/s mismatch: $mbs" }
if ([Math]::Abs($kbs - 12500.0) -gt 0.001) { throw "KB/s mismatch: $kbs" }
if ([Math]::Abs($mibs - 11.9209) -gt 0.01) { throw "MiB/s mismatch: $mibs" }
Write-Host "   PASS: 12.5 MB/s == 100 Mbps == 100000 Kbps == 11.92 MiB/s"

Write-Host "3. Verifying LocalDataStore and live NetworkMonitor..."
$tmpData = Join-Path $env:TEMP ("speedmeter-test-" + (Get-Random))
try {
  $store = New-Object LaptopSpeedMeter.LocalDataStore($tmpData)
  if ($store.Settings.TileMode -ne 'tile160') { throw "Unexpected default TileMode: $($store.Settings.TileMode)" }
  $mon = New-Object LaptopSpeedMeter.NetworkMonitor($store)
  $s1 = $mon.Sample()
  Start-Sleep -Milliseconds 500
  $s2 = $mon.Sample()
  Start-Sleep -Milliseconds 2600
  $s3 = $mon.Sample()
  if ($s3.Adapters.Count -lt 1) { throw "No network adapters detected" }
  Write-Host ("   PASS: Host=$($s3.Hostname) Adapter=$($s3.ActiveAdapter.Name) LinkMbps=$([Math]::Round($s3.ActiveAdapter.LinkSpeedBps/1e6,1)) Online=$($s3.Online) Ping=$($s3.InternetPingMs)ms Apps=$($s3.ActiveApps.Count)")

  Write-Host "4. Verifying Top-Right 160x55 CornerTileForm & FlyoutDashboardForm creation..."
  $ctx = New-Object LaptopSpeedMeter.SpeedMeterContext($tmpData)
  if ($ctx.Tile.Width -ne 160 -or $ctx.Tile.Height -ne 55) { throw "Tile size mismatch: $($ctx.Tile.Width)x$($ctx.Tile.Height)" }
  $ctx.RefreshAll()
  $ctx.Flyout.Show()
  [System.Windows.Forms.Application]::DoEvents()
  $ctx.Flyout.StepVisuals()
  [System.Windows.Forms.Application]::DoEvents()
  $ctx.Flyout.Hide()
  $ctx.ExitApp()
  Write-Host "   PASS: CornerTileForm (160x55 at $($ctx.Tile.Location.X),$($ctx.Tile.Location.Y)) & FlyoutDashboardForm initialized & painted cleanly."
} finally {
  Remove-Item -Recurse -Force -ErrorAction SilentlyContinue $tmpData
}

Write-Host "ALL NATIVE VERIFICATION CHECKS PASSED."
