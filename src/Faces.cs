using System;
using System.Globalization;
using Microsoft.UI.Composition.SystemBackdrops;
using Microsoft.UI.Text;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;
using Microsoft.UI.Xaml.Documents;
using Microsoft.UI.Xaml.Media;

namespace DeskClock
{
    /// <summary>One clock design. It builds its own layout once and then only changes the text as time passes.</summary>
    abstract class Face
    {
        public FrameworkElement Root;
        protected Config cfg;
        protected double k = 1;   // size factor from Settings
        protected static readonly CultureInfo En = CultureInfo.InvariantCulture;

        public abstract void Update(DateTime now);

        public static Face Create(string key, Config cfg)
        {
            double k = cfg.Scale / 100.0;
            switch (key)
            {
                case "A": return new BareFace(cfg, k);
                case "B": return new GlassFace(cfg, k);
                case "C": return new CalendarFace(cfg, k);
                default: return new ZonesFace(cfg, k);
            }
        }

        protected static SolidColorBrush Ink(byte a, byte r, byte g, byte b) => new SolidColorBrush(Windows.UI.Color.FromArgb(a, r, g, b));
        protected static FontFamily Display => new FontFamily("Segoe UI Variable Display");
        protected static FontFamily Small => new FontFamily("Segoe UI Variable Text");

        protected string Clock(DateTime t) => t.ToString(cfg.Hour24 ? "HH:mm" : "h:mm", En);
        protected string AmPm(DateTime t) => cfg.Hour24 ? "" : (t.Hour < 12 ? " AM" : " PM");

        protected static void Set(Run r, string text) { if (r.Text != text) r.Text = text; }
        protected static void Set(TextBlock t, string text) { if (t.Text != text) t.Text = text; }

        /// <summary>The frosted glass behind a card (a plain fill where Windows can't draw glass).</summary>
        protected static FrameworkElement Glass(double radius, bool dark)
        {
            try
            {
                if (DesktopAcrylicController.IsSupported())
                    return new SystemBackdropElement { CornerRadius = new CornerRadius(radius), SystemBackdrop = new GlassBackdrop(dark) };
            }
            catch (Exception ex) { Log.Write("glass not available: " + ex.Message); }
            return new Border { CornerRadius = new CornerRadius(radius), Background = dark ? Ink(242, 22, 26, 40) : Ink(242, 244, 247, 249) };
        }

        /// <summary>A line of big digits with smaller text after it, all sitting on one baseline.</summary>
        protected static TextBlock TimeLine(Brush ink, params Run[] parts)
        {
            var t = new TextBlock { FontFamily = Display, Foreground = ink, TextLineBounds = TextLineBounds.Tight, IsTextSelectionEnabled = false };
            foreach (var p in parts) t.Inlines.Add(p);
            return t;
        }

        protected TextBlock Line(double size, Brush ink, Windows.UI.Text.FontWeight weight) =>
            new TextBlock { FontFamily = Small, FontSize = size * k, Foreground = ink, FontWeight = weight, IsTextSelectionEnabled = false };
    }

    /// <summary>A: large thin numbers and the date, straight on the wallpaper.</summary>
    sealed class BareFace : Face
    {
        readonly Run time, ampm;
        readonly TextBlock date;

        public BareFace(Config c, double k)
        {
            cfg = c; this.k = k;
            bool black = c.BareColor == "black";
            var ink = black ? Ink(255, 16, 20, 26) : Ink(255, 255, 255, 255);
            var soft = black ? Ink(215, 16, 20, 26) : Ink(220, 255, 255, 255);
            time = new Run { FontSize = 112 * k, FontWeight = FontWeights.Light };
            ampm = new Run { FontSize = 26 * k, FontWeight = FontWeights.Normal, Foreground = soft };
            var line = TimeLine(ink, time, ampm);
            line.CharacterSpacing = -24;
            date = new TextBlock { FontFamily = Display, FontSize = 23 * k, Foreground = ink, Margin = new Thickness(5 * k, 0, 0, 0), IsTextSelectionEnabled = false };
            var sp = new StackPanel { Spacing = 16 * k, Padding = new Thickness(12 * k) };
            sp.Children.Add(line);
            sp.Children.Add(date);
            Root = sp;
        }

