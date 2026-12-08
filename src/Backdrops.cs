using System;
using System.Runtime.InteropServices;
using Microsoft.UI.Composition;
using Microsoft.UI.Composition.SystemBackdrops;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Media;

namespace DeskClock
{
    /// <summary>The system compositor, which a see-through window background needs.</summary>
    static class Sys
    {
        static Windows.UI.Composition.Compositor compositor;
        static IntPtr queue;

        public static Windows.UI.Composition.Compositor Compositor
        {
            get
            {
                if (compositor == null)
                {
                    if (Windows.System.DispatcherQueue.GetForCurrentThread() == null && queue == IntPtr.Zero)
                    {
                        var o = new W32.DispatcherQueueOptions { dwSize = Marshal.SizeOf<W32.DispatcherQueueOptions>(), threadType = 2 /* this thread */, apartmentType = 2 /* STA */ };
                        W32.CreateDispatcherQueueController(o, out queue);
                    }
                    compositor = new Windows.UI.Composition.Compositor();
                }
                return compositor;
            }
        }
    }

    /// <summary>A window background that is completely see-through, so only the clock itself shows on the wallpaper.</summary>
    sealed partial class ClearBackdrop : SystemBackdrop
    {
        Windows.UI.Composition.CompositionColorBrush brush;

        protected override void OnTargetConnected(ICompositionSupportsSystemBackdrop target, XamlRoot root)
        {
            brush = Sys.Compositor.CreateColorBrush(Windows.UI.Color.FromArgb(0, 0, 0, 0));
            target.SystemBackdrop = brush;
            base.OnTargetConnected(target, root);
        }

        protected override void OnTargetDisconnected(ICompositionSupportsSystemBackdrop target)
        {
            target.SystemBackdrop = null;
            brush?.Dispose();
            brush = null;
            base.OnTargetDisconnected(target);
        }

        protected override void OnDefaultSystemBackdropConfigurationChanged(ICompositionSupportsSystemBackdrop target, XamlRoot root)
        {
            if (target != null) base.OnDefaultSystemBackdropConfigurationChanged(target, root);
        }
    }

    /// <summary>
    /// Windows' frosted glass for a card. The stock one turns flat grey whenever its window isn't the active one,
    /// and a desktop clock is never the active window, so this one is told it is always active.
    /// </summary>
    sealed partial class GlassBackdrop : SystemBackdrop
    {
        readonly bool dark;
        DesktopAcrylicController controller;
        SystemBackdropConfiguration config;

        public GlassBackdrop(bool dark) { this.dark = dark; }

        protected override void OnTargetConnected(ICompositionSupportsSystemBackdrop target, XamlRoot root)
        {
            base.OnTargetConnected(target, root);
            if (controller != null || !DesktopAcrylicController.IsSupported()) return;
            config = new SystemBackdropConfiguration { IsInputActive = true, Theme = dark ? SystemBackdropTheme.Dark : SystemBackdropTheme.Light };
            controller = new DesktopAcrylicController();
            if (dark)
            {
                controller.TintColor = Windows.UI.Color.FromArgb(255, 14, 18, 32);
                controller.TintOpacity = 0.42f;
                controller.LuminosityOpacity = 0.58f;
                controller.FallbackColor = Windows.UI.Color.FromArgb(255, 22, 26, 40);
            }
            else
            {
                controller.TintColor = Windows.UI.Color.FromArgb(255, 255, 255, 255);
                controller.TintOpacity = 0.5f;
                controller.LuminosityOpacity = 0.78f;
                controller.FallbackColor = Windows.UI.Color.FromArgb(255, 244, 247, 249);
            }
            controller.SetSystemBackdropConfiguration(config);
            controller.AddSystemBackdropTarget(target);
        }

        protected override void OnTargetDisconnected(ICompositionSupportsSystemBackdrop target)
        {
            base.OnTargetDisconnected(target);
            if (controller != null)
            {
                try { controller.RemoveSystemBackdropTarget(target); } catch { }
                controller.Dispose();
                controller = null;
            }
            config = null;
        }

        protected override void OnDefaultSystemBackdropConfigurationChanged(ICompositionSupportsSystemBackdrop target, XamlRoot root)
        {
            // deliberately nothing: the card keeps its own look whatever the window state or Windows theme
        }
    }
}
