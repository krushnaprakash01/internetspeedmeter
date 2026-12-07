using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;

namespace LaptopSpeedMeter
{
    public sealed class AdapterInfo
    {
        public string Id;
        public string Name;
        public string Description;
        public string Status;
        public bool IsVpn;
        public long LinkSpeedBps;
        public string IPv4;
        public string Gateway;
        public long TotalRxBytes;
        public long TotalTxBytes;
        public double RxBytesPerSec;
        public double TxBytesPerSec;
        public double RxPacketsPerSec;
        public double TxPacketsPerSec;
        public long Errors;
        public long Discards;
    }

    public sealed class ProcessSocketInfo
    {
        public string ProcessName;
        public int Pid;
        public int SocketCount;
        public string Endpoints;
    }

    public sealed class TelemetrySample
    {
        public DateTime Timestamp;
        public double RxBytesPerSec;
        public double TxBytesPerSec;
        public double PingMs;
    }

    public sealed class TelemetrySnapshot
    {
        public string Hostname;
        public AdapterInfo ActiveAdapter;
        public List<AdapterInfo> Adapters = new List<AdapterInfo>();
        public bool VpnActive;
        public double RxBytesPerSec;
        public double TxBytesPerSec;
        public double RxPacketsPerSec;
        public double TxPacketsPerSec;
        public long SessionRxBytes;
        public long SessionTxBytes;
        public double SessionPeakRxBps;
        public double SessionPeakTxBps;
        public double InternetPingMs = -1;
        public double GatewayPingMs = -1;
        public double JitterMs;
        public double PacketLossPct;
        public bool Online;
        public List<ProcessSocketInfo> ActiveApps = new List<ProcessSocketInfo>();
    }

    public sealed class SpeedTestProgress
    {
        public bool Running;
        public string Phase = "Idle";
        public int ProgressPct;
        public double LiveMbps;
        public double IdlePingMs;
        public double IdleJitterMs;
        public double DownloadMbps;
        public double UploadMbps;
        public double LoadedDownloadPingMs;
        public double LoadedUploadPingMs;
        public string BufferbloatGrade = "--";
        public double BufferbloatDeltaMs;
        public string Error;
    }

    public sealed class NetworkMonitor
    {
        private sealed class CounterPrev
        {
            public long RxBytes;
            public long TxBytes;
            public long RxPkts;
            public long TxPkts;
        }

        private readonly LocalDataStore _store;
        private readonly Dictionary<string, CounterPrev> _prevCounters = new Dictionary<string, CounterPrev>();
        private long _prevTick;
        private readonly double _tickFreq = Stopwatch.Frequency;
        private bool _hasBaseline = false;
        private string _lastTrackedAdapterId;
        private long _lastTrackedRx = -1;
        private long _lastTrackedTx = -1;

        private readonly object _sync = new object();
        private readonly List<TelemetrySample> _history = new List<TelemetrySample>(650);
        private readonly Queue<int> _pingWindow = new Queue<int>(24);

        private double _internetPingMs = -1;
        private double _gatewayPingMs = -1;
        private double _jitterMs = 0;
        private double _lastValidRtt = -1;
        private double _packetLossPct = 0;
        private bool _online = false;
        private string _currentGatewayIp;
        private List<ProcessSocketInfo> _cachedApps = new List<ProcessSocketInfo>();
        private DateTime _lastHealthCheck = DateTime.MinValue;
        private DateTime _lastAppsCheck = DateTime.MinValue;
        private int _healthBusy = 0;
        private int _appsBusy = 0;

        public long SessionRxBytes { get; private set; }
        public long SessionTxBytes { get; private set; }
        public double SessionPeakRxBps { get; private set; }
        public double SessionPeakTxBps { get; private set; }

        private CancellationTokenSource _speedTestCts;
        public SpeedTestProgress SpeedTestState { get; private set; }

        public NetworkMonitor(LocalDataStore store)
        {
            _store = store;
            SpeedTestState = new SpeedTestProgress();
            _prevTick = Stopwatch.GetTimestamp();
            ServicePointManager.SecurityProtocol = SecurityProtocolType.Tls12 | SecurityProtocolType.Tls11 | SecurityProtocolType.Tls;
            ServicePointManager.DefaultConnectionLimit = 16;
            ServicePointManager.Expect100Continue = false;
        }

