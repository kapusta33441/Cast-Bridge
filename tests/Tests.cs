using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

internal static class Tests
{
    private static int count;
    private static void Check(bool ok, string message)
    {
        if (!ok) throw new Exception(message);
        Console.WriteLine("PASS " + message);
        count++;
    }

    [STAThread]
    public static int Main(string[] args)
    {
        string temp = Path.Combine(Path.GetTempPath(), "CastBridge-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(temp);
        try
        {
            string file = Path.Combine(temp, "settings.xml");
            var config = new Settings { Name = "Living room", Theme = 1, Resolution = 0, Rate = 1, Sound = false };
            config.Save(file);
            config.Save(file);
            Check(Settings.Load(file).Arguments() == "-rc uxplay.conf -n \"Living room\" -nh -d 1 -nofreeze -avdec -s 1280x720 -fps 60 -a", "settings and arguments");
            Check(new[] { "", "-a", "a\" -d", "a\nb", "a..b", "a\\", new string('A', 51) }.All(s => !Settings.ValidName(s)), "input rejected");
            File.WriteAllText(file, "<Settings><Rate>80</Rate></Settings>");
            try { Settings.Load(file); throw new Exception("Invalid settings accepted"); }
            catch (InvalidDataException) { Check(true, "invalid settings blocked"); }
            string unused;
            Check(Receiver.Check(temp, true, out unused) == Problem.Engine, "missing engine");
            Directory.CreateDirectory(Path.Combine(temp, "bin"));
            File.WriteAllText(Path.Combine(temp, "bin", "uxplay.exe"), "");
            Check(Receiver.Check(temp, true, out unused) == Problem.Plugins, "missing plugins");
            var session = new Session { State = Phase.Starting };
            session.Read("Initialized server socket(s)");
            Check(session.State == Phase.Starting, "no premature readiness");
            session.Read("register_dnssd: advertised AirPlay service");
            session.Read("connection request from Test Phone (iPhone) with deviceID = 0");
            Check(session.State == Phase.Waiting && session.Device == null, "request is not a connection");
            session.Read("raop_rtp_mirror starting mirroring");
            Check(session.State == Phase.Connected && session.Device == "Test Phone", "connected device");
            session.Read("Open connections: 0");
            Check(session.State == Phase.Waiting && session.Device == null, "disconnect");
            session.Read("start audio connection, format ALAC");
            Check(session.State == Phase.Connected, "audio-only connection");
            session.Read("Open connections: 0");
            session.Read("Error initialising socket 10013");
            Check(session.Issue == Problem.Firewall, "firewall hint");
            var broken = new Receiver(temp);
            broken.Start(config);
            WaitFor(() => !broken.Running);
            Check(broken.Poll(new List<string>()).State == Phase.Error, "launch failure");
            Environment.SetEnvironmentVariable("AIRPLAY_UCRT64", temp);
            Environment.SetEnvironmentVariable("GST_PLUGIN_PATH", temp);
            Environment.SetEnvironmentVariable("GST_PLUGIN_SYSTEM_PATH_1_0", temp);
            Check(Receiver.Runtime() == Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "runtime"), "always use local runtime");
            var receiver = new Receiver();
            if (args.Contains("integration"))
            {
                for (int i = 0; i < 2; i++)
                {
                    receiver.Start(config);
                    receiver.Start(config);
                    var lines = new List<string>();
                    WaitFor(() => !receiver.Running || receiver.Poll(lines).State == Phase.Waiting);
                    var live = receiver.Poll(lines);
                    if (live.State == Phase.Error) Console.Error.WriteLine(String.Join(Environment.NewLine, lines));
                    Check(live.State == Phase.Waiting && !String.IsNullOrEmpty(live.Address),
                        "UxPlay registered with IPv4 " + live.Address);
                    Check(Process.GetProcessesByName("uxplay").Length == 1, "single engine");
                    using (var process = Process.GetProcessById(receiver.ChildId))
                    {
                        Check(process.MainModule.FileName.Equals(Path.Combine(Receiver.Runtime(), "bin", "uxplay.exe"),
                            StringComparison.OrdinalIgnoreCase), "bundled engine path");
                        foreach (ProcessModule module in process.Modules)
                            if (module.FileName.IndexOf(@"\msys64\", StringComparison.OrdinalIgnoreCase) >= 0)
                                throw new Exception("External runtime module: " + module.ModuleName);
                    }
                    if (i == 1)
                    {
                        using (var child = Process.GetProcessById(receiver.ChildId)) child.Kill();
                        WaitFor(() => !receiver.Running);
                        Check(receiver.Poll(new List<string>()).State == Phase.Error, "unexpected engine exit");
                    }
                    else
                    {
                        Check(receiver.Stop().Wait(5000) && receiver.Poll(lines).State == Phase.Off, "stop");
                    }
                }
            }
            if (args.Contains("screenshots")) Screens(file, args.Contains("integration"));
            Console.WriteLine(count + " checks passed");
            return 0;
        }
        catch (Exception e) { Console.Error.WriteLine(e); return 1; }
        finally
        {
            if (Directory.GetParent(temp).FullName == Path.GetFullPath(Path.GetTempPath()).TrimEnd('\\'))
                Directory.Delete(temp, true);
        }
    }

    private static void WaitFor(Func<bool> done)
    {
        var clock = Stopwatch.StartNew();
        while (!done())
        {
            if (clock.Elapsed.TotalSeconds > 40) throw new TimeoutException();
            Thread.Sleep(60);
        }
    }

    private static void Screens(string file, bool integration)
    {
        new Settings { Theme = 0 }.Save(file);
        var app = new Application();
        var signal = new EventWaitHandle(false, EventResetMode.AutoReset);
        var shell = new Shell(signal, file);
        Window window = shell.Window;
        int stage = 0;
        int attempts = 0;
        Exception failure = null;
        var timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(580) };
        Action<string> click = id => ((Button)window.FindName(id)).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        timer.Tick += delegate {
            try
            {
                switch (stage++)
                {
                    case 0: Capture(window, "light"); click("Options"); break;
                    case 1: Capture(window, "settings-light"); click("Theme1"); click("Lang1"); break;
                    case 2: Capture(window, "settings-dark"); click("Home"); break;
                    case 3: Capture(window, "dark"); click("Diagnostics"); break;
                    case 4:
                        Capture(window, "diagnostics-dark");
                        click("Clear");
                        Check(((RichTextBox)window.FindName("Journal")).Document.Blocks.Count == 0, "clear log");
                        click("Options"); click("Lang0"); click("Theme0"); click("Diagnostics"); break;
                    case 5: Capture(window, "diagnostics-light"); click("Home"); window.WindowState = WindowState.Minimized; break;
                    case 6: Check(!window.IsVisible, "minimize to tray"); signal.Set(); break;
                    case 7:
                        Check(window.IsVisible, "restore from tray");
                        Check(Settings.Load(file).Language == 0 && Settings.Load(file).Theme == 0, "UI persistence");
                        if (integration) click("Action");
                        else window.Close();
                        break;
                    case 8:
                        if (((TextBlock)window.FindName("Status")).Text != "Ожидание подключения")
                        {
                            if (++attempts > 55) throw new TimeoutException("UI start");
                            stage--; break;
                        }
                        Check(true, "UI start");
                        click("Action"); break;
                    case 9:
                        Check(((TextBlock)window.FindName("Status")).Text == "Остановлен", "UI stop");
                        click("Action"); break;
                    case 10: timer.Stop(); window.Close(); break;
                }
            }
            catch (Exception ex) { failure = ex; timer.Stop(); window.Close(); }
        };
        timer.Start();
        app.Run(window);
        if (failure != null) throw failure;
        if (integration) Check(Process.GetProcessesByName("uxplay").Length == 0, "exit cleanup");
    }

    private static void Capture(Window window, string name)
    {
        var address = (TextBlock)window.FindName("Address");
        string original = address.Text;
        address.Text = "•••.•••.•••.•••";
        var visual = (FrameworkElement)window.Content;
        visual.UpdateLayout();
        var image = new RenderTargetBitmap((int)Math.Ceiling(visual.ActualWidth), (int)Math.Ceiling(visual.ActualHeight),
            96, 96, PixelFormats.Pbgra32);
        image.Render(visual);
        var png = new PngBitmapEncoder();
        png.Frames.Add(BitmapFrame.Create(image));
        using (var file = File.Create("docs/" + name + ".png")) png.Save(file);
        address.Text = original;
    }
}
