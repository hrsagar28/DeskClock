using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.UI.Composition.SystemBackdrops;
using Microsoft.UI.Dispatching;
using Microsoft.UI.Xaml;

namespace DeskClock
{
    /// <summary>
    /// DeskClock: clocks that sit on the Windows desktop. One small background program with a tray icon;
    /// each clock is its own see-through window. Starting it a second time just opens Settings.
    /// </summary>
    public static class Entry
    {
        public static string[] Args = new string[0];
        public static bool Demo, Alt, Startup, ShowSettings, SelfTest;
        public static string SelfTestFile;
        static EventWaitHandle showEvent;
        const string ShowName = @"Local\DeskClock.Show";

        [STAThread]
        static int Main(string[] args)
        {
            Args = args ?? new string[0];
            SelfTestFile = After("--selftest");
            SelfTest = SelfTestFile != null;
            Demo = Has("--demo");                 // pretend it's a fixed time, change nothing on the PC (for pictures)
            Alt = Has("--alt");                   // the demo with the other choices switched on
            ShowSettings = Has("--settings");
            Startup = Has("--startup");           // started by Windows at sign-in

            if (!Demo && !SelfTest)
            {
                // one copy only: a second start asks the first to open Settings
                showEvent = new EventWaitHandle(false, EventResetMode.AutoReset, ShowName, out bool createdNew);
                if (!createdNew)
                {
                    if (!Startup) showEvent.Set();
                    return 0;
                }
            }

            WinRT.ComWrappersSupport.InitializeComWrappers();
            Application.Start(p =>
            {
                var context = new DispatcherQueueSynchronizationContext(DispatcherQueue.GetForCurrentThread());
                SynchronizationContext.SetSynchronizationContext(context);
                _ = new App();
            });
            return 0;
        }

        static bool Has(string flag) => Args.Any(a => string.Equals(a, flag, StringComparison.OrdinalIgnoreCase));

        static string After(string flag)
        {
            for (int i = 0; i < Args.Length; i++)
                if (string.Equals(Args[i], flag, StringComparison.OrdinalIgnoreCase))
                    return i + 1 < Args.Length && !Args[i + 1].StartsWith("--") ? Args[i + 1] : "";
            return null;
        }

        internal static void ListenForShow(DispatcherQueue dq, Action show)
        {
            if (showEvent == null) return;
            new Thread(() =>
            {
                try { while (showEvent.WaitOne()) dq.TryEnqueue(() => show()); }
                catch { }
            }) { IsBackground = true, Name = "show" }.Start();
        }
    }

    public partial class App : Application
    {
        internal Config Config;
        readonly Dictionary<string, WidgetWindow> widgets = new Dictionary<string, WidgetWindow>();
        static readonly DateTime DemoTime = new DateTime(2026, 12, 8, 21, 5, 42, DateTimeKind.Local);
        Tray tray;
        SettingsWindow settings;
        DispatcherQueue dq;
        DispatcherQueueTimer timer;
        W32.WinEventProc foregroundProc;
        IntPtr foregroundHook;
        uint pid;
        int errors;

        internal DateTime Now => Entry.Demo ? DemoTime : DateTime.Now;
        bool Pretend => Entry.Demo || Entry.SelfTest;

        public App()
        {
            InitializeComponent();
            UnhandledException += (s, e) =>
            {
                errors++;
                Log.Write("error: " + e.Exception);
                e.Handled = true;
            };
        }

        protected override void OnLaunched(LaunchActivatedEventArgs args)
        {
            dq = DispatcherQueue.GetForCurrentThread();
            // the program keeps running with every clock hidden and Settings closed; it ends from the menu
            DispatcherShutdownMode = DispatcherShutdownMode.OnExplicitShutdown;
            pid = (uint)Environment.ProcessId;

            Config = Pretend ? new Config() : Config.Load();
            if (Entry.Demo)
            {
                Config.OnTop = true;
                if (Entry.Alt)
                {
                    Config.Hour24 = true; Config.Seconds = false; Config.BareColor = "black"; Config.Scale = 125;
                    Config.Zone2 = "Arabian Standard Time"; Config.Label2 = "Dubai";
                }
            }

            W32.AllowDarkMenus();
            tray = new Tray(this, !Pretend);
            foreach (var k in Config.Keys)
                if (Config.Show[k]) Widget(k).ShowWidget();

            timer = dq.CreateTimer();
            timer.IsRepeating = false;
            timer.Tick += (s, e) => { TickAll(); Schedule(); };
            Schedule();

            foregroundProc = OnForeground;
            foregroundHook = W32.SetWinEventHook(3, 3, IntPtr.Zero, foregroundProc, 0, 0, 0);   // "the active window changed"
            Entry.ListenForShow(dq, OpenSettings);

            bool firstRun = !Config.FirstRunDone;
            if (firstRun && !Pretend)
            {
                Config.StartsWithWindows = true;
                Config.FirstRunDone = true;
                Config.Save();
            }
            if (Entry.ShowSettings || (firstRun && !Pretend && !Entry.Startup)) OpenSettings();
            if (Entry.SelfTest) RunSelfTest();
        }

        WidgetWindow Widget(string key)
        {
            if (!widgets.TryGetValue(key, out var w)) widgets[key] = w = new WidgetWindow(key, this);
            return w;
        }

