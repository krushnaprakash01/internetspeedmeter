# Laptop Internet Speed Meter (Offline Native Windows Widget)

[**Open Internet Speed Meter website**](https://krushnaprakash01.github.io/internetspeedmeter/) · [NetDial on Microsoft Store](https://apps.microsoft.com/detail/9PN4RXWN0K59)

[![Download Android test APK](https://img.shields.io/badge/Download_Android_APK-0.1.2_test-14765D?style=for-the-badge)](https://github.com/krushnaprakash01/internetspeedmeter/releases/download/android-v0.1.2/InternetSpeedMeter-0.1.2-test.apk)  
[Direct APK download](https://github.com/krushnaprakash01/internetspeedmeter/releases/download/android-v0.1.2/InternetSpeedMeter-0.1.2-test.apk) · [Scan QR code](https://krushnaprakash01.github.io/internetspeedmeter/images/android-qr-012.png) · Android 8.0+ · Test build verified on the Android 16 emulator. Physical phone testing pending.

A **100% offline, browser-free native Windows 11 desktop application** 

- **Zero Browser / Zero Localhost Web Server**: Pure native `.NET` WinForms + GDI+ hardware-buffered desktop application.
- **Top-Right 160×55 Toggle Widget**: Compact Always-on-Top floating meter anchored to the top-right corner of your laptop screen showing live Download, Upload, unit, ping, and load bar.
- **One-Click Expandable Native Flyout**: Left-click the 160×55 corner widget to open or collapse the full animated dashboard directly underneath it (click again or press `Esc` to collapse).
- **Automatic Windows Login Startup**: Configured in `HKCU\Software\Microsoft\Windows\CurrentVersion\Run` so it starts silently every time you turn on your laptop.

## Quick Controls

- **Left-Click Top-Right 160×55 Widget**: Toggle full live dashboard flyout
- **Drag Widget**: Move anywhere on screen (or right-click → **Snap Tile to Top-Right**)
- **Right-Click Widget / System Tray Icon**:
  - Switch Tile Size: **160×55 Corner Widget**, **55×55 Micro Square**, **82×64 Corner Tile**, or **218×46 Wide Pill**
  - Switch Speed Unit: **Auto**, **Mbps**, **Kbps**, **Gbps**, **bps**, **MB/s**, **KB/s**, **MiB/s**, **KiB/s**
  - Toggle **Windows Login Auto-Start**
  - **Exit Speed Meter**
- **Manual Launch Anytime**: Double-click `Launch-SpeedMeter.vbs` (or `Launch-SpeedMeter.bat`).

## Features Inside the Native Flyout

1. **Live Meter**: 60fps spring-physics speedometer gauge with directional Fiber Packet Flow particles, real-time Spline/Stepped/Bars oscilloscope, simultaneous Multi-Unit Matrix (`Mbps`, `Kbps`, `MB/s`, `KB/s`, `MiB/s`, `KiB/s`), Router/Internet ping, Jitter, Packet Loss, 1 GB ETA, and Workload Readiness.
2. **Speed Test**: Native multi-stream throughput + Bufferbloat (`A+`–`F`) benchmark saved locally.
3. **Units & ETA**: Interactive multi-unit converter and File Size Download ETA calculator.
4. **Apps & Log**: Live active laptop apps (`netstat` socket counts & endpoints), Session & Today traffic counters, Reset Session, and CSV export (`data\exports\`).
5. **Motion & App**: Animation presets (`HyperKinetic`, `FluidGlass`, `TelemetryScope`, `Static`), particle & spring toggles, Obsidian Dark / Arctic Light themes, tile opacity, adapter selector, and Windows Auto-Start toggle.
