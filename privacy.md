# NetDial - Internet Speed Meter privacy policy

Krushnaprakash Bhende · Effective 12 December 2026

NetDial is a Windows desktop app. You can monitor speeds and usage without an account or an internet connection. The app has no ads, analytics service or automatic crash reporting. It does not send your usage history, personal files or logs to the developer.

## What stays on your PC

The app reads network interface counters, adapter details and connection state from Windows. It uses your computer name in the dashboard. The Apps tab can display local process names, process IDs, socket counts and remote addresses reported by Windows. It reads connection metadata without inspecting packet contents.

Local files include your settings and selected adapter, plan and usage caps, daily totals, time-stamped history, speed test results and optional reports. A speed test record can include the adapter name, connection type, link speed and plan speeds. Error logs can include local file paths and exception details. The app may copy settings, usage, results and CSV exports from a previous local installation.

The default data directory is `%LOCALAPPDATA%\InternetSpeedMeter`. Windows can redirect packaged app files to per-user package storage. Minute history defaults to 90 days. You can change the retention period under History. The app keeps up to 200 speed test results and rotates the local error log. Settings, daily totals, backups and exports may remain until you remove them.

## When the app uses your network

Both recurring checks are off by default. A previously enabled schedule can persist across updates. Turn off background latency in **Setup** and scheduled tests in **Speed** for passive operation. Avoid starting a manual test or diagnosis if you want no test traffic.

- **Background latency** checks your gateway, Cloudflare at `1.1.1.1` and, if needed, Google at `8.8.8.8`.
- **Slow-internet check** reads Wi-Fi signal locally when available. It checks the gateway and responding route hops, tests reachability and sends test DNS queries for `example.com` and a generated subdomain to the configured resolver. It also asks Cloudflare's public resolver about `example.com`. These are test names unrelated to your browsing history.
- **Speed tests** send and receive generated data using Cloudflare's speed test service. They can use substantial bandwidth and count toward metered data allowances. The schedule on the Speed tab can repeat them in the background.

A network destination can see your source IP address, request timing and test traffic. Its operator handles those requests under its own policies. See [Cloudflare's privacy policy](https://www.cloudflare.com/privacypolicy/) and [Google Public DNS privacy information](https://developers.google.com/speed/public-dns/privacy).

## Your choices

**Setup → Copy diagnostics** previews the app version, operating system, processor architecture, runtime and log entry count. Copying requires confirmation. **Diag → Copy Summary** can include adapter names, local or upstream addresses and test results. Anything you copy can be available to other apps and to clipboard history or sync if enabled in Windows. Review summaries and exported files before sharing them.

To clear stored data, exit the app from its tray menu, save any reports you want to keep and remove the app's own data folder. For a packaged installation, use Windows app settings to reset the app if available. Separately remove any reports, original legacy data and copies you saved elsewhere. Clearing settings also resets your preferences.

## Contact

For privacy questions, contact Krushnaprakash Bhende through [the project's support page](https://github.com/krushnaprakash01/internetspeedmeter/issues). Issues are public. Please omit personal details, IP addresses and raw log files.
