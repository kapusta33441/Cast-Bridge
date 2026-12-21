using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;

internal enum Phase { Off, Starting, Waiting, Connected, Error, Stopping }
internal enum Problem { None, Engine, Plugins, Firewall, Discovery, Timeout, Exited, Launch, Busy, Config, Stop }

internal sealed class Session
{
    public Phase State;
    public Problem Issue;
    public string Address, Device;
    private string candidate;
    private bool registered;

    public void Read(string line)
    {
        if (line.StartsWith("mDNS IPv4 interface: "))
        {
            IPAddress ip;
            if (IPAddress.TryParse(line.Substring(line.IndexOf(':') + 1).Trim(), out ip)) Address = ip.ToString();
        }
        if (line.StartsWith("connection request from "))
        {
            var match = Regex.Match(line, @"^connection request from (.{1,128}) \([^)]*\) with deviceID = ");
            candidate = match.Success ? match.Groups[1].Value : null;
        }
        if (line.StartsWith("register_dnssd: advertised AirPlay service"))
        {
            registered = true;
            State = Phase.Waiting;
        }
        if (registered && (line.StartsWith("Begin streaming to GStreamer video pipeline") ||
            line.StartsWith("raop_rtp_mirror starting mirroring") || line.StartsWith("start audio connection, format ")))
        {
            State = Phase.Connected;
            Device = candidate;
        }
        if (registered && (line.Trim() == "Open connections: 0" || line.Contains("type = RTP_Shutdown") ||
            line.Contains("lost connection with client")))
        {
            State = Phase.Waiting;
            Device = candidate = null;
        }
        if (Regex.IsMatch(line, @"could not initialize dnssd|dnssd_register_.*failed|mdns.*(error|failed)|error (initialising|listening to) (IPv4 )?socket", RegexOptions.IgnoreCase))
            Issue = Problem.Discovery;
        if (Regex.IsMatch(line, @"GStreamer.*(missing|not found|error)|missing.*plugin|no element|could not link", RegexOptions.IgnoreCase))
            Issue = Problem.Plugins;
        if (Regex.IsMatch(line, @"10013\b|permission denied|access forbidden", RegexOptions.IgnoreCase))
            Issue = Problem.Firewall;
    }

    public Session Snapshot() { return (Session)MemberwiseClone(); }
}

internal sealed class Receiver
{
    private readonly object gate = new object();
    private readonly Queue<string> journal = new Queue<string>();
    private Session current = new Session();
    private volatile bool stopping;
    private Task worker;
    private readonly string runtime;
    internal int ChildId { get; private set; }
    public bool Running { get { return worker != null && !worker.IsCompleted; } }

    internal Receiver(string runtimeOverride = null)
    {
        runtime = runtimeOverride ?? Runtime();
    }