        public override void Update(DateTime now)
        {
            Set(time, Clock(now));
            Set(ampm, AmPm(now));
            Set(date, now.ToString("dddd, d MMMM", En));
        }
    }

    /// <summary>B: dark frosted card with the time, seconds, date and this week's days.</summary>
    sealed class GlassFace : Face
    {
        readonly Run hm, ss, ap;
        readonly TextBlock date;
        readonly Border[] cells = new Border[7];
        readonly TextBlock[] letters = new TextBlock[7], numbers = new TextBlock[7];
        readonly Brush white = Ink(255, 255, 255, 255), soft = Ink(205, 255, 255, 255), navy = Ink(255, 28, 37, 64), clear = Ink(0, 0, 0, 0);
        DateTime shownDay = DateTime.MinValue;

        public GlassFace(Config c, double k)
        {
            cfg = c; this.k = k;
            hm = new Run { FontSize = 66 * k, FontWeight = FontWeights.SemiBold };
            ss = new Run { FontSize = 25 * k, FontWeight = FontWeights.Normal, Foreground = soft };
            ap = new Run { FontSize = 20 * k, FontWeight = FontWeights.Normal, Foreground = soft };
            var line = TimeLine(white, hm, ss, ap);
            line.CharacterSpacing = -16;
            date = Line(15.5, white, FontWeights.Normal);

            var top = new StackPanel { Spacing = 12 * k };
            top.Children.Add(line);
            top.Children.Add(date);

            var week = new Grid { ColumnSpacing = 4 * k };
            string[] names = { "M", "T", "W", "T", "F", "S", "S" };
            for (int i = 0; i < 7; i++)
            {
                week.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                letters[i] = Line(11, soft, FontWeights.Normal);
                letters[i].Text = names[i];
                letters[i].HorizontalAlignment = HorizontalAlignment.Center;
                numbers[i] = Line(14, white, FontWeights.Medium);
                numbers[i].HorizontalAlignment = HorizontalAlignment.Center;
                var cell = new StackPanel { Spacing = 1 * k };
                cell.Children.Add(letters[i]);
                cell.Children.Add(numbers[i]);
                cells[i] = new Border { CornerRadius = new CornerRadius(10 * k), Padding = new Thickness(0, 6 * k, 0, 7 * k), Child = cell };
                Grid.SetColumn(cells[i], i);
                week.Children.Add(cells[i]);
            }

            var body = new StackPanel { Spacing = 18 * k };
            body.Children.Add(top);
            body.Children.Add(week);
            var card = new Border
            {
                CornerRadius = new CornerRadius(22 * k),
                BorderThickness = new Thickness(1),
                BorderBrush = Ink(52, 255, 255, 255),
                Padding = new Thickness(24 * k, 24 * k, 24 * k, 20 * k),
                Child = body,
            };
            var root = new Grid { Width = 308 * k, RequestedTheme = ElementTheme.Dark };
            root.Children.Add(Glass(22 * k, true));
            root.Children.Add(card);
            Root = root;
        }

        public override void Update(DateTime now)
        {
            Set(hm, Clock(now));
            Set(ss, cfg.Seconds ? now.ToString("':'ss", En) : "");
            Set(ap, AmPm(now));
            Set(date, now.ToString("dddd, d MMMM yyyy", En));
            if (now.Date == shownDay) return;
            shownDay = now.Date;
            int offset = ((int)now.DayOfWeek + 6) % 7;         // Monday = 0
            DateTime monday = now.Date.AddDays(-offset);
            for (int i = 0; i < 7; i++)
            {
                bool today = i == offset;
                numbers[i].Text = monday.AddDays(i).Day.ToString(En);
                cells[i].Background = today ? white : clear;
                letters[i].Foreground = today ? navy : soft;
                numbers[i].Foreground = today ? navy : white;
                numbers[i].FontWeight = today ? FontWeights.SemiBold : FontWeights.Medium;
            }
        }
    }

