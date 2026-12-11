using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using Microsoft.Win32;

namespace TouchpadBooster
{
    internal sealed class Settings
    {
        public bool Enabled = true;
        public double Boost = 2.0;      // 1.0x .. 8.0x
        public int Precision = 3;       // 0 = off, 1..10
        public bool TouchpadOnly = true;
        public bool FirstRun = true;

        private static string Folder
        {
            get { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "TouchpadBooster"); }
        }

        private static string FilePath
        {
            get { return Path.Combine(Folder, "settings.ini"); }
        }

        public Booster.Config ToConfig()
        {
            var c = new Booster.Config();
            c.Enabled = Enabled;
            c.Boost = Boost;
            c.Threshold = Precision <= 0 ? 0 : Precision * 2.0; // px per event where full boost kicks in
            c.TouchpadOnly = TouchpadOnly;
            return c;
        }

        public static Settings Load()
        {
            var s = new Settings();
            try
            {
                if (!File.Exists(FilePath)) return s;
                var map = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                foreach (var raw in File.ReadAllLines(FilePath, Encoding.UTF8))
                {
                    int eq = raw.IndexOf('=');
                    if (eq <= 0) continue;
                    map[raw.Substring(0, eq).Trim()] = raw.Substring(eq + 1).Trim();
                }
                string v;
                bool b;
                double d;
                int i;
                if (map.TryGetValue("Enabled", out v) && bool.TryParse(v, out b)) s.Enabled = b;
                if (map.TryGetValue("Boost", out v) && double.TryParse(v, NumberStyles.Float, CultureInfo.InvariantCulture, out d)) s.Boost = Math.Max(1.0, Math.Min(8.0, d));
                if (map.TryGetValue("Precision", out v) && int.TryParse(v, NumberStyles.Integer, CultureInfo.InvariantCulture, out i)) s.Precision = Math.Max(0, Math.Min(10, i));
                if (map.TryGetValue("TouchpadOnly", out v) && bool.TryParse(v, out b)) s.TouchpadOnly = b;
                s.FirstRun = false;
            }
            catch (Exception) { }
            return s;
        }

        public void Save()
        {
            try
            {
                Directory.CreateDirectory(Folder);
                var sb = new StringBuilder();
                sb.AppendLine("Enabled=" + Enabled);
                sb.AppendLine("Boost=" + Boost.ToString("0.0", CultureInfo.InvariantCulture));
                sb.AppendLine("Precision=" + Precision.ToString(CultureInfo.InvariantCulture));
                sb.AppendLine("TouchpadOnly=" + TouchpadOnly);
                File.WriteAllText(FilePath, sb.ToString(), Encoding.UTF8);
                FirstRun = false;
            }
            catch (Exception) { }
        }
    }

    internal static class Startup
    {
        private const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
        private const string ValueName = "TouchpadBooster";

        private static string Command
        {
            get { return "\"" + System.Windows.Forms.Application.ExecutablePath + "\" --tray"; }
        }

        public static bool IsEnabled()
        {
            try
            {
                using (var key = Registry.CurrentUser.OpenSubKey(RunKey, false))
                {
                    var v = key == null ? null : key.GetValue(ValueName) as string;
                    return v != null;
                }
            }
            catch (Exception) { return false; }
        }

        /// <summary>If start-up is on but the exe has moved, point the entry at the new location.</summary>
        public static void RefreshPath()
        {
            if (IsEnabled()) SetEnabled(true);
        }

        public static void SetEnabled(bool on)
        {
            try
            {
                using (var key = Registry.CurrentUser.CreateSubKey(RunKey))
                {
                    if (on) key.SetValue(ValueName, Command);
                    else key.DeleteValue(ValueName, false);
                }
            }
            catch (Exception) { }
        }
    }
}
