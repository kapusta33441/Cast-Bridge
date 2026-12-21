using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;
using Microsoft.Win32;
using Forms = System.Windows.Forms;
using Shapes = System.Windows.Shapes;

internal static class Program
{
    [STAThread]
    public static int Main()
    {
        bool owner;
        using (var mutex = new Mutex(true, @"Local\CastBridge.Receiver", out owner))
        using (var activate = new EventWaitHandle(false, EventResetMode.AutoReset, @"Local\CastBridge.Show"))
        {
            if (!owner) { activate.Set(); return 0; }
            try
            {
                var app = new Application();
                var shell = new Shell(activate, Settings.FileName);
                return app.Run(shell.Window);
            }
            catch (Exception e)
            {
                MessageBox.Show(e.GetBaseException().Message, "CastBridge", MessageBoxButton.OK, MessageBoxImage.Error);
                return 1;
            }
        }
    }
}

internal sealed class Shell
{
    internal readonly Window Window;
    private readonly string file;
    private readonly Receiver receiver = new Receiver();
    private readonly DispatcherTimer timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(150) };
    private readonly Forms.NotifyIcon tray = new Forms.NotifyIcon();
    private readonly Forms.ContextMenuStrip menu = new Forms.ContextMenuStrip();
    private readonly System.Drawing.Icon icon;
    private readonly TextBox homeName, settingsName;
    private readonly RichTextBox journal;
    private readonly Button action;
    private readonly Dictionary<string, string[]> labels = new Dictionary<string, string[]>();
    private readonly List<FrameworkElement> localized = new List<FrameworkElement>();
    private readonly string[] pages = { "Main", "Preferences", "Logs" };
    private readonly string[] tabs = { "Home", "Options", "Diagnostics" };
    private Settings settings;
    private Session last = new Session();
    private bool editing, closing, stopped, stopPending;
    private int page;
    private string localIP;
    private Problem health;
    private string healthInfo = "";
    private bool firewallBlock;
    private int checkId;
    private bool English { get { return settings.Language == 1; } }
    private string T(string ru, string en) { return English ? en : ru; }
    private TControl Find<TControl>(string name) where TControl : class { return (TControl)Window.FindName(name); }
    private TextBlock Label(string name) { return Find<TextBlock>(name); }
    private Button Btn(string name) { return Find<Button>(name); }
    private CheckBox Toggle(string name) { return Find<CheckBox>(name); }
    private Brush Paint(string name) { return (Brush)Window.Resources[name]; }
    private static FrameworkElement Load(string name)
    {
        using (Stream stream = Assembly.GetExecutingAssembly().GetManifestResourceStream(name))
            return (FrameworkElement)XamlReader.Load(stream);
    }

    internal Shell(EventWaitHandle activate, string path)
    {
        file = path;
        bool damaged = false;
        try { settings = Settings.Load(file); }
        catch (Exception) { settings = new Settings(); damaged = true; }
        Window = (Window)Load("Shell.xaml");
        Window.Height = Math.Min(Window.Height, SystemParameters.WorkArea.Height);
        Window.Width = Math.Min(Window.Width, SystemParameters.WorkArea.Width);
        Find<ContentControl>("Art").Content = Load("Devices.xaml");
        icon = System.Drawing.Icon.ExtractAssociatedIcon(Assembly.GetExecutingAssembly().Location);
        Window.Icon = System.Windows.Interop.Imaging.CreateBitmapSourceFromHIcon(icon.Handle, Int32Rect.Empty,
            System.Windows.Media.Imaging.BitmapSizeOptions.FromEmptyOptions());
        Find<Image>("Brand").Source = Window.Icon;
        homeName = Find<TextBox>("ReceiverName");
        settingsName = Find<TextBox>("SettingsName");
        journal = Find<RichTextBox>("Journal");
        journal.Document.Blocks.Clear();
        journal.Document.PagePadding = new Thickness(0);
        action = Btn("Action");
        CollectLabels(Window);
        for (int i = 0; i < tabs.Length; i++)
        {
            int index = i;
            Btn(tabs[i]).Click += delegate { Navigate(index); };
        }
        BindGroup("Theme", 3, i => settings.Theme = i);
        BindGroup("Lang", 2, i => settings.Language = i);
        BindGroup("Size", 3, i => settings.Resolution = i);
        BindGroup("Fps", 2, i => settings.Rate = i);
        Toggle("Login").Click += delegate {
            try { Settings.AtLogin = Toggle("Login").IsChecked == true; }
            catch (Exception ex) { Toggle("Login").IsChecked = false; Warn(ex); }
        };
        Toggle("Tray").Click += delegate { settings.Tray = Toggle("Tray").IsChecked == true; Save(); };
        Toggle("Audio").Click += delegate { settings.Sound = Toggle("Audio").IsChecked == true; Save(); CheckHealth(); };
        Toggle("Auto").Click += delegate { settings.AutoStart = Toggle("Auto").IsChecked == true; Save(); };
        homeName.TextChanged += delegate { EditName(homeName, settingsName); };
        settingsName.TextChanged += delegate { EditName(settingsName, homeName); };
        homeName.LostKeyboardFocus += delegate { CommitName(); };
        settingsName.LostKeyboardFocus += delegate { CommitName(); };
        Btn("Reset").Click += delegate {
            if (MessageBox.Show(Window, T("Вернуть исходные настройки и выключить автозапуск?", "Restore defaults and disable launch at sign-in?"),
                "CastBridge", MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes) return;
            try { Settings.AtLogin = false; }
            catch (Exception ex) { Warn(ex); return; }
            settings = new Settings();
            Populate();
            Save();
            CheckHealth();
        };
        Btn("Copy").Click += delegate {
            try
            {
                string content = LogText();
                if (content.Length == 0) return;
                Clipboard.SetText(content);
                Label("Feedback").Text = T("Журнал скопирован", "Log copied");
            }
            catch (Exception e) { Warn(e); }
        };
        Btn("Clear").Click += delegate { receiver.Clear(); journal.Document.Blocks.Clear(); Label("Feedback").Text = ""; };
        Btn("Export").Click += delegate {
            var dialog = new SaveFileDialog { FileName = "CastBridge.log.txt", Filter = "Text (*.txt)|*.txt" };
            if (dialog.ShowDialog(Window) != true) return;
            try { File.WriteAllText(dialog.FileName, LogText(), Encoding.UTF8); Label("Feedback").Text = T("Журнал сохранён", "Log saved"); }
            catch (Exception ex) { Warn(ex); }
        };
        action.Click += delegate { SwitchReceiver(); };
        tray.Icon = icon;
        tray.ContextMenuStrip = menu;
        tray.DoubleClick += delegate { Restore(); };
        menu.Items.Add("", null, delegate { Restore(); });
        menu.Items.Add("", null, delegate { SwitchReceiver(); });
        menu.Items.Add("", null, delegate { Window.Close(); });
        Window.StateChanged += delegate {
            if (settings.Tray && Window.WindowState == WindowState.Minimized && !closing)
            {
                tray.Visible = true;
                Window.Hide();
            }
        };
        Window.Closing += async (sender, e) => {
            if (stopped) return;
            e.Cancel = true;
            if (closing) return;
            closing = true;
            Window.IsEnabled = false;
            timer.Stop();
            await receiver.Stop();
            stopped = true;
            await Window.Dispatcher.InvokeAsync(Window.Close);
        };
        Window.Closed += delegate {
            SystemEvents.UserPreferenceChanged -= PreferenceChanged;
            tray.Visible = false;
            tray.Dispose();
            menu.Dispose();
            icon.Dispose();
        };
        timer.Tick += delegate {
            if (activate.WaitOne(0)) Restore();
            Refresh();
        };
        Window.Loaded += delegate {
            SystemEvents.UserPreferenceChanged += PreferenceChanged;
            timer.Start();
            CheckHealth();
            if (damaged)
            {
                Navigate(2);
                Append(T("Ошибка чтения настроек. Загружены исходные значения.", "ERROR reading preferences. Using defaults."));
            }
            if (settings.AutoStart) SwitchReceiver();
        };
        Populate();
    }

    private void Restore()
    {
        if (closing) return;
        Window.Show();
        Window.WindowState = WindowState.Normal;
        Window.Activate();
        tray.Visible = false;
    }

    private void Warn(Exception ex)
    {
        Append("ERROR  " + ex.Message);
        MessageBox.Show(Window, ex.Message, "CastBridge", MessageBoxButton.OK, MessageBoxImage.Warning);
    }

    private void Save()
    {
        try { settings.Save(file); }
        catch (Exception e) { Warn(e); }
    }

    private void EditName(TextBox source, TextBox target)
    {
        if (editing) return;
        editing = true;
        target.Text = source.Text;
        editing = false;
        ValidateName();
    }

    private void ValidateName()
    {
        bool ok = Settings.ValidName(homeName.Text.Trim());
        string help = T("Латиница и цифры, до 50 символов", "Latin letters and digits, up to 50 characters");
        Label("Validation").Text = ok ? "" : help;
        Label("SettingsHint").Text = ok ? T("Также допустимы пробел, точка, дефис и _", "Spaces, dots, hyphens and _ are also allowed") : help;
        Label("SettingsHint").Foreground = Paint(ok ? "Muted" : "Error");
        action.IsEnabled = !stopPending && (receiver.Running || ok);
    }

    private void CommitName()
    {
        string value = homeName.Text.Trim();
        if (Settings.ValidName(value) && value != settings.Name)
        {
            settings.Name = value;
            Save();
        }
    }

    private void BindGroup(string id, int count, Action<int> change)
    {
        for (int i = 0; i < count; i++)
        {
            int index = i;
            Btn(id + i).Click += delegate { change(index); Save(); UpdateAppearance(); };
        }
    }

    private void Populate()
    {
        homeName.Text = settingsName.Text = settings.Name;
        Toggle("Tray").IsChecked = settings.Tray;
        Toggle("Audio").IsChecked = settings.Sound;
        Toggle("Auto").IsChecked = settings.AutoStart;
        try { Toggle("Login").IsChecked = Settings.AtLogin; }
        catch (Exception) { Toggle("Login").IsEnabled = false; }
        UpdateAppearance();
    }

    private void CollectLabels(DependencyObject parent)
    {
        var element = parent as FrameworkElement;
        if (element != null && element.Tag is string)
        {
            localized.Add(element);
            string tag = (string)element.Tag;
            labels[tag] = tag.Split('|');
        }
        foreach (var child in LogicalTreeHelper.GetChildren(parent).OfType<DependencyObject>()) CollectLabels(child);
    }

    private void PreferenceChanged(object sender, UserPreferenceChangedEventArgs args)
    {
        Window.Dispatcher.BeginInvoke(new Action(delegate {
            if (!closing && settings.Theme == 2) UpdateAppearance();
        }));
    }

    private void UpdateAppearance()
    {
        bool dark = settings.Theme == 1;
        if (settings.Theme == 2)
        {
            try { dark = Convert.ToInt32(Registry.GetValue(@"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize", "AppsUseLightTheme", 1)) == 0; }
            catch (Exception) { dark = false; }
        }
        string[] names = { "Base", "Panel", "Input", "Line", "Ink", "Muted", "Faint", "Primary", "Accent", "Tint", "Error", "Live", "HeroA", "HeroB" };
        string[] hex = dark
            ? "10131C 191E2B 232B3D 30394D F3F6FF B1BDD6 7584A2 4864E6 9BACFF 2B3656 FF9C9C 63E6B1 21294B 17253C".Split(' ')
            : "F3F5FB FFFFFF F0F3FA E0E5F0 141D37 53617B 7B89A3 405BDE 3853CA E7ECFF B62E44 007958 EAEAFF DBECFF".Split(' ');
        for (int i = 0; i < names.Length; i++)
        {
            Color color = (Color)ColorConverter.ConvertFromString("#" + hex[i]);
            Window.Resources[names[i]] = names[i].StartsWith("Hero") ? (object)color : new SolidColorBrush(color);
        }
        foreach (var element in localized)
        {
            string[] parts = labels[(string)element.Tag];
            string value = parts[English && parts.Length > 1 ? 1 : 0];
            if (element is TextBlock) ((TextBlock)element).Text = value;
            else ((ContentControl)element).Content = value;
        }
        Select("Theme", 3, settings.Theme);
        Select("Lang", 2, settings.Language);
        Select("Size", 3, settings.Resolution);
        Select("Fps", 2, settings.Rate);
        menu.Items[0].Text = T("Открыть CastBridge", "Open CastBridge");
        menu.Items[2].Text = T("Выйти", "Quit");
        Label("Feedback").Text = T("Перед отправкой проверьте журнал на личные данные.", "Review the log for private information before sharing.");
        Navigate(page);
        Render(last);
        DisplayHealth();
    }

    private void Select(string id, int count, int selected)
    {
        for (int i = 0; i < count; i++)
        {
            var b = Btn(id + i);
            b.Background = Paint(i == selected ? "Primary" : "Input");
            b.Foreground = i == selected ? Brushes.White : Paint("Ink");
        }
    }

    private void Navigate(int index)
    {
        page = index;
        for (int i = 0; i < pages.Length; i++)
        {
            var pane = Find<FrameworkElement>(pages[i]);
            pane.Visibility = i == page ? Visibility.Visible : Visibility.Collapsed;
            Btn(tabs[i]).Background = i == page ? Paint("Tint") : Brushes.Transparent;
            Btn(tabs[i]).Foreground = Paint(i == page ? "Accent" : "Muted");
            if (i == page && SystemParameters.ClientAreaAnimation)
                pane.BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation(.6, 1, TimeSpan.FromMilliseconds(170)));
        }
        if (page == 2) CheckHealth();
    }

    private async void CheckHealth()
    {
        int id = ++checkId;
        bool audio = settings.Sound;
        string info = null, ip = null;
        bool blocked = false;
        var result = await Task.Run(delegate {
            try
            {
                ip = Receiver.LocalAddress();
                string root = Receiver.Runtime();
                var issue = Receiver.Check(root, audio, out info);
                if (issue == Problem.None)
                    blocked = Firewall.HasBlock(Path.Combine(root, "bin", "uxplay.exe"));
                return issue;
            }
            catch (Exception e) { info = e.Message; return Problem.Launch; }
        });
        if (closing || id != checkId) return;
        localIP = ip;
        health = result;
        firewallBlock = blocked;
        healthInfo = info;
        DisplayHealth();
        if (health == Problem.None && page == 2)
        {
            Append(DateTime.Now.ToString("HH:mm:ss  ") + T("Проверка файлов UxPlay и GStreamer завершена.", "UxPlay and GStreamer file check completed."));
            if (blocked) Append("WARNING  " + Describe(Problem.Firewall));
        }
        else if (health != Problem.None && page == 2) Append("ERROR  " + Describe(health));
        Render(last);
    }

    private void DisplayHealth()
    {
        Label("Health").Foreground = Paint(health == Problem.None && !firewallBlock ? "Live" : "Error");
        Label("Health").Text = firewallBlock ? Describe(Problem.Firewall) : health == Problem.None
            ? T("Файлы UxPlay и плагинов GStreamer найдены", "UxPlay and GStreamer plugin files found")
            : Describe(health) + "  " + healthInfo;
    }

    private string Describe(Problem issue)
    {
        switch (issue)
        {
            case Problem.Engine: return T("Нет UxPlay. Распакуйте весь архив или переустановите CastBridge.", "UxPlay missing. Extract the full ZIP or reinstall CastBridge.");
            case Problem.Plugins: return T("Повреждена папка runtime. Распакуйте архив заново.", "Incomplete runtime. Extract the ZIP again or reinstall.");
            case Problem.Firewall: return T("Проверьте доступ uxplay.exe в брандмауэре Windows.", "Check Windows Firewall access for uxplay.exe.");
            case Problem.Discovery: return T("Ошибка mDNS. Проверьте сеть и правила для uxplay.exe.", "mDNS failed. Check the network and firewall rules for uxplay.exe.");
            case Problem.Timeout: return T("Нет ответа UxPlay. Проверьте сеть и журнал.", "UxPlay timed out. Check networking and the log.");
            case Problem.Busy: return T("UxPlay уже запущен. Остановите другой приёмник.", "UxPlay is already running. Stop the other receiver.");
            case Problem.Config: return T("Восстановите uxplay.conf из архива.", "Restore uxplay.conf from the archive.");
            case Problem.Exited: return T("UxPlay завершился. Подробности в диагностике.", "UxPlay exited. See Diagnostics for details.");
            case Problem.Stop: return T("Ошибка остановки UxPlay. Откройте диагностику.", "Could not stop UxPlay. See Diagnostics.");
            default: return T("Ошибка запуска. Проверьте журнал диагностики.", "Launch failed. Check Diagnostics.");
        }
    }

    private void SwitchReceiver()
    {
        if (stopPending || closing) return;
        if (receiver.Running)
        {
            stopPending = true;
            receiver.Stop();
        }
        else
        {
            if (!Settings.ValidName(homeName.Text.Trim())) { Navigate(0); homeName.Focus(); return; }
            CommitName();
            receiver.Start(settings);
        }
        Refresh();
    }

    private void Refresh()
    {
        var lines = new List<string>();
        var snapshot = receiver.Poll(lines);
        bool atEnd = journal.VerticalOffset + journal.ViewportHeight >= journal.ExtentHeight - 6;
        foreach (string line in lines) Append(line);
        if (atEnd && lines.Count > 0) journal.ScrollToEnd();
        if (!receiver.Running) stopPending = false;
        if (stopPending) snapshot.State = Phase.Stopping;
        if (last.State != snapshot.State || last.Address != snapshot.Address || last.Device != snapshot.Device ||
            last.Issue != snapshot.Issue || homeName.IsEnabled == receiver.Running)
            Render(snapshot);
        last = snapshot;
    }

    private void Render(Session session)
    {
        string[] states = English
            ? new[] { "Stopped", "Starting", "Waiting for connection", "Device connected", "Error", "Stopping" }
            : new[] { "Остановлен", "Запуск", "Ожидание подключения", "Устройство подключено", "Ошибка", "Остановка" };
        Phase state = session.State;
        bool active = receiver.Running;
        bool waiting = state == Phase.Waiting;
        string color = state == Phase.Error ? "Error" : state == Phase.Connected ? "Live" : state == Phase.Off ? "Muted" : "Accent";
        Label("Status").Text = states[(int)state];
        Label("Status").Foreground = Paint(color);
        var halo = Find<Shapes.Ellipse>("Halo");
        halo.Fill = Find<Shapes.Ellipse>("Dot").Fill = Paint(color);
        halo.BeginAnimation(UIElement.OpacityProperty, waiting && SystemParameters.ClientAreaAnimation ?
            new DoubleAnimation(.12, .48, TimeSpan.FromSeconds(1.1)) { AutoReverse = true, RepeatBehavior = RepeatBehavior.Forever } : null);
        string detail = T("Экран и звук iPhone на вашем компьютере", "Mirror iPhone video and audio to your PC");
        if (!settings.Sound) detail = T("Приём звука выключен", "Audio reception is off");
        if (waiting) detail = T("Выберите это имя в «Повторе экрана» на iPhone.", "Choose this name in Screen Mirroring on iPhone.");
        if (state == Phase.Connected) detail = session.Device ?? T("Активный сеанс AirPlay", "Active AirPlay session");
        if (state == Phase.Starting) detail = T("Запуск UxPlay и публикация в сети…", "Starting UxPlay and advertising on the network…");
        if (state == Phase.Stopping) detail = T("Завершение сеанса…", "Ending session…");
        if (state == Phase.Off && health != Problem.None) detail = Describe(health);
        if (waiting && firewallBlock) detail = Describe(Problem.Firewall);
        if (session.Issue != Problem.None) detail = Describe(session.Issue);
        Label("Detail").Text = detail;
        Label("Address").Text = (active ? session.Address : localIP) ?? "—";
        Label("ActionLabel").Text = active ? T("Остановить", "Stop") : T("Запустить", "Start");
        Find<Shapes.Path>("PlayIcon").Data = Geometry.Parse(active ? "M0 0H13V13H0Z" : "M0 0L13 8L0 16Z");
        action.Background = active ? new SolidColorBrush(Color.FromRgb(184, 55, 82)) : Paint("Primary");
        homeName.IsEnabled = settingsName.IsEnabled = Btn("Reset").IsEnabled = Find<StackPanel>("StreamControls").IsEnabled = !active;
        Label("Saved").Text = active ? T("Для изменения параметров трансляции остановите приёмник.", "Stop the receiver to edit streaming settings.")
            : T("Изменения сохраняются автоматически.", "Changes are saved automatically.");
        menu.Items[1].Text = Label("ActionLabel").Text;
        tray.Text = "CastBridge · " + Label("Status").Text;
        ValidateName();
    }

    private void Append(string line)
    {
        var entry = new Paragraph(new Run(line)) { Margin = new Thickness(0, 0, 0, 3) };
        if (Regex.IsMatch(line, @"error|failed|missing|ошибка", RegexOptions.IgnoreCase))
            entry.SetResourceReference(TextElement.ForegroundProperty, "Error");
        journal.Document.Blocks.Add(entry);
        while (journal.Document.Blocks.Count > 500) journal.Document.Blocks.Remove(journal.Document.Blocks.FirstBlock);
    }

    private string LogText() { return new TextRange(journal.Document.ContentStart, journal.Document.ContentEnd).Text.TrimEnd(); }
}
