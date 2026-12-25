using System;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace DabTimer
{
    internal static class PhasePaletteTests
    {
        private const int Width = 896, Height = 584;

        private static uint[] Render(FrameworkElement surface)
        {
            var size = new Size(Width, Height);
            surface.Measure(size);
            surface.Arrange(new Rect(size));
            surface.UpdateLayout();
            var image = new RenderTargetBitmap(Width, Height, 96, 96, PixelFormats.Pbgra32);
            image.Render(surface);
            var pixels = new uint[Width * Height];
            image.CopyPixels(pixels, Width * 4, 0);
            return pixels;
        }

        private static bool Matches(uint pixel, Color expected, double opacity)
        {
            return pixel >> 24 == 255 &&
                Math.Abs((pixel >> 16 & 255) - opacity * expected.R) <= 2 &&
                Math.Abs((pixel >> 8 & 255) - opacity * expected.G) <= 2 &&
                Math.Abs((pixel & 255) - opacity * expected.B) <= 2;
        }

        private static void CheckText(Window window, FrameworkElement surface, string name,
            uint[] pixels, Color expected, Stage stage)
        {
            var label = (TextBlock)window.FindName(name);
            Rect bounds = label.TransformToAncestor(surface).TransformBounds(new Rect(label.RenderSize));
            int solid = 0;
            for (int y = (int)bounds.Top; y < bounds.Bottom; y++)
            for (int x = (int)bounds.Left; x < bounds.Right; x++)
                if (Matches(pixels[y * Width + x], expected, 1)) solid++;
            if (solid < (name == "State" ? 5 : 100))
                throw new Exception(stage + " " + name + " did not render in " + expected);
        }

        private static readonly Color Pink = Color.FromRgb(255, 166, 201);

        private static void CheckSweep(uint[] pixels, Int32Rect crop, double progress, bool glow)
        {
            double scale = crop.Width / 360.0;
            int cx = crop.X + crop.Width / 2, cy = crop.Y + crop.Height / 2;
            // No text, ticks, white bead or unlit track should appear from black.
            for (int y = crop.Y; y < crop.Y + crop.Height; y++)
            for (int x = crop.X; x < crop.X + crop.Width; x++)
            {
                uint pixel = pixels[y * Width + x];
                if (pixel == 0xFF000000u) continue;
                double dx = x + .5 - cx, dy = y + .5 - cy;
                double r = Math.Sqrt(dx * dx + dy * dy) / scale;
                if (progress == 0 || r < (glow ? 145 : 157) || r >= (glow ? 179 : 167) ||
                    !Matches(pixel, Pink, (pixel >> 16 & 255) / 255.0))
                    throw new Exception(String.Format("Sweep {0} unexpected #{1:X8} at ({2},{3})", progress, pixel, x, y));
            }
            // Sample between the quarter-turn boundaries, clear of the rounded caps.
            for (int i = 0; i < 32; i++)
            {
                double turn = (i + .5) / 32, angle = turn * 2 * Math.PI;
                bool lit = turn < progress;
                foreach (int radius in new[] { 162, 170 })
                {
                    int x = (int)(cx + scale * radius * Math.Sin(angle));
                    int y = (int)(cy - scale * radius * Math.Cos(angle));
                    uint pixel = pixels[y * Width + x];
                    bool expected = lit && (radius == 162 || glow);
                    if (expected != (pixel != 0xFF000000u) || (lit && radius == 162 && !Matches(pixel, Pink, 1)))
                        throw new Exception(String.Format("Sweep {0} at turn {1}, radius {2} got #{3:X8}", progress, turn, radius, pixel));
                }
            }
        }

        private static void CheckDial(uint[] pixels, Int32Rect crop, double progress, Stage stage, Color color, bool glow)
        {
            double scale = crop.Width / 360.0;
            int centerX = crop.X + crop.Width / 2, centerY = crop.Y + crop.Height / 2;
            // Sample the remaining arc away from its end caps and the white bead.
            for (int i = 1; i <= 3; i++)
            {
                double angle = 2 * Math.PI * (progress + (1 - progress) * i / 4);
                int x = (int)(centerX + scale * 162 * Math.Sin(angle));
                int y = (int)(centerY - scale * 162 * Math.Cos(angle));
                uint pixel = pixels[y * Width + x];
                if (!Matches(pixel, color, 1))
                    throw new Exception(String.Format("{0} arc at ({1},{2}) expected {3}, got #{4:X8}", stage, x, y, color, pixel));
            }

            double beadX = 162 * Math.Sin(progress * 2 * Math.PI);
            double beadY = -162 * Math.Cos(progress * 2 * Math.PI);
            // Inspect every outer pixel of the OBS crop. Every reference
            // hue has one full-strength channel, so its peak gives opacity on black.
            for (int y = crop.Y; y < crop.Y + crop.Height; y++)
            for (int x = crop.X; x < crop.X + crop.Width; x++)
            {
                double dx = (x + 0.5 - centerX) / scale, dy = (y + 0.5 - centerY) / scale;
                double radius = Math.Sqrt(dx * dx + dy * dy);
                if (radius < 167 || (dx - beadX) * (dx - beadX) + (dy - beadY) * (dy - beadY) < 100) continue;
                uint pixel = pixels[y * Width + x];
                if (!glow || radius >= 179)
                {
                    if (pixel != 0xFF000000u)
                        throw new Exception(String.Format("{0} OBS background at ({1},{2}) is #{3:X8}", stage, x, y, pixel));
                    continue;
                }
                uint peak = Math.Max(pixel >> 16 & 255, Math.Max(pixel >> 8 & 255, pixel & 255));
                if (peak > 63 || !Matches(pixel, color, peak / 255.0))
                    throw new Exception(String.Format("{0} halo at ({1},{2}) exceeds 25% or changed hue: #{3:X8}", stage, x, y, pixel));
            }

            if (!glow) return;
            // Compare corresponding rays so a displaced or one-sided halo fails.
            for (int i = 0; i < 8; i++)
            {
                double angle = i * Math.PI / 4;
                if (beadX * Math.Sin(angle) - beadY * Math.Cos(angle) > 161) continue;
                int previous = 256;
                foreach (int radius in new[] { 168, 172, 176, 179 })
                {
                    int x = (int)(centerX + scale * radius * Math.Sin(angle));
                    int y = (int)(centerY - scale * radius * Math.Cos(angle));
                    uint pixel = pixels[y * Width + x];
                    int level = (int)((color.R == 255 ? pixel >> 16 : pixel) & 255);
                    if (level >= previous || (radius == 179 && level != 0))
                        throw new Exception(stage + " glow did not fade toward black at radius " + radius + ", ray " + i);
                    previous = level;
                }
            }
        }

        public static void Run()
        {
            Exercise(false);
            Exercise(true);
        }

        private static void Exercise(bool open)
        {
            var crop = UiTests.Crop(open);
            string root = Path.Combine(Path.GetTempPath(), "DabTimerPhase-" + Guid.NewGuid().ToString("N"));
            Window window = null;
            try
            {
                // A previous black background can migrate into both starting color fields.
                new Settings { DrawerOpen = open, Muted = true, RingGlow = false, ColorA = "#000000", ColorB = "#000000" }.Save(root);
                long now = 0;
                var timer = new TimerEngine(() => now);
                var app = new Dashboard(root, timer, () => now);
                window = app.Window;
                var surface = (FrameworkElement)window.FindName("Surface");
                var toggle = (CheckBox)window.FindName("RingGlow");
                timer.Start();
                app.Refresh();
                CheckSweep(Render(surface), crop, 0, false);
                now = 250;
                timer.Pause();
                app.Refresh();
                now += 1200;
                app.Refresh();
                CheckSweep(Render(surface), crop, .25, false);
                timer.Resume();
                now += 250;
                app.Refresh();
                CheckSweep(Render(surface), crop, .5, false);
                toggle.IsChecked = true;
                toggle.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
                CheckSweep(Render(surface), crop, .5, true);
                timer.Reset();
                app.Refresh();
                CheckSweep(Render(surface), crop, 0, true);

                long previewStart = now;
                timer.StartPreview();
                foreach (int ms in new[] { 0, 250, 500, 750, 999 })
                {
                    now = previewStart + ms;
                    app.Refresh();
                    CheckSweep(Render(surface), crop, ms / 1000.0, true);
                }
                Stage[] stages = { Stage.Heat, Stage.Cooling, Stage.Ready, Stage.Drop, Stage.Dab };
                string[] hues = { "#FF6118", "#90DFFF", "#FFE9A6", "#FFA6C9", "#90DFFF" };
                var summary = (TextBlock)window.FindName("ReadySummary");
                if (((SolidColorBrush)summary.Foreground).Color != (Color)ColorConverter.ConvertFromString(hues[2]))
                    throw new Exception("Get ready editor color does not match the dial.");
                for (int i = 0; i < stages.Length; i++)
                {
                    now = previewStart + 1000 + i * 2000;
                    app.Refresh();
                    if (i == 0)
                    {
                        if (timer.Phase != Stage.Heat) throw new Exception("Heat did not begin after one turn.");
                        CheckDial(Render(surface), crop, 0, Stage.Heat, Pink, true);
                    }
                    now += 500; // Let the 400 ms transition settle using the injected clock.
                    app.Refresh();
                    if (timer.Phase != stages[i]) throw new Exception("Expected preview stage " + stages[i]);
                    var color = (Color)ColorConverter.ConvertFromString(hues[i]);
                    var pixels = Render(surface);
                    CheckDial(pixels, crop, i < 3 ? timer.Progress : timer.PhaseProgress, timer.Phase, color, true);
                    var countdown = (StackPanel)window.FindName("CountdownReadout");
                    if (i < 3)
                    {
                        if (countdown.Visibility != Visibility.Visible) throw new Exception("Missing countdown");
                        CheckText(window, surface, "State", pixels, color, timer.Phase);
                    }
                    else
                    {
                        var title = (TextBlock)window.FindName("BigPhase");
                        if (countdown.Visibility != Visibility.Collapsed ||
                            ((TextBlock)window.FindName("State")).Text != "" ||
                            ((TextBlock)window.FindName("Digits")).Text != "" ||
                            title.Text != (i == 3 ? "DROP DAB" : "DAB TIME"))
                            throw new Exception("Expected only the phase name in " + timer.Phase);
                        Rect box = title.TransformToAncestor(surface).TransformBounds(new Rect(title.RenderSize));
                        if (Math.Abs(box.Top + box.Height / 2 - (crop.Y + crop.Height / 2)) > 1 ||
                            Math.Abs(box.Left + box.Width / 2 - (crop.X + crop.Width / 2)) > 1)
                            throw new Exception("Phase name off-center in " + timer.Phase);
                    }
                    CheckText(window, surface, i < 3 ? "Digits" : "BigPhase", pixels, color, timer.Phase);
                }
                toggle.IsChecked = false;
                toggle.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
                CheckDial(Render(surface), crop, timer.PhaseProgress, Stage.Dab, Color.FromRgb(144, 223, 255), false);
            }
            finally
            {
                if (window != null) window.Close();
                File.Delete(Path.Combine(root, "settings-v2.txt"));
                if (Directory.Exists(root)) Directory.Delete(root);
            }
        }
    }
}
