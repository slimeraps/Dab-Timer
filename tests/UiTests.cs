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

        private static void Capture(Window window, string state)
        {
            var surface = (FrameworkElement)window.FindName("Surface");
            var size = new Size(surface.Width, surface.Height);
            surface.Measure(size);
            surface.Arrange(new Rect(size));
            surface.UpdateLayout();
            Require(surface.ActualWidth == size.Width, "Layout has zero width");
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
                click("Apply");
                Require(label("Digits") == "01:45" && Settings.Load(root).Heat == 45, "Apply timing and save");
                click("Primary");
                now += 136000;
                app.Refresh();
                Require(timer.Phase == Stage.Complete && label("Digits") == "00:00", "Complete");
                click("Primary");
                Require(timer.Phase == Stage.Starting, "Restart");
                click("Reset");
                press(Key.F8);
                Require(timer.Preview && timer.Phase == Stage.Starting, "F8 starts test");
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
