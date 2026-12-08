using System;
using System.Runtime.InteropServices;

namespace DeskClock
{
    /// <summary>The small icon near the taskbar clock: left click opens Settings, right click opens the menu.</summary>
    sealed class Tray : IDisposable
    {
        const uint Callback = W32.WM_APP + 1;
        const uint WM_TIMECHANGE = 0x1E, WM_POWERBROADCAST = 0x218;
        readonly App app;
        readonly W32.WndProc proc;
        readonly uint taskbarCreated;
        IntPtr hwnd, icon;
        bool menuOpen;

        public IntPtr Handle => hwnd;

        public Tray(App app, bool showIcon)
        {
            this.app = app;
            proc = WndProc;
            IntPtr inst = W32.GetModuleHandle(null);
            var cls = new W32.WNDCLASSEX
            {
                cbSize = Marshal.SizeOf<W32.WNDCLASSEX>(),
                lpfnWndProc = Marshal.GetFunctionPointerForDelegate(proc),
                hInstance = inst,
                lpszClassName = "DeskClockTray",
            };
            W32.RegisterClassEx(ref cls);
            // a hidden window: it receives the icon's clicks and lets the menu close when you click elsewhere
            hwnd = W32.CreateWindowEx(0x80, "DeskClockTray", "DeskClock", 0x80000000, 0, 0, 0, 0, IntPtr.Zero, IntPtr.Zero, inst, IntPtr.Zero);
            taskbarCreated = W32.RegisterWindowMessage("TaskbarCreated");
            try
            {
                W32.ExtractIconEx(Environment.ProcessPath, 0, out IntPtr large, out icon, 1);
                if (large != IntPtr.Zero) W32.DestroyIcon(large);
            }
            catch { }
            if (showIcon) Add();
        }

        W32.NOTIFYICONDATA Data() => new W32.NOTIFYICONDATA
        {
            cbSize = Marshal.SizeOf<W32.NOTIFYICONDATA>(),
            hWnd = hwnd, uID = 1,
            uFlags = W32.NIF_MESSAGE | W32.NIF_ICON | W32.NIF_TIP,
            uCallbackMessage = Callback, hIcon = icon, szTip = "DeskClock",
        };

        void Add()
        {
            var d = Data();
            if (!W32.Shell_NotifyIcon(W32.NIM_ADD, ref d)) Log.Write("tray icon could not be added");
        }

        IntPtr WndProc(IntPtr h, uint msg, IntPtr wp, IntPtr lp)
        {
            try
            {
                if (msg == Callback)
                {
                    uint ev = (uint)(lp.ToInt64() & 0xFFFF);
                    if (ev == W32.WM_LBUTTONUP) app.Post(app.OpenSettings);
                    else if (ev == W32.WM_RBUTTONUP || ev == W32.WM_CONTEXTMENU) app.Post(app.ShowMenu);
                    return IntPtr.Zero;
                }
                if (msg == taskbarCreated && taskbarCreated != 0) { Add(); return IntPtr.Zero; }   // Explorer restarted
                if (msg == WM_TIMECHANGE || (msg == WM_POWERBROADCAST && (wp.ToInt64() == 0x12 || wp.ToInt64() == 0x7)))
                    app.Post(app.ClockChanged);   // the PC's clock or time zone changed, or it just woke up
            }
            catch (Exception ex) { Log.Write("tray: " + ex.Message); }
            return W32.DefWindowProc(h, msg, wp, lp);
        }

        /// <summary>The right-click menu, at the pointer.</summary>
        public void ShowMenu()
        {
            if (menuOpen) return;
            menuOpen = true;
            int cmd = 0;
            try
            {
                var cfg = app.Config;
                IntPtr m = W32.CreatePopupMenu();
                for (int i = 0; i < Config.Keys.Length; i++)
                    W32.AppendMenu(m, W32.MF_STRING | (cfg.Show[Config.Keys[i]] ? W32.MF_CHECKED : 0), (UIntPtr)(uint)(10 + i), Config.Names[i]);
                W32.AppendMenu(m, W32.MF_SEPARATOR, UIntPtr.Zero, null);
                W32.AppendMenu(m, W32.MF_STRING | (cfg.Locked ? W32.MF_CHECKED : 0), (UIntPtr)20u, "Lock positions");
                W32.AppendMenu(m, W32.MF_STRING | (cfg.OnTop ? W32.MF_CHECKED : 0), (UIntPtr)21u, "Keep above other windows");
                W32.AppendMenu(m, W32.MF_SEPARATOR, UIntPtr.Zero, null);
                W32.AppendMenu(m, W32.MF_STRING, (UIntPtr)30u, "Settings…");
                W32.AppendMenu(m, W32.MF_STRING, (UIntPtr)31u, "Exit DeskClock");
                W32.GetCursorPos(out var p);
                W32.SetForegroundWindow(hwnd);
                cmd = W32.TrackPopupMenuEx(m, W32.TPM_RIGHTBUTTON | W32.TPM_RETURNCMD | W32.TPM_NONOTIFY, p.X, p.Y, hwnd, IntPtr.Zero);
                W32.PostMessage(hwnd, W32.WM_NULL, IntPtr.Zero, IntPtr.Zero);
                W32.DestroyMenu(m);
            }
            catch (Exception ex) { Log.Write("menu: " + ex.Message); }
            finally { menuOpen = false; }
            if (cmd != 0) app.Command(cmd);
        }

        public void Dispose()
        {
            try
            {
                var d = Data();
                W32.Shell_NotifyIcon(W32.NIM_DELETE, ref d);
                if (icon != IntPtr.Zero) W32.DestroyIcon(icon);
                if (hwnd != IntPtr.Zero) W32.DestroyWindow(hwnd);
            }
            catch { }
            hwnd = IntPtr.Zero;
            icon = IntPtr.Zero;
        }
    }
}
