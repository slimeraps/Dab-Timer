using System;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace DabTimer
{
    internal static class UiTests
    {
        private static void Require(bool ok, string context)
        {
            if (!ok) throw new Exception("UI: " + context);
        }

        internal static Int32Rect Crop(bool open)
        {
            return open ? new Int32Rect(74, 89, 360, 360) : new Int32Rect(228, 72, 440, 440);
        }

        private static Rect Bounds(Window window, FrameworkElement surface, string name)
        {
            var element = (FrameworkElement)window.FindName(name);
            return element.TransformToAncestor(surface).TransformBounds(new Rect(element.RenderSize));
        }

        // Check the whole backdrop underneath the text as well as the outer margins.
        private static void CheckBlackKey(Window window, FrameworkElement surface, string state, bool idle)
        {
            bool open = ((Border)window.FindName("Drawer")).Visibility == Visibility.Visible;
            var crop = Crop(open);
            int side = crop.Width;
            double scale = side / 360.0;
            double cx = crop.X + side / 2, cy = crop.Y + side / 2;
            Rect orbit = Bounds(window, surface, "Orbit");
            // Layout rounding on a high-DPI monitor can shift a bound by a fraction of a DIP.
            Require(Math.Abs(orbit.Width - 508 * scale) < 1 &&
                Math.Abs(orbit.Left + orbit.Width / 2 - cx) < 1 &&
                Math.Abs(orbit.Top + orbit.Height / 2 - cy) < 1, state + " dial position or size");
            var start = Bounds(window, surface, "Primary");
            var reset = Bounds(window, surface, "Reset");
            Require(start.Top > crop.Y + side && reset.Top == start.Top && Math.Abs(start.Height - 58) < 1 &&
                Math.Abs(reset.Height - 58) < 1 && reset.Bottom < 584 && start.Right < reset.Left &&
                Math.Abs((start.Left + reset.Right) / 2 - cx) < 1, state + " controls clipped or in crop");
            var face = (Grid)window.FindName("Face");
            Require(face.Visibility == (idle ? Visibility.Hidden : Visibility.Visible), state + " face visibility");
            var image = new RenderTargetBitmap(896, 584, 96, 96, PixelFormats.Pbgra32);
            var pixels = new uint[side * side];
            if (idle)
            {
                // Render untouched so the test catches stray labels, ticks, and halo pixels.
                image.Render(surface);
                image.CopyPixels(crop, pixels, side * 4, 0);
                for (int i = 0; i < pixels.Length; i++)
                    if (pixels[i] != 0xFF000000u)
                        throw new Exception(String.Format("Idle OBS {0}: #{1:X8} at ({2},{3})",
                            state, pixels[i], crop.X + i % side, crop.Y + i / side));
                return;
            }
            var readout = (FrameworkElement)window.FindName("Readout");
            Require(readout.Visibility == Visibility.Visible, state + " readout hidden");
            Rect bounds = Bounds(window, surface, "Readout");
            Require(Math.Abs(bounds.Left + bounds.Width / 2 - cx) < 1 &&
                Math.Abs(bounds.Top + bounds.Height / 2 - cy) < 1, state + " readout off-center");
            Require(window.FindName("Subline") == null, "Unexpected timer caption");
            Require(((TextBlock)window.FindName("State")).FontSize >= 20, "Small phase label");
            try
            {
                readout.Visibility = Visibility.Hidden;
                surface.UpdateLayout();
                image.Render(surface);
            }
            finally
            {
                readout.Visibility = Visibility.Visible;
                surface.UpdateLayout();
            }
            image.CopyPixels(crop, pixels, side * 4, 0);
            bool glow = ((CheckBox)window.FindName("RingGlow")).IsChecked == true;
            int litOutside = 0, litRing = 0;
            for (int y = 0; y < side; ++y)
            for (int x = 0; x < side; ++x)
            {
                double dx = x + 0.5 - side / 2, dy = y + 0.5 - side / 2;
                double r = Math.Sqrt(dx * dx + dy * dy) / scale;
                if (pixels[y * side + x] == 0xFF000000u) continue;
                if (r >= 158 && r < 166) ++litRing;
                if (r >= 171 && r < 179) ++litOutside;
                if ((r >= 134 && r < 148) || (r >= (glow ? 146 : 152) && r < (glow ? 179 : 171))) continue;
                throw new Exception(String.Format("OBS {0}: unexpected background #{1:X8} at ({2},{3})",
                    state, pixels[y * side + x], x + crop.X, y + crop.Y));
            }
            Require(litRing > 1000, state + " ring did not reappear");
            if (state == "first-start") Require(glow && litOutside > 0, "Default ring glow missing");
            if (!glow) Require(litOutside == 0, "Glow leaked into OBS capture");
        }

        private static void Capture(Window window, string state, bool idle = false)
        {
            var surface = (FrameworkElement)window.FindName("Surface");
            var size = new Size(surface.Width, surface.Height);
            surface.Measure(size);
            surface.Arrange(new Rect(size));
            surface.UpdateLayout();
            Require(surface.ActualWidth == size.Width, "Layout has zero width");
            CheckBlackKey(window, surface, state, idle);
            var path = Environment.GetEnvironmentVariable("DAB_TEST_IMAGES");
            if (String.IsNullOrEmpty(path)) return;
            Directory.CreateDirectory(path);
            var image = new RenderTargetBitmap((int)size.Width, (int)size.Height, 96, 96, PixelFormats.Pbgra32);
            image.Render(surface);
            var encoder = new PngBitmapEncoder();
            encoder.Frames.Add(BitmapFrame.Create(image));
            using (var file = File.Create(Path.Combine(path, state + ".png"))) encoder.Save(file);
        }

        public static void Run()
        {
            var root = Path.Combine(Path.GetTempPath(), "DabTimerUi-" + Guid.NewGuid().ToString("N"));
            long now = 0;
            var timer = new TimerEngine(() => now);
            var app = new Dashboard(root, timer, () => now);
            var window = app.Window;
            Action<string> click = name => ((ButtonBase)window.FindName(name)).RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
            Func<string, string> label = name => ((TextBlock)window.FindName(name)).Text;
            try
            {
                // Drive the actual WPF keyboard route without showing the window or sending global keys.
                var handle = new WindowInteropHelper(window).EnsureHandle();
                var source = HwndSource.FromHwnd(handle);
                Action<Key> press = key =>
                {
                    var e = new KeyEventArgs(Keyboard.PrimaryDevice, source, 0, key) { RoutedEvent = Keyboard.PreviewKeyDownEvent };
                    window.RaiseEvent(e);
                    Require(e.Handled, "Unhandled " + key);
                };
                var drawer = (Border)window.FindName("Drawer");
                Action<bool> checkDrawer = open =>
                {
                    Require(drawer.Visibility == (open ? Visibility.Visible : Visibility.Collapsed) &&
                        drawer.IsEnabled == open && Settings.Load(root).DrawerOpen == open, "Drawer state or preference");
                    Require(((Button)window.FindName("DrawerToggle")).IsEnabled, "Drawer cannot be toggled");
                };
                Action<string, int> checkIdle = (state, seconds) =>
                {
                    Require(timer.Phase == Stage.Idle && !timer.Preview && timer.SecondsLeft == seconds,
                        state + " idle countdown");
                    Require(label("State") == "" && label("Digits") == "" && label("BigPhase") == "",
                        state + " idle text");
                    Capture(window, state, idle: true);
                };
                var readout = (FrameworkElement)window.FindName("Readout");
                Action<string, bool> checkStarting = (state, preview) =>
                {
                    Require(timer.Phase == Stage.Starting && timer.Preview == preview, state + " lead-in");
                    Require(readout.Visibility == Visibility.Hidden && label("State") == "" &&
                        label("Digits") == "" && label("BigPhase") == "", state + " text during sweep");
                };
                Action<string> checkHeat = digits =>
                {
                    Require(timer.Phase == Stage.Heat && readout.Visibility == Visibility.Visible &&
                        label("State") == "HEAT" && label("Digits") == digits, "Heat should show " + digits);
                };
                checkDrawer(false);
                checkIdle("timer", 90);
                click("Primary");
                checkStarting("Start", false);
                now = 999;
                app.Refresh();
                checkStarting("Last lead-in millisecond", false);
                now = 1000;
                app.Refresh();
                checkHeat("01:30");
                Capture(window, "first-start");
                click("Reset");
                checkIdle("first-reset", 90);
                click("DrawerToggle");
                checkDrawer(true);
                checkIdle("timeline", 90);
                var ringGlow = (CheckBox)window.FindName("RingGlow");
                ringGlow.IsChecked = false;
                click("RingGlow");
                Require(!Settings.Load(root).RingGlow, "Save disabled ring glow");
                checkIdle("no-glow", 90);
                ringGlow.IsChecked = true;
                click("RingGlow");
                Require(Settings.Load(root).RingGlow, "Save enabled ring glow");
                click("SoundsTab");
                Require(((FrameworkElement)window.FindName("Sounds")).Visibility == Visibility.Visible, "Sounds tab");
                checkIdle("sounds", 90);
                click("Mute");
                click("DrawerToggle");
                checkDrawer(false);
                checkIdle("closed-sounds", 90);
                click("DrawerToggle");
                Require(((FrameworkElement)window.FindName("Sounds")).Visibility == Visibility.Visible, "Restore sounds tab");
                click("TimelineTab");
                click("DrawerToggle");
                // Sample a real test cycle with the standard durations and sound muted.
                press(Key.F8);
                checkStarting("F8", true);
                long previewStart = now;
                int previous = -1;
                for (int t = 0; t <= 11500; t += 20)
                {
                    now = previewStart + t;
                    app.Refresh();
                    if (t < 1000) checkStarting("F8", true);
                    if (t == 1000)
                    {
                        checkHeat("01:30");
                        Capture(window, "f8-start");
                    }
                    var ink = (SolidColorBrush)((TextBlock)window.FindName("State")).Foreground;
                    foreach (string name in new[] { "Digits", "BigPhase" })
                        Require(ink.Color == ((SolidColorBrush)((TextBlock)window.FindName(name)).Foreground).Color,
                            "Phase label and " + name + " diverged at " + t);
                    if (t >= 3000 && t <= 3400)
                    {
                        int blue = ink.Color.B;
                        if (t == 3000) Require(blue == 24, "Color snapped at cooling boundary");
                        if (previous >= 0) Require(blue >= previous && blue - previous <= 32, "Color transition jumped");
                        if (t == 3200) Require(blue > 60 && blue < 235, "Expected a blended midpoint");
                        if (t == 3400) Require(blue == 255, "Cooling transition did not settle");
                        previous = blue;
                        if (t % 100 == 0) Capture(window, "fade-" + (t - 3000).ToString("000"));
                    }
                    if (t == 7000) Require(ink.Color == Color.FromRgb(255, 233, 166), "Get ready should remain yellow at the Drop boundary");
                    if (t == 7200) Require(ink.Color.G > 166 && ink.Color.G < 233 && ink.Color.B > 166 && ink.Color.B < 201,
                        "Expected a blend between pastel yellow and pink");
                    if (t == 7400) Require(ink.Color == Color.FromRgb(255, 166, 201), "Drop dab should settle to pink");
                    if (t == 2980) Capture(window, "before-cooling");
                    if (t == 2000 || t == 4000 || t == 6000 || t == 8000 || t == 10000 || t == 11500)
                        Capture(window, "sequence-" + timer.Phase);
                }
                click("Reset");
                checkIdle("reset-after-test", 90);
                now += 500;
                app.Refresh();
                checkIdle("settled-reset", 90);
                // Enter the phase before sampling its settled color after a long time jump.
                Action<int> advance = ms =>
                {
                    now += ms - 500;
                    app.Refresh();
                    now += 500;
                    app.Refresh();
                };
                click("Primary");
                checkStarting("Start after reset", false);
                advance(1000);
                checkHeat("01:30");
                Capture(window, "start-after-reset");
                advance(13500);
                Require(timer.Phase == Stage.Heat && label("Digits") == "01:17", "Heat");
                Capture(window, "heat");
                click("DrawerToggle");
                checkDrawer(true);
                Require(timer.Phase == Stage.Heat && !timer.Paused && label("Digits") == "01:17", "Drawer interrupted session");
                click("Primary");
                now += 10000;
                app.Refresh();
                Require(timer.Paused && label("Digits") == "01:17", "Pause");
                Capture(window, "paused");
                click("Primary");
                advance(32000);
                Require(timer.Phase == Stage.Cooling && label("Digits") == "00:45", "Resume");
                Capture(window, "cooling");
                advance(44500);
                Require(timer.Phase == Stage.Drop, "Drop");
                Capture(window, "drop");
                click("Reset");
                checkIdle("reset-in-drop", 90);
                click("Edit");
                checkIdle("settings", 90);
                var heat = (TextBox)window.FindName("HeatSeconds");
                heat.Text = "0";
                click("DrawerToggle");
                checkDrawer(true);
                Require(heat.Text == "0", "Drawer discarded pending edits");
                click("Apply");
                checkIdle("invalid-settings", 90);
                heat.Text = "45";
                click("Apply");
                Require(Settings.Load(root).Heat == 45, "Apply timing and save");
                checkIdle("applied-settings", 105);
                click("Primary");
                checkStarting("Custom start", false);
                advance(1000);
                checkHeat("01:45");
                Capture(window, "start-custom");
                now += 135000;
                app.Refresh();
                Require(timer.Phase == Stage.Complete && label("Digits") == "00:00", "Complete");
                click("Primary");
                checkStarting("Restart", false);
                click("Reset");
                checkIdle("reset-custom", 105);
                ringGlow.IsChecked = false;
                click("RingGlow");
                press(Key.F8);
                checkStarting("Custom F8", true);
                advance(1000);
                checkHeat("01:45");
                Capture(window, "starting");
                advance(500);
                Capture(window, "preview");
                Require(timer.Phase == Stage.Heat, "First preview stage");
                press(Key.Space);
                Require(timer.Paused, "Space pauses test");
                press(Key.F8);
                checkIdle("cancel-f8", 105);
                click("Test");
                checkStarting("Test button", true);
                foreach (Stage stage in new[] { Stage.Heat, Stage.Cooling, Stage.Ready, Stage.Drop, Stage.Dab, Stage.Complete })
                {
                    advance(stage == Stage.Heat ? 1500 : 2000);
                    Require(timer.Preview && timer.Phase == stage, "Preview " + stage);
                    Capture(window, "test-" + stage);
                }
                press(Key.Space);
                checkStarting("Space", false);
                press(Key.F8);
                checkStarting("F8 must not replace a running timer", false);
                press(Key.R);
                checkIdle("keyboard-reset", 105);
                click("DrawerToggle");
                checkDrawer(false);
                checkIdle("closed-reset", 105);
            }
            finally
            {
                window.Close();
                if (Directory.Exists(root)) Directory.Delete(root, true);
            }
        }
    }
}
