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

        // The 360 px OBS crop is centered on the dial at (254,269) at 96 dpi.
        // Check the whole backdrop underneath the text as well as the outer margins.
        private static void CheckBlackKey(Window window, FrameworkElement surface, string state)
        {
            var readout = (FrameworkElement)window.FindName("Readout");
            var image = new RenderTargetBitmap(896, 584, 96, 96, PixelFormats.Pbgra32);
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
            var pixels = new uint[360 * 360];
            image.CopyPixels(new Int32Rect(74, 89, 360, 360), pixels, 360 * 4, 0);
            bool glow = ((CheckBox)window.FindName("RingGlow")).IsChecked == true;
            int litOutside = 0;
            for (int y = 0; y < 360; ++y)
            for (int x = 0; x < 360; ++x)
            {
                double dx = x - 179.5, dy = y - 179.5;
                double r = Math.Sqrt(dx * dx + dy * dy);
                if (pixels[y * 360 + x] == 0xFF000000u) continue;
                if (r >= 171 && r < 179) ++litOutside;
                if ((r >= 134 && r < 148) || (r >= 152 && r < (glow ? 179 : 171))) continue;
                throw new Exception(String.Format("OBS {0}: unexpected background #{1:X8} at ({2},{3})",
                    state, pixels[y * 360 + x], x + 74, y + 89));
            }
            if (state == "timer") Require(glow && litOutside > 0, "Default ring glow missing");
            if (!glow) Require(litOutside == 0, "Glow leaked into OBS capture");
        }

        private static void Capture(Window window, string state)
        {
            var surface = (FrameworkElement)window.FindName("Surface");
            var size = new Size(surface.Width, surface.Height);
            surface.Measure(size);
            surface.Arrange(new Rect(size));
            surface.UpdateLayout();
            Require(surface.ActualWidth == size.Width, "Layout has zero width");
            CheckBlackKey(window, surface, state);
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
            SettingsTests.Run();
            var root = Path.Combine(Path.GetTempPath(), "DabTimerUi-" + Guid.NewGuid().ToString("N"));
            long now = 0;
            var timer = new TimerEngine(() => now);
            var app = new Dashboard(root, timer);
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
                Require(label("Digits") == "01:30", "Initial time");
                Capture(window, "timer");
                var ringGlow = (CheckBox)window.FindName("RingGlow");
                ringGlow.IsChecked = false;
                click("RingGlow");
                Require(!Settings.Load(root).RingGlow, "Save disabled ring glow");
                Capture(window, "no-glow");
                ringGlow.IsChecked = true;
                click("RingGlow");
                Require(Settings.Load(root).RingGlow, "Save enabled ring glow");
                click("SoundsTab");
                Require(((FrameworkElement)window.FindName("Sounds")).Visibility == Visibility.Visible, "Sounds tab");
                Capture(window, "sounds");
                click("Mute");
                click("TimelineTab");
                click("Primary");
                now = 14500;
                app.Refresh();
                Require(timer.Phase == Stage.Heat && label("Digits") == "01:17", "Heat");
                Capture(window, "heat");
                click("Primary");
                now = 24500;
                app.Refresh();
                Require(timer.Paused && label("Digits") == "01:17", "Pause");
                Capture(window, "paused");
                click("Primary");
                now = 56500;
                app.Refresh();
                Require(timer.Phase == Stage.Cooling && label("Digits") == "00:45", "Resume");
                Capture(window, "cooling");
                now = 101000;
                app.Refresh();
                Require(timer.Phase == Stage.Drop, "Drop");
                Capture(window, "drop");
                click("Reset");
                Require(timer.Phase == Stage.Idle && label("Digits") == "01:30", "Reset in post phase");
                click("Edit");
                Capture(window, "settings");
                var heat = (TextBox)window.FindName("HeatSeconds");
                heat.Text = "0";
                click("Apply");
                Require(label("Digits") == "01:30", "Reject invalid duration");
                heat.Text = "45";
                ((TextBox)window.FindName("ColorA")).Text = "#FF6600";
                ((TextBox)window.FindName("ColorB")).Text = "#DD44FF";
                click("Apply");
                Require(label("Digits") == "01:45" && Settings.Load(root).Heat == 45, "Apply timing and save");
                click("Primary");
                now += 136000;
                app.Refresh();
                Require(timer.Phase == Stage.Complete && label("Digits") == "00:00", "Complete");
                click("Primary");
                Require(timer.Phase == Stage.Starting, "Restart");
                click("Reset");
                ringGlow.IsChecked = false;
                click("RingGlow");
                press(Key.F8);
                Require(timer.Preview && timer.Phase == Stage.Starting, "F8 starts test");
                Capture(window, "starting");
                now += 1500;
                app.Refresh();
                Capture(window, "preview");
                Require(timer.Phase == Stage.Heat, "First preview stage");
                press(Key.Space);
                Require(timer.Paused, "Space pauses test");
                press(Key.F8);
                Require(!timer.Preview && timer.Phase == Stage.Idle, "F8 exits paused preview");
                click("Test");
                foreach (Stage stage in new[] { Stage.Heat, Stage.Cooling, Stage.Ready, Stage.Drop, Stage.Dab, Stage.Complete })
                {
                    now += stage == Stage.Heat ? 1000 : 2000;
                    app.Refresh();
                    Require(timer.Preview && timer.Phase == stage, "Preview " + stage);
                    Capture(window, "test-" + stage);
                }
                press(Key.Space);
                press(Key.F8);
                Require(!timer.Preview && timer.Phase == Stage.Starting, "F8 must not replace a running timer");
                press(Key.R);
                Require(timer.Phase == Stage.Idle && label("Digits") == "01:45", "R restores configured duration");

            }
            finally
            {
                window.Close();
                if (Directory.Exists(root)) Directory.Delete(root, true);
            }
        }
    }
}