        public void ResetSession()
        {
            lock (_sync)
            {
                SessionRxBytes = 0;
                SessionTxBytes = 0;
                SessionPeakRxBps = 0;
                SessionPeakTxBps = 0;
            }
        }

        public List<TelemetrySample> GetHistoryCopy(int maxPoints)
        {
            lock (_sync)
            {
                int count = _history.Count;
                if (count <= maxPoints) return new List<TelemetrySample>(_history);
                return _history.GetRange(count - maxPoints, maxPoints);
            }
        }

        public TelemetrySnapshot Sample()
        {
            long nowTick = Stopwatch.GetTimestamp();
            double dtSec = (nowTick - _prevTick) / _tickFreq;
            if (dtSec < 0.05) dtSec = Math.Max(0.1, _store.Settings.SampleIntervalMs / 1000.0);
            _prevTick = nowTick;

            var allNics = NetworkInterface.GetAllNetworkInterfaces();
            var list = new List<AdapterInfo>();
            bool vpnActive = false;

            foreach (var ni in allNics)
            {
                if (ni.NetworkInterfaceType == NetworkInterfaceType.Loopback) continue;

                string name = ni.Name ?? "";
                string desc = ni.Description ?? "";
                string status = ni.OperationalStatus.ToString();
                bool isVpn = Regex.IsMatch(name + " " + desc, @"VPN|TAP-Windows|WireGuard|Tunnel|Nord|Proton", RegexOptions.IgnoreCase);
                if (isVpn && status == "Up") vpnActive = true;

                long rxBytes = 0, txBytes = 0, rxPkts = 0, txPkts = 0, errs = 0, discs = 0;
                try
                {
                    var st = ni.GetIPStatistics();
                    rxBytes = st.BytesReceived;
                    txBytes = st.BytesSent;
                    rxPkts = st.UnicastPacketsReceived;
                    txPkts = st.UnicastPacketsSent;
                    errs = st.IncomingPacketsWithErrors + st.OutgoingPacketsWithErrors;
                    discs = st.IncomingPacketsDiscarded + st.OutgoingPacketsDiscarded;
                }
                catch { }

                double rxRate = 0, txRate = 0, rxPps = 0, txPps = 0;
                CounterPrev prev;
                if (_hasBaseline && _prevCounters.TryGetValue(ni.Id, out prev))
                {
                    long dRx = Math.Max(0, rxBytes - prev.RxBytes);
                    long dTx = Math.Max(0, txBytes - prev.TxBytes);
                    long dRxP = Math.Max(0, rxPkts - prev.RxPkts);
                    long dTxP = Math.Max(0, txPkts - prev.TxPkts);

                    rxRate = dRx / dtSec;
                    txRate = dTx / dtSec;
                    rxPps = dRxP / dtSec;
                    txPps = dTxP / dtSec;
                }

                _prevCounters[ni.Id] = new CounterPrev
                {
                    RxBytes = rxBytes,
                    TxBytes = txBytes,
                    RxPkts = rxPkts,
                    TxPkts = txPkts
                };

                string ipv4 = "";
                string gw = "";
                try
                {
                    var ipProps = ni.GetIPProperties();
                    foreach (var ua in ipProps.UnicastAddresses)
                    {
                        if (ua.Address.AddressFamily == AddressFamily.InterNetwork)
                        {
                            ipv4 = ua.Address.ToString();
                            break;
                        }
                    }
                    foreach (var g in ipProps.GatewayAddresses)
                    {
                        if (g.Address.AddressFamily == AddressFamily.InterNetwork)
                        {
                            gw = g.Address.ToString();
                            break;
                        }
                    }
                }
                catch { }

                list.Add(new AdapterInfo
                {
                    Id = ni.Id,
                    Name = name,
                    Description = desc,
                    Status = status,
                    IsVpn = isVpn,
                    LinkSpeedBps = ni.Speed > 0 ? ni.Speed : 0,
                    IPv4 = ipv4,
                    Gateway = gw,
                    TotalRxBytes = rxBytes,
                    TotalTxBytes = txBytes,
                    RxBytesPerSec = rxRate,
                    TxBytesPerSec = txRate,
                    RxPacketsPerSec = rxPps,
                    TxPacketsPerSec = txPps,
                    Errors = errs,
                    Discards = discs
                });
            }

            _hasBaseline = true;
            var active = SelectAdapter(list, _store.Settings.AdapterPreference);

            if (active != null)
            {
                _currentGatewayIp = active.Gateway;
                if (_lastTrackedAdapterId == active.Id && _lastTrackedRx >= 0)
                {
                    long dRx = Math.Max(0, active.TotalRxBytes - _lastTrackedRx);
                    long dTx = Math.Max(0, active.TotalTxBytes - _lastTrackedTx);
                    SessionRxBytes += dRx;
                    SessionTxBytes += dTx;

                    var today = _store.GetTodayUsage();
                    today.RxBytes += dRx;
                    today.TxBytes += dTx;
                    if (active.RxBytesPerSec > today.PeakRxBytesPerSec) today.PeakRxBytesPerSec = active.RxBytesPerSec;
                    if (active.TxBytesPerSec > today.PeakTxBytesPerSec) today.PeakTxBytesPerSec = active.TxBytesPerSec;
                }
                _lastTrackedAdapterId = active.Id;
                _lastTrackedRx = active.TotalRxBytes;
                _lastTrackedTx = active.TotalTxBytes;

                if (active.RxBytesPerSec > SessionPeakRxBps) SessionPeakRxBps = active.RxBytesPerSec;
                if (active.TxBytesPerSec > SessionPeakTxBps) SessionPeakTxBps = active.TxBytesPerSec;
            }

            double curRx = active != null ? active.RxBytesPerSec : 0;
            double curTx = active != null ? active.TxBytesPerSec : 0;

            lock (_sync)
            {
                _history.Add(new TelemetrySample
                {
                    Timestamp = DateTime.Now,
                    RxBytesPerSec = curRx,
                    TxBytesPerSec = curTx,
                    PingMs = _internetPingMs
                });
                if (_history.Count > 600) _history.RemoveAt(0);
            }

            // Trigger background health & active apps poll cleanly without blocking UI thread
            if ((DateTime.UtcNow - _lastHealthCheck).TotalMilliseconds > 2400 && Interlocked.CompareExchange(ref _healthBusy, 1, 0) == 0)
            {
                _lastHealthCheck = DateTime.UtcNow;
                Task.Run(() => UpdateHealthAsync());
            }
            if ((DateTime.UtcNow - _lastAppsCheck).TotalMilliseconds > 3000 && Interlocked.CompareExchange(ref _appsBusy, 1, 0) == 0)
            {
                _lastAppsCheck = DateTime.UtcNow;
                Task.Run(() => UpdateActiveApps());
            }

            return new TelemetrySnapshot
            {
                Hostname = Environment.MachineName,
                ActiveAdapter = active,
                Adapters = list,
                VpnActive = vpnActive,
                RxBytesPerSec = curRx,
                TxBytesPerSec = curTx,
                RxPacketsPerSec = active != null ? active.RxPacketsPerSec : 0,
                TxPacketsPerSec = active != null ? active.TxPacketsPerSec : 0,
                SessionRxBytes = SessionRxBytes,
                SessionTxBytes = SessionTxBytes,
                SessionPeakRxBps = SessionPeakRxBps,
                SessionPeakTxBps = SessionPeakTxBps,
                InternetPingMs = _internetPingMs,
                GatewayPingMs = _gatewayPingMs,
                JitterMs = _jitterMs,
                PacketLossPct = _packetLossPct,
                Online = _online,
                ActiveApps = _cachedApps
            };
        }

