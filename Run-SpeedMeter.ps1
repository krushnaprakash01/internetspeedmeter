$ErrorActionPreference = 'Stop'
$rootDir = Split-Path -Parent $MyInvocation.MyCommand.Path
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

Add-Type -Path $sources -ReferencedAssemblies $refs
[LaptopSpeedMeter.ProgramEntry]::Run($rootDir)