    /// <summary>C: light frosted card with the time and this month's calendar.</summary>
    sealed class CalendarFace : Face
    {
        readonly Run hm, ap;
        readonly TextBlock date, month;
        readonly Grid grid;
        readonly Brush ink = Ink(255, 22, 32, 42), soft = Ink(255, 74, 89, 103), white = Ink(255, 255, 255, 255);
        DateTime shownDay = DateTime.MinValue;

        public CalendarFace(Config c, double k)
        {
            cfg = c; this.k = k;
            hm = new Run { FontSize = 58 * k, FontWeight = FontWeights.SemiBold };
            ap = new Run { FontSize = 20 * k, FontWeight = FontWeights.Medium, Foreground = soft };
            var line = TimeLine(ink, hm, ap);
            line.CharacterSpacing = -16;
            date = Line(15, ink, FontWeights.Normal);
            var top = new StackPanel { Spacing = 11 * k };
            top.Children.Add(line);
            top.Children.Add(date);

            month = Line(13.5, ink, FontWeights.SemiBold);
            grid = new Grid { RowSpacing = 2 * k };
            for (int i = 0; i < 7; i++) grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            var cal = new StackPanel { Spacing = 10 * k };
            cal.Children.Add(month);
            cal.Children.Add(grid);

            var body = new StackPanel { Spacing = 16 * k };
            body.Children.Add(top);
            body.Children.Add(new Border { Height = 1, Background = Ink(34, 22, 32, 42) });
            body.Children.Add(cal);
            var card = new Border
            {
                CornerRadius = new CornerRadius(22 * k),
                BorderThickness = new Thickness(1),
                BorderBrush = Ink(150, 255, 255, 255),
                Padding = new Thickness(24 * k, 24 * k, 24 * k, 18 * k),
                Child = body,
            };
            var root = new Grid { Width = 308 * k, RequestedTheme = ElementTheme.Light };
            root.Children.Add(Glass(22 * k, false));
            root.Children.Add(card);
            Root = root;
        }

        public override void Update(DateTime now)
        {
            Set(hm, Clock(now));
            Set(ap, AmPm(now));
            Set(date, now.ToString("dddd, d MMMM", En));
            if (now.Date == shownDay) return;
            shownDay = now.Date;
            Set(month, now.ToString("MMMM yyyy", En));

            grid.Children.Clear();
            grid.RowDefinitions.Clear();
            string[] names = { "M", "T", "W", "T", "F", "S", "S" };
            grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            for (int i = 0; i < 7; i++)
            {
                var h = Line(11, soft, FontWeights.SemiBold);
                h.Text = names[i];
                h.HorizontalAlignment = HorizontalAlignment.Center;
                h.Margin = new Thickness(0, 0, 0, 4 * k);
                Grid.SetColumn(h, i);
                grid.Children.Add(h);
            }
            var first = new DateTime(now.Year, now.Month, 1);
            int lead = ((int)first.DayOfWeek + 6) % 7;         // Monday = 0
            int days = DateTime.DaysInMonth(now.Year, now.Month);
            int rows = (lead + days + 6) / 7;
            for (int r = 0; r < rows; r++) grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            for (int d = 1; d <= days; d++)
            {
                int slot = lead + d - 1;
                bool today = d == now.Day;
                bool sunday = slot % 7 == 6;
                var t = Line(13, today ? white : (sunday ? soft : ink), today ? FontWeights.SemiBold : FontWeights.Normal);
                t.Text = d.ToString(En);
                t.HorizontalAlignment = HorizontalAlignment.Center;
                t.VerticalAlignment = VerticalAlignment.Center;
                var cell = new Border
                {
                    Width = 30 * k, Height = 30 * k, CornerRadius = new CornerRadius(15 * k),
                    HorizontalAlignment = HorizontalAlignment.Center,
                    Background = today ? ink : null,
                    Child = t,
                };
                Grid.SetRow(cell, 1 + slot / 7);
                Grid.SetColumn(cell, slot % 7);
                grid.Children.Add(cell);
            }
        }
    }

