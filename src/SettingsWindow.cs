using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Windows.Graphics;

namespace DeskClock
{
    /// <summary>The Settings window: which clocks show, how they look, and how they behave. Changes apply at once.</summary>
    sealed partial class SettingsWindow : Window
    {
        readonly App app;
        readonly IntPtr hwnd;
        readonly Dictionary<string, ToggleSwitch> show = new Dictionary<string, ToggleSwitch>();
        readonly ToggleSwitch hour24, seconds, onTop, locked, startup;
        readonly ComboBox zone, size, bareColor;
        readonly TextBox label1, label2;
        readonly List<TimeZoneInfo> zones;
        static readonly int[] Sizes = { 80, 100, 125, 150 };
        static readonly string[] SizeNames = { "Small", "Medium", "Large", "Extra large" };
        bool loading;

        public IntPtr Handle => hwnd;

        public SettingsWindow(App app)
        {
            this.app = app;
            Title = "DeskClock settings";
            hwnd = WinRT.Interop.WindowNative.GetWindowHandle(this);
            try { SystemBackdrop = new MicaBackdrop(); } catch { }
            try { AppWindow.SetIcon(Path.Combine(AppContext.BaseDirectory, "app.ico")); } catch { }
            double scale = Math.Max(1.0, W32.GetDpiForWindow(hwnd) / 96.0);
            AppWindow.Resize(new SizeInt32((int)(600 * scale), (int)(820 * scale)));

            var cfg = app.Config;
            var page = new StackPanel { Padding = new Thickness(24, 4, 24, 28), MaxWidth = 680 };

            // ── which clocks ──
            page.Children.Add(Header("Clocks on your desktop"));
            string[] about =
            {
                "Large thin numbers straight on the wallpaper",
                "Dark frosted card with seconds and this week's days",
                "Light frosted card with this month's calendar",
                "Your time beside a second city",
            };
            var rows = new List<Border>();
            for (int i = 0; i < Config.Keys.Length; i++)
            {
                string key = Config.Keys[i];
                var t = Switch(on => app.SetShown(key, on));
                show[key] = t;
                rows.Add(Row(Config.Names[i], about[i], t));
            }
            page.Children.Add(Group(rows.ToArray()));

            // ── time ──
            page.Children.Add(Header("Time"));
            hour24 = Switch(on => { cfg.Hour24 = on; app.LookChanged(); });
            seconds = Switch(on => { cfg.Seconds = on; app.LookChanged(); });
            page.Children.Add(Group(
                Row("24-hour clock", "21:05 instead of 9:05 PM", hour24),
                Row("Show seconds", "On the glass card", seconds)));

            // ── two time zones ──
            page.Children.Add(Header("Two time zones"));
            zones = TimeZoneInfo.GetSystemTimeZones().ToList();
            zone = new ComboBox { Width = 300 };
            foreach (var z in zones) zone.Items.Add(z.DisplayName);
            zone.SelectionChanged += (s, e) =>
            {
                if (loading || zone.SelectedIndex < 0) return;
                var z = zones[zone.SelectedIndex];
                cfg.Zone2 = z.Id;
                cfg.Label2 = CityOf(z);
                loading = true; label2.Text = cfg.Label2; loading = false;
                app.LookChanged();
            };
            label1 = new TextBox { Width = 200, MaxLength = 24 };
            label1.TextChanged += (s, e) => { if (loading) return; cfg.Label1 = label1.Text.Trim(); app.LookChanged(); };
            label2 = new TextBox { Width = 200, MaxLength = 24 };
            label2.TextChanged += (s, e) => { if (loading) return; cfg.Label2 = label2.Text.Trim(); app.LookChanged(); };
            page.Children.Add(Group(
                Row("Your place", "The name shown above your own time", label1),
                Row("Second place", "Which part of the world the other clock follows", zone),
                Row("Its name", "The name shown above the second time", label2)));

            // ── look ──
            page.Children.Add(Header("Look"));
            size = new ComboBox { Width = 160 };
            foreach (var n in SizeNames) size.Items.Add(n);
            size.SelectionChanged += (s, e) => { if (loading || size.SelectedIndex < 0) return; cfg.Scale = Sizes[size.SelectedIndex]; app.LookChanged(); };
            bareColor = new ComboBox { Width = 160 };
            bareColor.Items.Add("White");
            bareColor.Items.Add("Black");
            bareColor.SelectionChanged += (s, e) => { if (loading || bareColor.SelectedIndex < 0) return; cfg.BareColor = bareColor.SelectedIndex == 1 ? "black" : "white"; app.LookChanged(); };
            page.Children.Add(Group(
                Row("Size", "For all four clocks", size),
                Row("Bare clock colour", "White suits dark wallpapers, black suits light ones", bareColor)));

            // ── behaviour ──
            page.Children.Add(Header("Behaviour"));
            onTop = Switch(on => app.SetOnTop(on));
            locked = Switch(on => app.SetLocked(on));
            startup = Switch(on => { Config.StartsWithWindows = on; });
            var reset = new Button { Content = "Reset" };
            reset.Click += (s, e) => app.ResetPlaces();
            page.Children.Add(Group(
                Row("Keep above other windows", "Off: the clocks sit on the desktop, behind your open windows", onTop),
                Row("Lock positions", "Stops a clock being dragged by mistake", locked),
                Row("Put the clocks back", "Returns every clock to where it first appeared", reset),
                Row("Start with Windows", "The clocks come back by themselves after a restart", startup)));

            // ── foot ──
            var hint = new TextBlock
            {
                Text = "Drag a clock to move it. Right-click a clock, or the DeskClock icon near the taskbar clock, for the menu.",
                Style = (Style)Application.Current.Resources["Secondary"],
                VerticalAlignment = VerticalAlignment.Center,
            };
            var exit = new Button { Content = "Exit DeskClock" };
            exit.Click += (s, e) => app.Quit();
            var foot = new Grid { ColumnSpacing = 16, Margin = new Thickness(1, 22, 0, 0) };
            foot.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            foot.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            Grid.SetColumn(exit, 1);
            foot.Children.Add(hint);
            foot.Children.Add(exit);
            page.Children.Add(foot);

            Content = new ScrollViewer { Content = page, VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
            Sync();
        }

        /// <summary>Shows what the settings are right now (they can also change from the right-click menu).</summary>
        public void Sync()
        {
            loading = true;
            try
            {
                var cfg = app.Config;
                foreach (var k in Config.Keys) show[k].IsOn = cfg.Show[k];
                hour24.IsOn = cfg.Hour24;
                seconds.IsOn = cfg.Seconds;
                onTop.IsOn = cfg.OnTop;
                locked.IsOn = cfg.Locked;
                startup.IsOn = Config.StartsWithWindows;
                int zi = zones.FindIndex(z => z.Id == cfg.Zone2);
                if (zone.SelectedIndex != zi) zone.SelectedIndex = zi;
                if (label1.Text != cfg.Label1 && label1.FocusState == FocusState.Unfocused) label1.Text = cfg.Label1;
                if (label2.Text != cfg.Label2 && label2.FocusState == FocusState.Unfocused) label2.Text = cfg.Label2;
                int si = Array.IndexOf(Sizes, cfg.Scale);
                if (size.SelectedIndex != si) size.SelectedIndex = si;
                int ci = cfg.BareColor == "black" ? 1 : 0;
                if (bareColor.SelectedIndex != ci) bareColor.SelectedIndex = ci;
            }
            finally { loading = false; }
        }

        /// <summary>A short name for a time zone: its best-known city.</summary>
        static string CityOf(TimeZoneInfo z)
        {
            switch (z.Id)
            {
                case "GMT Standard Time": return "London";
                case "Eastern Standard Time": return "New York";
                case "Central Standard Time": return "Chicago";
                case "Mountain Standard Time": return "Denver";
                case "Pacific Standard Time": return "Los Angeles";
                case "Arabian Standard Time": return "Dubai";
                case "Arab Standard Time": return "Riyadh";
                case "Singapore Standard Time": return "Singapore";
                case "AUS Eastern Standard Time": return "Sydney";
                case "W. Europe Standard Time": return "Berlin";
                case "Romance Standard Time": return "Paris";
                case "China Standard Time": return "Beijing";
                case "India Standard Time": return "India";
                case "UTC": return "UTC";
            }
            string name = z.DisplayName ?? z.Id;
            int close = name.IndexOf(") ");
            if (close >= 0) name = name.Substring(close + 2);
            int comma = name.IndexOf(',');
            if (comma > 0) name = name.Substring(0, comma);
            name = name.Trim();
            return name.Length > 24 ? name.Substring(0, 24) : name;
        }

        // ── building blocks, in the style of Windows 11 Settings ──
        ToggleSwitch Switch(Action<bool> changed)
        {
            var t = new ToggleSwitch { OnContent = "On", OffContent = "Off", MinWidth = 0 };
            t.Toggled += (s, e) => { if (!loading) changed(t.IsOn); };
            return t;
        }

        static TextBlock Header(string text) => new TextBlock { Text = text, Style = (Style)Application.Current.Resources["SectionHeader"] };

        static Border Row(string title, string about, FrameworkElement control)
        {
            var words = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Spacing = 2 };
            words.Children.Add(new TextBlock { Text = title, Style = (Style)Application.Current.Resources["BodyTextBlockStyle"] });
            if (!string.IsNullOrEmpty(about)) words.Children.Add(new TextBlock { Text = about, Style = (Style)Application.Current.Resources["Secondary"] });
            control.VerticalAlignment = VerticalAlignment.Center;
            Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(control, title);
            var g = new Grid { ColumnSpacing = 16 };
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            Grid.SetColumn(control, 1);
            g.Children.Add(words);
            g.Children.Add(control);
            return new Border { Style = (Style)Application.Current.Resources["CardRow"], Child = g };
        }

        static Border Group(params Border[] rows)
        {
            var sp = new StackPanel();
            for (int i = 0; i < rows.Length; i++)
            {
                if (i > 0) sp.Children.Add(new Border { Style = (Style)Application.Current.Resources["Divider"] });
                sp.Children.Add(rows[i]);
            }
            return new Border { Style = (Style)Application.Current.Resources["Group"], Child = sp };
        }
    }
}
