using System;
using System.Runtime.InteropServices;
using Microsoft.UI;
using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using Windows.Graphics;

namespace DeskClock
{
    /// <summary>
    /// One clock on the desktop: a see-through window with no frame, exactly the size of the clock.
    /// It never takes focus, stays out of Alt+Tab and the taskbar, sits behind open windows, and can be dragged.
    /// </summary>
    sealed partial class WidgetWindow : Window
    {
        public readonly string Key;
        readonly App app;
        readonly IntPtr hwnd;
        readonly Grid host;
        readonly W32.SubclassProc hook;
        static IntPtr blackBrush;
        Face face;
        int lastW, lastH;
        bool shownOnce, placed, dragging, raised, visible;
        W32.POINT dragFrom;
        PointInt32 windowFrom;

        public IntPtr Handle => hwnd;
        public bool IsShowing => visible;

        public WidgetWindow(string key, App app)
        {
            Key = key;
            this.app = app;
            Title = "DeskClock " + key;
            hwnd = WinRT.Interop.WindowNative.GetWindowHandle(this);

            var p = OverlappedPresenter.Create();
            p.IsResizable = false;
            p.IsMaximizable = false;
            p.IsMinimizable = false;
            p.SetBorderAndTitleBar(false, false);
            AppWindow.SetPresenter(p);
            AppWindow.IsShownInSwitchers = false;

            // no frame, outline, rounded corners or shadow from Windows: the clock draws its own shape
            hook = Hook;
            W32.SetWindowSubclass(hwnd, hook, (UIntPtr)1, UIntPtr.Zero);
            W32.StripFrame(hwnd);
            SystemBackdrop = new ClearBackdrop();
            W32.MakeSeeThrough(hwnd);

            host = new Grid { Background = new SolidColorBrush(Colors.Transparent) };
            Content = host;
            host.PointerPressed += OnPressed;
            host.PointerMoved += OnMoved;
            host.PointerReleased += (s, e) => EndDrag(e.Pointer);
            host.PointerCanceled += (s, e) => EndDrag(e.Pointer);
            host.PointerCaptureLost += (s, e) => EndDrag(null);
            host.RightTapped += (s, e) => { e.Handled = true; app.Post(app.ShowMenu); };
            host.Loaded += (s, e) =>
            {
                if (host.XamlRoot != null) host.XamlRoot.Changed += (a, b) => { lastW = 0; Fit(); };
                Fit();
            };

            // start far off screen; it is moved into place once its size is known
            AppWindow.MoveAndResize(new RectInt32(-30000, -30000, 320, 240));
            Rebuild();
        }

        /// <summary>Builds the clock again (after a change in Settings).</summary>
        public void Rebuild()
        {
            face = Face.Create(Key, app.Config);
            face.Root.HorizontalAlignment = HorizontalAlignment.Left;
            face.Root.VerticalAlignment = VerticalAlignment.Top;
            host.Children.Clear();
            host.Children.Add(face.Root);
            lastW = 0;
            Tick(app.Now);
        }

        public void Tick(DateTime now)
        {
            try { face.Update(now); }
            catch (Exception ex) { Log.Write("clock " + Key + " update: " + ex.Message); }
            Fit();
        }

        public void ShowWidget()
        {
            visible = true;
            if (!shownOnce)
            {
                shownOnce = true;
                Activate();   // the first showing has to go through WinUI so the content loads
                W32.AddExStyle(hwnd, W32.WS_EX_TOOLWINDOW | W32.WS_EX_NOACTIVATE);
                W32.StripFrame(hwnd);   // again, in case showing the window put any of its frame back
                lastW = 0;
                Fit();
            }
            else AppWindow.Show(false);
            Tick(app.Now);
            ApplyOrder();
        }

        public void HideWidget()
        {
            visible = false;
            AppWindow.Hide();
        }

        /// <summary>Come in front of everything while the bare desktop is showing (Win+D), and go back behind afterwards.</summary>
        public void SetRaised(bool on)
        {
            if (raised == on) return;
            raised = on;
            ApplyOrder();
        }

        public void ApplyOrder()
        {
            if (!visible) return;
            const uint f = W32.SWP_NOMOVE | W32.SWP_NOSIZE | W32.SWP_NOACTIVATE | W32.SWP_NOOWNERZORDER;
            if (app.Config.OnTop || raised) W32.SetWindowPos(hwnd, W32.HWND_TOPMOST, 0, 0, 0, 0, f);
            else
            {
                W32.SetWindowPos(hwnd, W32.HWND_NOTOPMOST, 0, 0, 0, 0, f);
                W32.SetWindowPos(hwnd, W32.HWND_BOTTOM, 0, 0, 0, 0, f);
            }
        }

        /// <summary>Makes the window exactly as big as the clock.</summary>
        void Fit()
        {
            try
            {
                if (face == null) return;
                double scale = host.XamlRoot != null ? host.XamlRoot.RasterizationScale : W32.GetDpiForWindow(hwnd) / 96.0;
                if (scale <= 0) scale = 1;
                face.Root.Measure(new Windows.Foundation.Size(double.PositiveInfinity, double.PositiveInfinity));
                var d = face.Root.DesiredSize;
                int w = (int)Math.Ceiling(d.Width * scale), h = (int)Math.Ceiling(d.Height * scale);
                if (w < 8 || h < 8) return;
                if (w == lastW && h == lastH) return;
                lastW = w; lastH = h;
                AppWindow.ResizeClient(new SizeInt32(w, h));
                // not dragged anywhere yet: keep it tidy at its starting spot as its size settles
                if (!placed || app.Config.X[Key] == Config.NoPos) Place(scale);
            }
            catch (Exception ex) { Log.Write("clock " + Key + " size: " + ex.Message); }
        }

