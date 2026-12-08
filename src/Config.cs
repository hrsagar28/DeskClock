using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;

namespace DeskClock
{
    /// <summary>Everything the user can change, kept in a small text file in AppData\Roaming\DeskClock.</summary>
    sealed class Config
    {
        public const int NoPos = int.MinValue;
        public static readonly string[] Keys = { "A", "B", "C", "D" };
        public static readonly string[] Names = { "Bare", "Glass card", "Calendar", "Two time zones" };

        public readonly Dictionary<string, bool> Show = new Dictionary<string, bool> { { "A", true }, { "B", true }, { "C", true }, { "D", true } };
        public readonly Dictionary<string, int> X = new Dictionary<string, int>(), Y = new Dictionary<string, int>();
        public bool Hour24 = false;          // 9:05 PM, or 21:05
        public bool Seconds = true;          // on the glass card
        public string Zone2 = "GMT Standard Time";
        public string Label1 = "Mysuru", Label2 = "London";
        public int Scale = 100;              // percent
        public string BareColor = "white";   // white or black
        public bool OnTop = false;           // off: the clocks sit on the desktop, behind open windows
        public bool Locked = false;          // on: the clocks can't be dragged
        public bool FirstRunDone = false;

        static string FilePath => Path.Combine(Log.Dir, "settings.txt");

        public Config()
        {
            foreach (var k in Keys) { X[k] = NoPos; Y[k] = NoPos; }
        }

        public static Config Load()
        {
            var c = new Config();
            try
            {
                if (!File.Exists(FilePath)) return c;
                foreach (var line in File.ReadAllLines(FilePath))
                {
                    int i = line.IndexOf('=');
                    if (i <= 0) continue;
                    string k = line.Substring(0, i).Trim(), v = line.Substring(i + 1).Trim();
                    switch (k)
                    {
                        case "Hour24": c.Hour24 = v == "1"; break;
                        case "Seconds": c.Seconds = v == "1"; break;
                        case "Zone2": if (v.Length > 0) c.Zone2 = v; break;
                        case "Label1": c.Label1 = v; break;
                        case "Label2": c.Label2 = v; break;
                        case "Scale": if (int.TryParse(v, out int s)) c.Scale = Math.Clamp(s, 60, 200); break;
                        case "BareColor": c.BareColor = v == "black" ? "black" : "white"; break;
                        case "OnTop": c.OnTop = v == "1"; break;
                        case "Locked": c.Locked = v == "1"; break;
                        case "FirstRunDone": c.FirstRunDone = v == "1"; break;
                        default:
                            if (k.Length == 5 && k.StartsWith("Show") && c.Show.ContainsKey(k.Substring(4))) c.Show[k.Substring(4)] = v == "1";
                            else if (k.Length == 4 && k.StartsWith("Pos") && c.X.ContainsKey(k.Substring(3)))
                            {
                                var p = v.Split(',');
                                if (p.Length == 2 && int.TryParse(p[0], NumberStyles.Integer, CultureInfo.InvariantCulture, out int x) && int.TryParse(p[1], NumberStyles.Integer, CultureInfo.InvariantCulture, out int y))
                                { c.X[k.Substring(3)] = x; c.Y[k.Substring(3)] = y; }
                            }
                            break;
                    }
                }
            }
            catch (Exception ex) { Log.Write("settings could not be read: " + ex.Message); }
            return c;
        }

        public void Save()
        {
            try
            {
                Directory.CreateDirectory(Log.Dir);
                var l = new List<string>();
                foreach (var k in Keys) l.Add("Show" + k + "=" + (Show[k] ? "1" : "0"));
                foreach (var k in Keys) if (X[k] != NoPos) l.Add("Pos" + k + "=" + X[k].ToString(CultureInfo.InvariantCulture) + "," + Y[k].ToString(CultureInfo.InvariantCulture));
                l.Add("Hour24=" + (Hour24 ? "1" : "0"));
                l.Add("Seconds=" + (Seconds ? "1" : "0"));
                l.Add("Zone2=" + Zone2);
                l.Add("Label1=" + Label1);
                l.Add("Label2=" + Label2);
                l.Add("Scale=" + Scale.ToString(CultureInfo.InvariantCulture));
                l.Add("BareColor=" + BareColor);
                l.Add("OnTop=" + (OnTop ? "1" : "0"));
                l.Add("Locked=" + (Locked ? "1" : "0"));
                l.Add("FirstRunDone=" + (FirstRunDone ? "1" : "0"));
                File.WriteAllLines(FilePath, l);
            }
            catch (Exception ex) { Log.Write("settings could not be saved: " + ex.Message); }
        }

        // ── start with Windows: one entry under the user's own Run key ──
        const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";

        public static bool StartsWithWindows
        {
            get
            {
                try { using (var k = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(RunKey)) return k?.GetValue("DeskClock") != null; }
                catch { return false; }
            }
            set
            {
                try
                {
                    using (var k = Microsoft.Win32.Registry.CurrentUser.CreateSubKey(RunKey))
                    {
                        if (value) k.SetValue("DeskClock", "\"" + Environment.ProcessPath + "\" --startup");
                        else k.DeleteValue("DeskClock", false);
                    }
                }
                catch (Exception ex) { Log.Write("start with Windows could not be changed: " + ex.Message); }
            }
        }

        public TimeZoneInfo SecondZone()
        {
            try { return TimeZoneInfo.FindSystemTimeZoneById(Zone2); }
            catch { return TimeZoneInfo.Utc; }
        }
    }
}