        private AdapterInfo SelectAdapter(List<AdapterInfo> adapters, string pref)
        {
            if (adapters == null || adapters.Count == 0) return null;
            if (!string.IsNullOrEmpty(pref) && pref != "auto")
            {
                var exact = adapters.FirstOrDefault(a => a.Id == pref || a.Name == pref);
                if (exact != null) return exact;
            }
            var upPhys = adapters.Where(a => a.Status == "Up" && !a.IsVpn).ToList();
            if (upPhys.Count > 0)
            {
                var wifi = upPhys.FirstOrDefault(a => a.Name.IndexOf("Wi-Fi", StringComparison.OrdinalIgnoreCase) >= 0);
                if (wifi != null) return wifi;
                return upPhys.OrderByDescending(a => a.RxBytesPerSec + a.TxBytesPerSec).First();
            }
            return adapters.FirstOrDefault(a => a.Status == "Up") ?? adapters[0];
        }

        private static double TcpPingMs(string host, int port, int timeoutMs)
        {
            try
            {
                var sw = Stopwatch.StartNew();
                using (var client = new TcpClient())
                {
                    var ar = client.BeginConnect(host, port, null, null);
                    if (!ar.AsyncWaitHandle.WaitOne(timeoutMs)) return -1;
                    client.EndConnect(ar);
                    sw.Stop();
                    return Math.Round(sw.Elapsed.TotalMilliseconds, 1);
                }
            }
            catch
            {
                return -1;
            }
        }