        /// <summary>Puts the clock where it was last left, or at a sensible starting spot.</summary>
        void Place(double scale)
        {
            var cfg = app.Config;
            int x = cfg.X[Key], y = cfg.Y[Key];
            if (x == Config.NoPos || y == Config.NoPos)
            {
                var wa = DisplayArea.Primary.WorkArea;
                double kk = cfg.Scale / 100.0;
                int gap = (int)(48 * scale);
                switch (Key)
                {
                    case "A": x = wa.X + (int)(64 * scale); y = wa.Y + (int)(wa.Height * 0.36); break;
                    case "B": x = wa.X + wa.Width - lastW - gap; y = wa.Y + gap; break;
                    case "C": x = wa.X + wa.Width - lastW - gap; y = wa.Y + gap + (int)((230 * kk + 24) * scale); break;
                    default:
                        // along the bottom: in the middle on a wide screen, at the left on a narrow one (clear of the cards on the right)
                        x = wa.Width / scale >= 1300 ? wa.X + (wa.Width - lastW) / 2 : wa.X + (int)(64 * scale);
                        y = wa.Y + wa.Height - lastH - (int)(56 * scale);
                        break;
                }
            }
            else
            {
                // if the screen it was on is gone, bring it back into view
                var wa = DisplayArea.GetFromPoint(new PointInt32(x, y), DisplayAreaFallback.Nearest).WorkArea;
                int keep = (int)(40 * scale);
                x = Math.Clamp(x, wa.X - lastW + keep, wa.X + wa.Width - keep);
                y = Math.Clamp(y, wa.Y, wa.Y + wa.Height - keep);
            }
            AppWindow.Move(new PointInt32(x, y));
            placed = true;
        }

        public string Describe()
        {
            var pos = AppWindow.Position;
            var size = AppWindow.Size;
            return Key + " " + (visible ? "shown" : "hidden") + " " + size.Width + "x" + size.Height + " at " + pos.X + "," + pos.Y;
        }

        // ── dragging ──
        void OnPressed(object sender, PointerRoutedEventArgs e)
        {
            if (app.Config.Locked) return;
            if (!e.GetCurrentPoint(host).Properties.IsLeftButtonPressed) return;
            W32.GetCursorPos(out dragFrom);
            windowFrom = AppWindow.Position;
            dragging = host.CapturePointer(e.Pointer);
        }

        void OnMoved(object sender, PointerRoutedEventArgs e)
        {
            if (!dragging) return;
            W32.GetCursorPos(out var p);
            AppWindow.Move(new PointInt32(windowFrom.X + p.X - dragFrom.X, windowFrom.Y + p.Y - dragFrom.Y));
        }

        void EndDrag(Pointer pointer)
        {
            if (!dragging) return;
            dragging = false;
            if (pointer != null) host.ReleasePointerCapture(pointer);
            var pos = AppWindow.Position;
            if (pos.X == windowFrom.X && pos.Y == windowFrom.Y) return;
            app.Config.X[Key] = pos.X;
            app.Config.Y[Key] = pos.Y;
            app.Config.Save();
        }

        /// <summary>Forgets where the clock was dragged to and returns it to its starting spot.</summary>
        public void ResetPlace()
        {
            placed = false;
            lastW = 0;
            Fit();
        }

        // ── the few window messages WinUI doesn't handle the way a desktop clock needs ──
        IntPtr Hook(IntPtr h, uint msg, IntPtr wp, IntPtr lp, UIntPtr id, UIntPtr data)
        {
            try
            {
                switch (msg)
                {
                    case W32.WM_ERASEBKGND:
                        if (W32.GetClientRect(h, out var r))
                        {
                            if (blackBrush == IntPtr.Zero) blackBrush = W32.CreateSolidBrush(0);
                            W32.FillRect(wp, ref r, blackBrush);
                            return new IntPtr(1);
                        }
                        break;
                    case W32.WM_NCCALCSIZE:
                        if (wp != IntPtr.Zero) return IntPtr.Zero;   // the whole window is the clock: no border area at all
                        break;
                    case W32.WM_DWMCOMPOSITIONCHANGED:
                        W32.MakeSeeThrough(h);
                        break;
                    case W32.WM_MOUSEACTIVATE:
                        return new IntPtr(3);   // a click never makes the clock the active window
                    case W32.WM_WINDOWPOSCHANGING:
                        if (visible && shownOnce && !raised && !app.Config.OnTop && lp != IntPtr.Zero)
                        {
                            // stay at the back, on the desktop, whatever else asks for a different order
                            int flagsAt = 2 * IntPtr.Size + 16;
                            uint flags = (uint)Marshal.ReadInt32(lp, flagsAt);
                            if ((flags & W32.SWP_NOZORDER) == 0) Marshal.WriteIntPtr(lp, IntPtr.Size, W32.HWND_BOTTOM);
                        }
                        break;
                }
            }
            catch { }
            return W32.DefSubclassProc(h, msg, wp, lp);
        }
    }
}