    public static string Runtime()
    {
        return Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "runtime");
    }

    public static string LocalAddress()
    {
        try
        {
            foreach (var nic in NetworkInterface.GetAllNetworkInterfaces())
            {
                if (nic.OperationalStatus != OperationalStatus.Up || !nic.SupportsMulticast ||
                    (nic.NetworkInterfaceType != NetworkInterfaceType.Ethernet &&
                     nic.NetworkInterfaceType != NetworkInterfaceType.Wireless80211)) continue;
                if (Regex.IsMatch(nic.Description, "virtual|vpn|hyper-v|wsl", RegexOptions.IgnoreCase)) continue;
                var properties = nic.GetIPProperties();
                if (properties.GatewayAddresses.Count == 0) continue;
                foreach (var entry in properties.UnicastAddresses)
                    if (entry.Address.AddressFamily == AddressFamily.InterNetwork) return entry.Address.ToString();
            }
        }
        catch (NetworkInformationException) { }
        return null;
    }

    public static Problem Check(string root, bool sound, out string missing)
    {
        missing = Path.Combine(root, "bin", "uxplay.exe");
        if (!File.Exists(missing)) return Problem.Engine;
        missing = Path.Combine(root, "libexec", "gstreamer-1.0", "gst-plugin-scanner.exe");
        if (!File.Exists(missing)) return Problem.Plugins;
        foreach (string file in new[] { "libgstreamer-1.0-0.dll", "avcodec-63.dll", "libcrypto-4-x64.dll", "libplist-2.0.dll" })
        {
            missing = Path.Combine(root, "bin", file);
            if (!File.Exists(missing)) return Problem.Plugins;
        }
        var plugins = new List<string> { "coreelements", "app", "libav", "playback", "autodetect", "videoparsersbad", "videoconvertscale", "d3d11" };
        if (sound) plugins.AddRange(new[] { "audioconvert", "audioresample", "level", "volume", "wasapi2" });
        foreach (string name in plugins)
        {
            missing = Path.Combine(root, "lib", "gstreamer-1.0", "libgst" + name + ".dll");
            if (!File.Exists(missing)) return Problem.Plugins;
        }
        missing = null;
        return Problem.None;
    }

    public Session Poll(List<string> lines)
    {
        lock (gate)
        {
            while (journal.Count > 0 && lines.Count < 80) lines.Add(journal.Dequeue());
            return current.Snapshot();
        }
    }

    public void Clear() { lock (gate) journal.Clear(); }

    private void Record(string line)
    {
        if (String.IsNullOrWhiteSpace(line)) return;
        if (line.Length > 1200) line = line.Substring(0, 1200);
        lock (gate)
        {
            current.Read(line);
            if (journal.Count >= 500) journal.Dequeue();
            journal.Enqueue(DateTime.Now.ToString("HH:mm:ss  ") + line);
        }
    }

    private void Fail(Problem issue, string detail)
    {
        Record("ERROR  " + detail);
        lock (gate)
        {
            current.State = Phase.Error;
            current.Issue = issue;
            current.Device = null;
        }
    }

    public void Start(Settings options)
    {
        if (Running) return;
        string arguments = options.Arguments();
        bool sound = options.Sound;
        stopping = false;
        lock (gate) current = new Session { State = Phase.Starting };
        worker = Task.Run(() => Run(arguments, sound));
    }

    public Task Stop()
    {
        stopping = true;
        return worker ?? Task.FromResult(0);
    }

    private void Run(string args, bool sound)
    {
        try
        {
            string root = runtime;
            string missing;
            Problem issue = Check(root, sound, out missing);
            if (issue != Problem.None) { Fail(issue, missing); return; }
            string bin = Path.Combine(root, "bin");
            string exe = Path.Combine(bin, "uxplay.exe");
            int sessionId;
            using (var self = Process.GetCurrentProcess()) sessionId = self.SessionId;
            foreach (var existing in Process.GetProcessesByName("uxplay"))
            {
                using (existing)
                {
                    if (!existing.HasExited && existing.SessionId == sessionId)
                    {
                        Fail(Problem.Busy, "UxPlay is already running.");
                        return;
                    }
                }
            }
            string folder = AppDomain.CurrentDomain.BaseDirectory;
            if (!File.Exists(Path.Combine(folder, "uxplay.conf")))
            {
                Fail(Problem.Config, "Missing uxplay.conf");
                return;
            }
            var info = new ProcessStartInfo(exe, args) {
                WorkingDirectory = folder, UseShellExecute = false, CreateNoWindow = true,
                RedirectStandardOutput = true, RedirectStandardError = true,
                StandardOutputEncoding = Encoding.UTF8, StandardErrorEncoding = Encoding.UTF8
            };
            info.EnvironmentVariables["PATH"] = bin + ";" + Environment.SystemDirectory;
            var keys = new List<string>();
            foreach (string key in info.EnvironmentVariables.Keys)
                if (key.StartsWith("GST_", StringComparison.OrdinalIgnoreCase)) keys.Add(key);
            foreach (string key in keys) info.EnvironmentVariables.Remove(key);
            Directory.CreateDirectory(Settings.Folder);
            info.EnvironmentVariables["GST_PLUGIN_SYSTEM_PATH_1_0"] = Path.Combine(root, "lib", "gstreamer-1.0");
            info.EnvironmentVariables["GST_PLUGIN_SCANNER_1_0"] = Path.Combine(root, "libexec", "gstreamer-1.0", "gst-plugin-scanner.exe");
            info.EnvironmentVariables["GST_REGISTRY_1_0"] = Path.Combine(Settings.Folder, "gst-x64.bin");
            if (stopping) return;
            using (var job = new ProcessJob())
            using (var process = new Process { StartInfo = info })
            {
                process.OutputDataReceived += (sender, e) => Record(e.Data);
                process.ErrorDataReceived += (sender, e) => Record(e.Data);
                process.Start();
                try
                {
                    ChildId = process.Id;
                    job.Attach(process);
                    process.BeginOutputReadLine();
                    process.BeginErrorReadLine();
                    var timer = Stopwatch.StartNew();
                    while (!process.WaitForExit(100))
                    {
                        bool timedOut;
                        lock (gate) timedOut = current.State == Phase.Starting && timer.Elapsed.TotalSeconds > 35;
                        if (!stopping && !timedOut) continue;
                        if (!process.HasExited) process.Kill();
                        process.WaitForExit();
                        if (!stopping) Fail(Problem.Timeout, "UxPlay startup timeout");
                        return;
                    }
                    process.WaitForExit();
                    if (stopping) return;
                    Problem failure;
                    lock (gate) failure = current.Issue;
                    if (unchecked((uint)process.ExitCode) == 0xC0000135) failure = Problem.Plugins;
                    Fail(failure == Problem.None ? Problem.Exited : failure, "UxPlay exit " + process.ExitCode);
                }
                finally
                {
                    if (!process.HasExited) process.Kill();
                }
            }
        }
        catch (Exception ex) { Fail(stopping ? Problem.Stop : Problem.Launch, ex.Message); }
        finally
        {
            ChildId = 0;
            lock (gate)
                if (stopping && current.Issue != Problem.Stop) current = new Session();
        }
    }
}