    /// <summary>D: a slim dark bar with the time here and in a second city.</summary>
    sealed class ZonesFace : Face
    {
        readonly Run hm1, ap1, hm2, ap2;
        readonly TextBlock sub1, sub2;
        readonly TimeZoneInfo zone;

        public ZonesFace(Config c, double k)
        {
            cfg = c; this.k = k;
            zone = c.SecondZone();
            var white = Ink(255, 255, 255, 255);
            var soft = Ink(205, 255, 255, 255);

            StackPanel column(string label, out Run hm, out Run ap, out TextBlock sub)
            {
                var name = Line(11, soft, FontWeights.SemiBold);
                name.Text = (label ?? "").ToUpperInvariant();
                name.CharacterSpacing = 130;
                hm = new Run { FontSize = 46 * k, FontWeight = FontWeights.SemiBold };
                ap = new Run { FontSize = 18 * k, FontWeight = FontWeights.Normal, Foreground = soft };
                var line = TimeLine(white, hm, ap);
                line.CharacterSpacing = -12;
                sub = Line(13, white, FontWeights.Normal);
                var sp = new StackPanel { Spacing = 10 * k };
                sp.Children.Add(name);
                sp.Children.Add(line);
                sp.Children.Add(sub);
                return sp;
            }

            var row = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 30 * k };
            row.Children.Add(column(c.Label1, out hm1, out ap1, out sub1));
            row.Children.Add(new Border { Width = 1, Background = Ink(64, 255, 255, 255) });
            row.Children.Add(column(c.Label2, out hm2, out ap2, out sub2));
            var card = new Border
            {
                CornerRadius = new CornerRadius(26 * k),
                BorderThickness = new Thickness(1),
                BorderBrush = Ink(52, 255, 255, 255),
                Padding = new Thickness(34 * k, 22 * k, 34 * k, 20 * k),
                Child = row,
            };
            var root = new Grid { RequestedTheme = ElementTheme.Dark };
            root.Children.Add(Glass(26 * k, true));
            root.Children.Add(card);
            Root = root;
        }

        public override void Update(DateTime now)
        {
            DateTime utc = now.Kind == DateTimeKind.Utc ? now : now.ToUniversalTime();
            DateTime there = TimeZoneInfo.ConvertTimeFromUtc(utc, zone);
            Set(hm1, Clock(now));
            Set(ap1, AmPm(now));
            Set(sub1, now.ToString("ddd, d MMM", En));
            Set(hm2, Clock(there));
            Set(ap2, AmPm(there));
            int minutes = (int)Math.Round((zone.GetUtcOffset(utc) - TimeZoneInfo.Local.GetUtcOffset(utc)).TotalMinutes);
            Set(sub2, there.ToString("ddd, d MMM", En) + " · " + Gap(minutes));
        }

        static string Gap(int minutes)
        {
            if (minutes == 0) return "same time";
            int m = Math.Abs(minutes), h = m / 60, part = m % 60;
            string frac = part == 15 ? "¼" : part == 30 ? "½" : part == 45 ? "¾" : part == 0 ? "" : ":" + part.ToString("00", CultureInfo.InvariantCulture);
            string amount = h == 0 ? frac + " hr" : h + frac + (h == 1 && frac == "" ? " hr" : " hrs");
            return amount + (minutes < 0 ? " behind" : " ahead");
        }
    }
}