        private static double IcmpPingMs(string host, int timeoutMs)
        {
            if (string.IsNullOrEmpty(host)) return -1;
            try
            {
                using (var p = new Ping())
                {
                    var reply = p.Send(host, timeoutMs);
                    if (reply != null && reply.Status == IPStatus.Success)
                        return reply.RoundtripTime;
                }
            }
            catch { }
            return -1;
        }

        private async Task UpdateHealthAsync()
        {
            try
            {
                double rtt = await Task.Run(() => TcpPingMs("1.1.1.1", 443, 1400));
                if (rtt < 0) rtt = await Task.Run(() => TcpPingMs("8.8.8.8", 53, 1400));

                double gwRtt = -1;
                if (!string.IsNullOrEmpty(_currentGatewayIp))
                {
                    gwRtt = await Task.Run(() => IcmpPingMs(_currentGatewayIp, 900));
                }

                lock (_sync)
                {
                    _online = rtt >= 0;
                    _internetPingMs = rtt;
                    _gatewayPingMs = gwRtt;

                    _pingWindow.Enqueue(_online ? 1 : 0);
                    while (_pingWindow.Count > 20) _pingWindow.Dequeue();
                    int okCount = _pingWindow.Sum();
                    _packetLossPct = _pingWindow.Count > 0
                        ? Math.Round(((_pingWindow.Count - okCount) * 100.0) / _pingWindow.Count, 1)
                        : 0;

                    if (rtt >= 0)
                    {
                        if (_lastValidRtt >= 0)
                        {
                            double diff = Math.Abs(rtt - _lastValidRtt);
                            _jitterMs = Math.Round(_jitterMs + (diff - _jitterMs) / 8.0, 1);
                        }
                        _lastValidRtt = rtt;
                    }
                }
            }
            finally
            {
                Interlocked.Exchange(ref _healthBusy, 0);
            }
        }

        private void UpdateActiveApps()
        {
            try
            {
                var procMap = new Dictionary<int, string>();
                foreach (var p in Process.GetProcesses())
                {
                    try { procMap[p.Id] = p.ProcessName; }
                    catch { }
                    finally { p.Dispose(); }
                }

                var grouped = new Dictionary<string, ProcessSocketInfo>(StringComparer.OrdinalIgnoreCase);
                var epTracker = new Dictionary<string, HashSet<string>>(StringComparer.OrdinalIgnoreCase);

                foreach (string proto in new[] { "TCP", "TCPv6" })
                {
                    var psi = new ProcessStartInfo("netstat.exe", "-ano -p " + proto)
                    {
                        CreateNoWindow = true,
                        UseShellExecute = false,
                        RedirectStandardOutput = true
                    };
                    using (var proc = Process.Start(psi))
                    {
                        string output = proc.StandardOutput.ReadToEnd();
                        proc.WaitForExit(1500);
                        foreach (string rawLine in output.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries))
                        {
                            var m = Regex.Match(rawLine, @"^\s*TCP\s+\S+\s+(\S+)\s+ESTABLISHED\s+(\d+)\s*$");
                            if (!m.Success) continue;
                            string remote = m.Groups[1].Value;
                            if (remote.StartsWith("127.0.0.1:") || remote.StartsWith("[::1]:") || remote.StartsWith("0.0.0.0:")) continue;
                            int pid;
                            if (!int.TryParse(m.Groups[2].Value, out pid)) continue;
                            string pname;
                            if (!procMap.TryGetValue(pid, out pname)) pname = "PID-" + pid;

                            ProcessSocketInfo info;
                            if (!grouped.TryGetValue(pname, out info))
                            {
                                info = new ProcessSocketInfo { ProcessName = pname, Pid = pid, SocketCount = 0, Endpoints = "" };
                                grouped[pname] = info;
                                epTracker[pname] = new HashSet<string>();
                            }
                            info.SocketCount++;
                            if (epTracker[pname].Count < 3) epTracker[pname].Add(remote);
                        }
                    }
                }

                foreach (var kv in grouped)
                {
                    kv.Value.Endpoints = string.Join(", ", epTracker[kv.Key]);
                }

                _cachedApps = grouped.Values.OrderByDescending(x => x.SocketCount).Take(14).ToList();
            }
            catch { }
            finally
            {
                Interlocked.Exchange(ref _appsBusy, 0);
            }
        }

