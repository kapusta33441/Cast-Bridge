using System;
using System.IO;
using System.Text.RegularExpressions;
using System.Xml;
using System.Xml.Serialization;
using Microsoft.Win32;

public sealed class Settings
{
    public string Name = "AirPlay Windows";
    public int Theme = 2;
    public int Language;
    public bool Tray = true;
    public bool AutoStart;
    public int Resolution = 1;
    public int Rate;
    public bool Sound = true;

    public static readonly string Folder = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "CastBridge");
    public static readonly string FileName = Path.Combine(Folder, "settings.xml");
    private const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";

    public static bool ValidName(string value)
    {
        return value != null && Regex.IsMatch(value, @"\A[A-Za-z0-9][A-Za-z0-9 _.-]{0,49}\z")
            && value == value.Trim() && !value.EndsWith(".") && !value.Contains("..");
    }

    public void Validate()
    {
        if (!ValidName(Name) || Theme < 0 || Theme > 2 || Language < 0 || Language > 1 ||
            Resolution < 0 || Resolution > 2 || Rate < 0 || Rate > 1)
            throw new InvalidDataException("Invalid CastBridge settings");
    }

    public string Arguments()
    {
        Validate();
        string[] sizes = { "1280x720", "1920x1080", "2560x1440" };
        return "-rc uxplay.conf -n \"" + Name + "\" -nh -d 1 -nofreeze -avdec -s " +
            sizes[Resolution] + " -fps " + (Rate == 0 ? "30" : "60") + (Sound ? "" : " -a");
    }

    public static Settings Load(string path)
    {
        if (!File.Exists(path)) return new Settings();
        var options = new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit, MaxCharactersInDocument = 8192 };
        using (var xml = XmlReader.Create(path, options))
        {
            var loaded = (Settings)new XmlSerializer(typeof(Settings)).Deserialize(xml);
            loaded.Validate();
            return loaded;
        }
    }

    public void Save(string path)
    {
        Validate();
        Directory.CreateDirectory(Path.GetDirectoryName(path));
        string temp = path + "." + Guid.NewGuid().ToString("N");
        try
        {
            using (var file = File.Create(temp)) new XmlSerializer(typeof(Settings)).Serialize(file, this);
            if (File.Exists(path)) File.Replace(temp, path, null);
            else File.Move(temp, path);
        }
        finally { if (File.Exists(temp)) File.Delete(temp); }
    }

    public static bool AtLogin
    {
        get { return Registry.GetValue(@"HKEY_CURRENT_USER\" + RunKey, "CastBridge", null) is string; }
        set
        {
            using (var key = Registry.CurrentUser.CreateSubKey(RunKey))
            {
                if (value) key.SetValue("CastBridge", "\"" + System.Reflection.Assembly.GetExecutingAssembly().Location + "\"");
                else key.DeleteValue("CastBridge", false);
            }
        }
    }
}