// A kernel job also tears down UxPlay and plugin helpers if the GUI crashes.
internal sealed class ProcessJob : IDisposable
{
    [StructLayout(LayoutKind.Sequential)]
    private struct Limits
    {
        public long ProcessTime, JobTime;
        public uint Flags;
        public UIntPtr MinWorkingSet, MaxWorkingSet;
        public uint ActiveProcesses;
        public UIntPtr Affinity;
        public uint Priority, Scheduling;
        public ulong ReadOps, WriteOps, OtherOps, ReadBytes, WriteBytes, OtherBytes;
        public UIntPtr ProcessMemory, JobMemory, PeakProcess, PeakJob;
    }
    [DllImport("kernel32", SetLastError = true)] private static extern IntPtr CreateJobObject(IntPtr attributes, string name);
    [DllImport("kernel32", SetLastError = true)] private static extern bool SetInformationJobObject(IntPtr handle, int type, ref Limits limits, int size);
    [DllImport("kernel32", SetLastError = true)] private static extern bool AssignProcessToJobObject(IntPtr job, IntPtr process);
    [DllImport("kernel32")] private static extern bool CloseHandle(IntPtr handle);
    private IntPtr handle = CreateJobObject(IntPtr.Zero, null);

    public void Attach(Process process)
    {
        var limits = new Limits { Flags = 0x2000 }; // JOB_OBJECT_LIMIT_KILL_ON_JOB_CLOSE
        if (handle == IntPtr.Zero || !SetInformationJobObject(handle, 9, ref limits, Marshal.SizeOf(limits)) ||
            !AssignProcessToJobObject(handle, process.Handle))
            throw new System.ComponentModel.Win32Exception(Marshal.GetLastWin32Error());
    }

    public void Dispose()
    {
        if (handle != IntPtr.Zero) CloseHandle(handle);
        handle = IntPtr.Zero;
    }
}