        public void AbortSpeedTest()
        {
            var cts = _speedTestCts;
            if (cts != null)
            {
                try { cts.Cancel(); } catch { }
            }
        }

        public async Task<SpeedTestRecord> RunSpeedTestAsync(Action<SpeedTestProgress> onUpdate)
        {
            if (SpeedTestState.Running) return null;

            _speedTestCts = new CancellationTokenSource();
            var ct = _speedTestCts.Token;
            var st = new SpeedTestProgress { Running = true, Phase = "Measuring Ping & Jitter...", ProgressPct = 5 };
            SpeedTestState = st;
            if (onUpdate != null) onUpdate(st);

            try
            {
                // 1. Idle Ping & Jitter
                var idlePings = new List<double>();
                for (int i = 0; i < 6; i++)
                {
                    ct.ThrowIfCancellationRequested();
                    double rtt = await Task.Run(() => TcpPingMs("1.1.1.1", 443, 1800), ct);
                    if (rtt >= 0) idlePings.Add(rtt);
                    st.ProgressPct = 5 + (i + 1) * 2;
                    if (onUpdate != null) onUpdate(st);
                }

                if (idlePings.Count == 0)
                {
                    throw new Exception("Cannot reach Cloudflare edge (1.1.1.1:443). Check Wi-Fi or internet.");
                }

                idlePings.Sort();
                st.IdlePingMs = idlePings[idlePings.Count / 2];
                double jSum = 0;
                for (int i = 1; i < idlePings.Count; i++) jSum += Math.Abs(idlePings[i] - idlePings[i - 1]);
                st.IdleJitterMs = idlePings.Count > 1 ? Math.Round(jSum / (idlePings.Count - 1), 1) : 0;

                // 2. Multi-stream Download (~5.5s) + Loaded Ping
                st.Phase = "Testing Download Throughput...";
                st.ProgressPct = 20;
                if (onUpdate != null) onUpdate(st);

                long dlBytes = 0;
                var loadedDlPings = new List<double>();
                var dlSw = Stopwatch.StartNew();
                var dlDurationMs = 5500;

                using (var http = new HttpClient { Timeout = TimeSpan.FromSeconds(10) })
                {
                    var dlCancel = CancellationTokenSource.CreateLinkedTokenSource(ct);
                    dlCancel.CancelAfter(dlDurationMs + 1500);

                    var monitorTask = Task.Run(async () =>
                    {
                        int pingTick = 0;
                        while (dlSw.ElapsedMilliseconds < dlDurationMs && !ct.IsCancellationRequested)
                        {
                            await Task.Delay(180, ct);
                            double sec = Math.Max(0.15, dlSw.Elapsed.TotalSeconds);
                            long curBytes = Interlocked.Read(ref dlBytes);
                            st.LiveMbps = Math.Round((curBytes * 8.0) / (sec * 1000000.0), 2);
                            st.ProgressPct = 20 + Math.Min(35, (int)((dlSw.ElapsedMilliseconds / (double)dlDurationMs) * 35));
                            if (pingTick++ % 3 == 0)
                            {
                                double lp = TcpPingMs("1.1.1.1", 443, 1400);
                                if (lp >= 0) lock (loadedDlPings) loadedDlPings.Add(lp);
                            }
                            if (onUpdate != null) onUpdate(st);
                        }
                    }, ct);

                    Func<Task> dlWorker = async () =>
                    {
                        int chunkBytes = 5000000;
                        byte[] buf = new byte[65536];
                        while (dlSw.ElapsedMilliseconds < dlDurationMs && !dlCancel.IsCancellationRequested)
                        {
                            try
                            {
                                using (var resp = await http.GetAsync("https://speed.cloudflare.com/__down?bytes=" + chunkBytes, HttpCompletionOption.ResponseHeadersRead, dlCancel.Token))
                                {
                                    if (!resp.IsSuccessStatusCode)
                                    {
                                        if (chunkBytes > 1000000) { chunkBytes = 1000000; continue; }
                                        break;
                                    }
                                    using (var stream = await resp.Content.ReadAsStreamAsync())
                                    {
                                        while (dlSw.ElapsedMilliseconds < dlDurationMs && !dlCancel.IsCancellationRequested)
                                        {
                                            int n = await stream.ReadAsync(buf, 0, buf.Length, dlCancel.Token);
                                            if (n <= 0) break;
                                            Interlocked.Add(ref dlBytes, n);
                                        }
                                    }
                                }
                            }
                            catch (OperationCanceledException) { break; }
                            catch { break; }
                        }
                    };

                    await Task.WhenAll(dlWorker(), dlWorker(), dlWorker(), dlWorker(), monitorTask);
                }

                ct.ThrowIfCancellationRequested();
                double dlFinalSec = Math.Max(0.25, dlSw.Elapsed.TotalSeconds);
                if (dlBytes <= 0) throw new Exception("Received 0 bytes during download benchmark.");
                st.DownloadMbps = Math.Round((dlBytes * 8.0) / (dlFinalSec * 1000000.0), 2);
                st.LoadedDownloadPingMs = loadedDlPings.Count > 0 ? Math.Round(loadedDlPings.Average(), 1) : st.IdlePingMs;

                // 3. Multi-stream Upload (~5.0s) + Loaded Ping
                st.Phase = "Testing Upload Throughput...";
                st.ProgressPct = 58;
                st.LiveMbps = 0;
                if (onUpdate != null) onUpdate(st);

                long ulBytes = 0;
                var loadedUlPings = new List<double>();
                byte[] ulPayload = new byte[256 * 1024];
                new Random().NextBytes(ulPayload);
                var ulSw = Stopwatch.StartNew();
                var ulDurationMs = 5000;

                using (var http = new HttpClient { Timeout = TimeSpan.FromSeconds(12) })
                {
                    var ulCancel = CancellationTokenSource.CreateLinkedTokenSource(ct);
                    ulCancel.CancelAfter(ulDurationMs + 2500);

                    var monitorTask = Task.Run(async () =>
                    {
                        int pingTick = 0;
                        while (ulSw.ElapsedMilliseconds < ulDurationMs && !ct.IsCancellationRequested)
                        {
                            await Task.Delay(180, ct);
                            double sec = Math.Max(0.15, ulSw.Elapsed.TotalSeconds);
                            long curBytes = Interlocked.Read(ref ulBytes);
                            st.LiveMbps = Math.Round((curBytes * 8.0) / (sec * 1000000.0), 2);
                            st.ProgressPct = 58 + Math.Min(37, (int)((ulSw.ElapsedMilliseconds / (double)ulDurationMs) * 37));
                            if (pingTick++ % 3 == 0)
                            {
                                double lp = TcpPingMs("1.1.1.1", 443, 1400);
                                if (lp >= 0) lock (loadedUlPings) loadedUlPings.Add(lp);
                            }
                            if (onUpdate != null) onUpdate(st);
                        }
                    }, ct);

                    Func<Task> ulWorker = async () =>
                    {
                        while (ulSw.ElapsedMilliseconds < ulDurationMs && !ulCancel.IsCancellationRequested)
                        {
                            try
                            {
                                using (var content = new CountingByteContent(ulPayload, n => Interlocked.Add(ref ulBytes, n), ulCancel.Token))
                                {
                                    using (var resp = await http.PostAsync("https://speed.cloudflare.com/__up", content, ulCancel.Token))
                                    {
                                        if (!resp.IsSuccessStatusCode) break;
                                    }
                                }
                            }
                            catch (OperationCanceledException) { break; }
                            catch { break; }
                        }
                    };

                    await Task.WhenAll(ulWorker(), ulWorker(), ulWorker(), monitorTask);
                }

                ct.ThrowIfCancellationRequested();
                double ulFinalSec = Math.Max(0.25, ulSw.Elapsed.TotalSeconds);
                st.UploadMbps = Math.Round((ulBytes * 8.0) / (ulFinalSec * 1000000.0), 2);
                st.LoadedUploadPingMs = loadedUlPings.Count > 0 ? Math.Round(loadedUlPings.Average(), 1) : st.IdlePingMs;

                double worstLoaded = Math.Max(st.LoadedDownloadPingMs, st.LoadedUploadPingMs);
                double bloatDelta = Math.Max(0, worstLoaded - st.IdlePingMs);
                st.BufferbloatDeltaMs = Math.Round(bloatDelta, 1);
                st.BufferbloatGrade = bloatDelta <= 5 ? "A+" : bloatDelta <= 15 ? "A" : bloatDelta <= 35 ? "B" : bloatDelta <= 75 ? "C" : bloatDelta <= 150 ? "D" : "F";
                st.Phase = "Complete";
                st.ProgressPct = 100;
                st.LiveMbps = st.DownloadMbps;
                st.Running = false;

                var snap = Sample();
                double nicMbps = snap.ActiveAdapter != null && snap.ActiveAdapter.LinkSpeedBps > 0
                    ? Math.Round(snap.ActiveAdapter.LinkSpeedBps / 1000000.0, 1)
                    : 0;

                var rec = new SpeedTestRecord
                {
                    TimestampIso = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss"),
                    IdlePingMs = st.IdlePingMs,
                    IdleJitterMs = st.IdleJitterMs,
                    DownloadMbps = st.DownloadMbps,
                    UploadMbps = st.UploadMbps,
                    LoadedDownloadPingMs = st.LoadedDownloadPingMs,
                    LoadedUploadPingMs = st.LoadedUploadPingMs,
                    BufferbloatGrade = st.BufferbloatGrade,
                    BufferbloatDeltaMs = st.BufferbloatDeltaMs,
                    NicLinkMbps = nicMbps
                };
                _store.SpeedTests.Insert(0, rec);
                if (_store.SpeedTests.Count > 30) _store.SpeedTests.RemoveRange(30, _store.SpeedTests.Count - 30);
                _store.SaveSpeedTests();

                if (onUpdate != null) onUpdate(st);
                return rec;
            }
            catch (OperationCanceledException)
            {
                st.Running = false;
                st.Phase = "Aborted";
                if (onUpdate != null) onUpdate(st);
                return null;
            }
            catch (Exception ex)
            {
                st.Running = false;
                st.Phase = "Error";
                st.Error = ex.Message;
                if (onUpdate != null) onUpdate(st);
                return null;
            }
            finally
            {
                _speedTestCts = null;
            }
        }
    }

    internal sealed class CountingByteContent : HttpContent
    {
        private readonly byte[] _data;
        private readonly Action<int> _onChunk;
        private readonly CancellationToken _token;

        public CountingByteContent(byte[] data, Action<int> onChunk, CancellationToken token)
        {
            _data = data;
            _onChunk = onChunk;
            _token = token;
            Headers.ContentType = new System.Net.Http.Headers.MediaTypeHeaderValue("application/octet-stream");
        }

        protected override async Task SerializeToStreamAsync(System.IO.Stream stream, TransportContext context)
        {
            int offset = 0;
            const int slice = 16384;
            while (offset < _data.Length)
            {
                _token.ThrowIfCancellationRequested();
                int count = Math.Min(slice, _data.Length - offset);
                await stream.WriteAsync(_data, offset, count, _token);
                offset += count;
                _onChunk(count);
            }
        }

        protected override bool TryComputeLength(out long length)
        {
            length = _data.Length;
            return true;
        }
    }
}
