using System;
using System.Collections.Generic;
using System.IO;
using System.Web.Script.Serialization;

namespace LaptopSpeedMeter
{
    public sealed class SpeedValueParts
    {
        public string NumberText;
        public string UnitText;
        public string FullText;
        public double NumericValue;
    }

    public static class SpeedUnits
    {
        public static readonly string[] AllUnits = new[]
        {
            "Auto", "Mbps", "Kbps", "Gbps", "bps", "MB/s", "KB/s", "MiB/s", "KiB/s"
        };

        public static double ConvertFromBytesPerSec(double bytesPerSec, string unit)
        {
            double safe = (double.IsNaN(bytesPerSec) || double.IsInfinity(bytesPerSec) || bytesPerSec < 0) ? 0 : bytesPerSec;
            double bits = safe * 8.0;
            switch (unit)
            {
                case "bps": return bits;
                case "Kbps": return bits / 1000.0;
                case "Mbps": return bits / 1000000.0;
                case "Gbps": return bits / 1000000000.0;
                case "B/s": return safe;
                case "KB/s": return safe / 1000.0;
                case "MB/s": return safe / 1000000.0;
                case "GB/s": return safe / 1000000000.0;
                case "KiB/s": return safe / 1024.0;
                case "MiB/s": return safe / (1024.0 * 1024.0);
                case "GiB/s": return safe / (1024.0 * 1024.0 * 1024.0);
                default: return bits / 1000000.0;
            }
        }

        public static double ToBytesPerSec(double value, string unit)
        {
            if (double.IsNaN(value) || double.IsInfinity(value) || value <= 0) return 0;
            switch (unit)
            {
                case "bps": return value / 8.0;
                case "Kbps": return (value * 1000.0) / 8.0;
                case "Mbps": return (value * 1000000.0) / 8.0;
                case "Gbps": return (value * 1000000000.0) / 8.0;
                case "B/s": return value;
                case "KB/s": return value * 1000.0;
                case "MB/s": return value * 1000000.0;
                case "GB/s": return value * 1000000000.0;
                case "KiB/s": return value * 1024.0;
                case "MiB/s": return value * 1024.0 * 1024.0;
                case "GiB/s": return value * 1024.0 * 1024.0 * 1024.0;
                default: return (value * 1000000.0) / 8.0;
            }
        }

        public static SpeedValueParts FormatSpeed(double bytesPerSec, string unit)
        {
            double safe = (double.IsNaN(bytesPerSec) || double.IsInfinity(bytesPerSec) || bytesPerSec < 0) ? 0 : bytesPerSec;
            string effectiveUnit = unit;

            if (string.IsNullOrEmpty(effectiveUnit) || effectiveUnit == "Auto")
            {
                double bits = safe * 8.0;
                if (bits >= 1000000000.0) effectiveUnit = "Gbps";
                else if (bits >= 1000000.0) effectiveUnit = "Mbps";
                else if (bits >= 1000.0) effectiveUnit = "Kbps";
                else effectiveUnit = "bps";
            }

            double val = ConvertFromBytesPerSec(safe, effectiveUnit);
            string num;
            if (effectiveUnit == "bps" || effectiveUnit == "B/s")
            {
                num = Math.Round(val).ToString("0");
            }
            else if (effectiveUnit == "Kbps" || effectiveUnit == "KB/s" || effectiveUnit == "KiB/s")
            {
                num = val >= 100 ? Math.Round(val).ToString("0") : val.ToString("0.0");
            }
            else if (effectiveUnit == "Gbps")
            {
                num = val.ToString("0.00");
            }
            else
            {
                num = val >= 100 ? val.ToString("0.0") : val.ToString("0.00");
            }

            return new SpeedValueParts
            {
                NumberText = num,
                UnitText = effectiveUnit,
                FullText = num + " " + effectiveUnit,
                NumericValue = val
            };
        }

        public static string FormatCompactNumber(double val)
        {
            if (val <= 0.004) return "0.0";
            if (val >= 1000) return Math.Round(val).ToString("0");
            if (val >= 100) return Math.Round(val).ToString("0");
            if (val >= 10) return val.ToString("0.0");
            return val.ToString("0.0");
        }

        public static string FormatDataVolume(double bytes, bool decimalMode = false)
        {
            double safe = (double.IsNaN(bytes) || double.IsInfinity(bytes) || bytes < 0) ? 0 : bytes;
            double baseUnit = decimalMode ? 1000.0 : 1024.0;
            string[] labels = decimalMode
                ? new[] { "B", "KB", "MB", "GB", "TB" }
                : new[] { "B", "KiB", "MiB", "GiB", "TiB" };

            if (safe < baseUnit) return Math.Round(safe).ToString("0") + " B";
            int idx = 0;
            double v = safe;
            while (v >= baseUnit && idx < labels.Length - 1)
            {
                v /= baseUnit;
                idx++;
            }
            return (v >= 100 ? v.ToString("0.0") : v.ToString("0.00")) + " " + labels[idx];
        }