        /// <summary>Runs something on the app's own thread a moment later (never from inside a Windows callback).</summary>
        internal void Post(Action a)
        {
            dq.TryEnqueue(() =>
            {
                try { a(); }
                catch (Exception ex) { errors++; Log.Write("error: " + ex); }
            });
        }

        // ── keeping time ──
        void TickAll()
        {
            var now = Now;
            foreach (var w in widgets.Values)
                if (w.IsShowing) w.Tick(now);
        }

        /// <summary>Wake exactly when the display next changes: every second only if seconds are on screen, otherwise on the minute.</summary>
        void Schedule()
        {
            var now = DateTime.Now;
            bool seconds = Config.Seconds && widgets.TryGetValue("B", out var b) && b.IsShowing;
            double ms = seconds ? 1000 - now.Millisecond : Math.Min(20000, 60000 - (now.Second * 1000 + now.Millisecond));
            timer.Stop();
            timer.Interval = TimeSpan.FromMilliseconds(Math.Max(15, ms + 8));
            timer.Start();
        }

        /// <summary>The PC's clock or time zone changed, or the PC woke from sleep.</summary>
        internal void ClockChanged()
        {
            TimeZoneInfo.ClearCachedData();
            foreach (var w in widgets.Values) w.Rebuild();
            Schedule();
        }

        // ── while the bare desktop is showing (Win+D), the clocks come to the front; otherwise they sit behind windows ──
        void OnForeground(IntPtr hook, uint ev, IntPtr hwnd, int idObject, int idChild, uint thread, uint time)
        {
            try
            {
                W32.GetWindowThreadProcessId(hwnd, out uint owner);
                if (owner == pid) return;   // our own menu or Settings: leave things as they are
                string cls = W32.ClassOf(hwnd);
                bool desktop = cls == "WorkerW" || cls == "Progman";
                foreach (var w in widgets.Values) w.SetRaised(desktop);
            }
            catch { }
        }

        // ── what the menu and Settings can do ──
        internal void ShowMenu() => tray?.ShowMenu();

        internal void Command(int cmd)
        {
            if (cmd >= 10 && cmd < 10 + Config.Keys.Length) { string k = Config.Keys[cmd - 10]; SetShown(k, !Config.Show[k]); }
            else if (cmd == 20) SetLocked(!Config.Locked);
            else if (cmd == 21) SetOnTop(!Config.OnTop);
            else if (cmd == 30) OpenSettings();
            else if (cmd == 31) Quit();
        }

        internal void SetShown(string key, bool on)
        {
            Config.Show[key] = on;
            if (on) Widget(key).ShowWidget();
            else if (widgets.TryGetValue(key, out var w)) w.HideWidget();
            Saved();
            Schedule();
        }

        internal void SetLocked(bool on) { Config.Locked = on; Saved(); }

        internal void SetOnTop(bool on)
        {
            Config.OnTop = on;
            foreach (var w in widgets.Values) w.ApplyOrder();
            Saved();
        }

        /// <summary>Something about how the clocks look or what they show changed in Settings.</summary>
        internal void LookChanged()
        {
            foreach (var w in widgets.Values) w.Rebuild();
            Saved();
            Schedule();
        }

        internal void ResetPlaces()
        {
            foreach (var k in Config.Keys) { Config.X[k] = Config.NoPos; Config.Y[k] = Config.NoPos; }
            foreach (var w in widgets.Values) w.ResetPlace();
            Saved();
        }

        void Saved()
        {
            if (!Pretend) Config.Save();
            settings?.Sync();
        }

        internal void OpenSettings()
        {
            if (settings == null)
            {
                settings = new SettingsWindow(this);
                settings.Closed += (s, e) => settings = null;
                settings.Activate();
            }
            else
            {
                settings.Activate();
                W32.SetForegroundWindow(settings.Handle);
            }
        }

        internal void Quit()
        {
            try
            {
                timer?.Stop();
                if (foregroundHook != IntPtr.Zero) W32.UnhookWinEvent(foregroundHook);
                tray?.Dispose();
                settings?.Close();
                foreach (var w in widgets.Values) w.HideWidget();
            }
            catch { }
            Exit();
        }

        /// <summary>Used by the automatic check after each build: do all four clocks and Settings come up without errors?</summary>
        async void RunSelfTest()
        {
            var lines = new List<string>();
            try
            {
                await Task.Delay(5000);
                lines.Add("arch " + RuntimeInformation.ProcessArchitecture);
                lines.Add("glass supported " + DesktopAcrylicController.IsSupported());
                foreach (var w in widgets.Values) lines.Add(w.Describe());
                OpenSettings();
                await Task.Delay(2500);
                lines.Add("settings " + (settings != null ? "opened" : "missing"));
                settings?.Close();
                await Task.Delay(500);
            }
            catch (Exception ex) { errors++; lines.Add("failed: " + ex); }
            lines.Add("errors " + errors);
            bool ok = errors == 0 && widgets.Count == Config.Keys.Length;
            lines.Add(ok ? "ok" : "FAIL");
            try { if (!string.IsNullOrEmpty(Entry.SelfTestFile)) File.WriteAllLines(Entry.SelfTestFile, lines); } catch { }
            Environment.Exit(ok ? 0 : 1);
        }
    }
}
