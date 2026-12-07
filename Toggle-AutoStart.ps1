param(
  [ValidateSet('status', 'enable', 'disable', 'shortcut')]
  [string]$Action = 'status'
)

$ErrorActionPreference = 'Stop'
$rootDir = Split-Path -Parent $MyInvocation.MyCommand.Path
$vbsPath = Join-Path $rootDir 'Launch-SpeedMeter.vbs'
$runKey = 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Run'
$valName = 'LaptopInternetSpeedMeter'

switch ($Action) {
  'enable' {
    Set-ItemProperty -Path $runKey -Name $valName -Value ("wscript.exe `"" + $vbsPath + "`"")
    Write-Output "Auto-Start ENABLED: $valName -> $vbsPath"
  }
  'disable' {
    Remove-ItemProperty -Path $runKey -Name $valName -ErrorAction SilentlyContinue
    Write-Output "Auto-Start DISABLED"
  }
  'shortcut' {
    $desktop = [Environment]::GetFolderPath('Desktop')
    $lnk = Join-Path $desktop 'Internet Speed Meter.lnk'
    $ico = Join-Path $rootDir 'assets\speedmeter.ico'
    $sh = New-Object -ComObject WScript.Shell
    $sc = $sh.CreateShortcut($lnk)
    $sc.TargetPath = 'wscript.exe'
    $sc.Arguments = "`"$vbsPath`""
    $sc.WorkingDirectory = $rootDir
    $sc.Description = 'Laptop Internet Speed Meter (Offline Top-Right Widget)'
    if (Test-Path $ico) {
      $sc.IconLocation = "$ico,0"
    }
    $sc.Save()
    Write-Output "Shortcut created: $lnk"
  }
  default {
    $cur = Get-ItemProperty -Path $runKey -Name $valName -ErrorAction SilentlyContinue
    if ($cur) {
      Write-Output "Auto-Start is ON ($($cur.$valName))"
    } else {
      Write-Output "Auto-Start is OFF"
    }
  }
}