        public static string FormatEta(double totalBytes, double bytesPerSec)
        {
            if (double.IsNaN(bytesPerSec) || double.IsInfinity(bytesPerSec) || bytesPerSec <= 512) return "Idle";
            double secs = totalBytes / bytesPerSec;
            if (secs > 365 * 86400) return "> 1 yr";
            if (secs < 1) return "< 1s";
            if (secs < 60) return secs.ToString("0.0") + "s";
            int mins = (int)(secs / 60);
            int remS = (int)Math.Round(secs % 60);
            if (mins < 60) return mins + "m " + remS + "s";
            int hrs = mins / 60;
            int remM = mins % 60;
            if (hrs < 24) return hrs + "h " + remM + "m";
            return (hrs / 24) + "d " + (hrs % 24) + "h";
        }
    }

    public sealed class AppSettings
    {
        public string Unit = "Auto";
        public string AdapterPreference = "auto";
        public int SampleIntervalMs = 500;
        public string TileMode = "tile160"; // tile160 (160x55), micro55 (55x55), tile78 (82x64), pill210 (218x46)
        public int TileX = -1;
        public int TileY = -1;
        public double Opacity = 0.94;
        public bool DarkTheme = true;
        public string MotionPreset = "HyperKinetic"; // HyperKinetic, FluidGlass, TelemetryScope, Static
        public bool ParticlesEnabled = true;
        public bool SpringPhysicsEnabled = true;
        public string WaveformStyle = "Spline"; // Spline, Stepped, Bars
        public bool MotionPaused = false;
        public int HighPingAlertMs = 120;
        public int DailyCapGB = 50;
    }

    public sealed class DailyUsageRecord
    {
        public long RxBytes;
        public long TxBytes;
        public double PeakRxBytesPerSec;
        public double PeakTxBytesPerSec;
    }

    public sealed class SpeedTestRecord
    {
        public string TimestampIso;
        public double IdlePingMs;
        public double IdleJitterMs;
        public double DownloadMbps;
        public double UploadMbps;
        public double LoadedDownloadPingMs;
        public double LoadedUploadPingMs;
        public string BufferbloatGrade;
        public double BufferbloatDeltaMs;
        public double NicLinkMbps;
    }

    public sealed class LocalDataStore
    {
        private readonly string _dataDir;
        private readonly string _settingsPath;
        private readonly string _usagePath;
        private readonly string _speedTestsPath;
        private readonly JavaScriptSerializer _json = new JavaScriptSerializer();

        public AppSettings Settings { get; private set; }
        public Dictionary<string, DailyUsageRecord> UsageDays { get; private set; }
        public List<SpeedTestRecord> SpeedTests { get; private set; }

        public LocalDataStore(string dataDir)
        {
            _dataDir = dataDir;
            Directory.CreateDirectory(_dataDir);
            _settingsPath = Path.Combine(_dataDir, "settings.json");
            _usagePath = Path.Combine(_dataDir, "usage-history.json");
            _speedTestsPath = Path.Combine(_dataDir, "speedtests.json");

            Settings = LoadOrDefault(_settingsPath, new AppSettings());
            UsageDays = LoadOrDefault(_usagePath, new Dictionary<string, DailyUsageRecord>());
            SpeedTests = LoadOrDefault(_speedTestsPath, new List<SpeedTestRecord>());
        }

        private T LoadOrDefault<T>(string path, T fallback)
        {
            try
            {
                if (File.Exists(path))
                {
                    string raw = File.ReadAllText(path);
                    if (!string.IsNullOrWhiteSpace(raw))
                    {
                        var val = _json.Deserialize<T>(raw);
                        if (val != null) return val;
                    }
                }
            }
            catch { }
            return fallback;
        }

        public void SaveSettings()
        {
            SaveAtomic(_settingsPath, Settings);
        }

        public void SaveUsage()
        {
            SaveAtomic(_usagePath, UsageDays);
        }

        public void SaveSpeedTests()
        {
            SaveAtomic(_speedTestsPath, SpeedTests);
        }

        public DailyUsageRecord GetTodayUsage()
        {
            string key = DateTime.Now.ToString("yyyy-MM-dd");
            DailyUsageRecord rec;
            if (!UsageDays.TryGetValue(key, out rec) || rec == null)
            {
                rec = new DailyUsageRecord();
                UsageDays[key] = rec;
            }
            return rec;
        }

        private void SaveAtomic(string path, object obj)
        {
            try
            {
                string tmp = path + ".tmp";
                File.WriteAllText(tmp, _json.Serialize(obj));
                if (File.Exists(path)) File.Delete(path);
                File.Move(tmp, path);
            }
            catch { }
        }
    }
}
