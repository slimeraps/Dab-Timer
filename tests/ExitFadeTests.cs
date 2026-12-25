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
    internal static class ExitFadeTests
    {
        private static void Require(bool condition, string message)
        {
            if (!condition) throw new InvalidOperationException("Exit fade: " + message);
        }

        // Measure the full rendered window, including its title bar and controls.
        private static long Brightness(FrameworkElement surface, bool black = false)
        {
            var size = new Size(896, 584);
            surface.Measure(size);
            surface.Arrange(new Rect(size));
            surface.UpdateLayout();
            var image = new RenderTargetBitmap(896, 584, 96, 96, PixelFormats.Pbgra32);
            image.Render(surface);
            var pixels = new uint[896 * 584];
            image.CopyPixels(pixels, 896 * 4, 0);
            long total = 0;
            foreach (uint pixel in pixels)
            {
                // WPF sometimes rounds anti-aliased text to alpha 254 before blackout.
                Require(black ? pixel == 0xFF000000u : pixel >> 24 >= 254, "Unexpected surface opacity or color.");
                total += (pixel >> 16 & 255) + (pixel >> 8 & 255) + (pixel & 255);
            }
            return total;
        }

        public static void Run()
        {
            Exercise(false, false);
            Exercise(false, true);
            Exercise(true, false);
            Exercise(true, true);
            Exercise(true, false, dab: 2, lateBy: 450);
            Exercise(true, true, dab: 2);
            Exercise(true, false, restart: true);
            foreach (string control in new[] { "AutoClose", "Primary", "Reset" })
                Exercise(true, false, control);
        }

        private static void Exercise(bool enabled, bool preview, string control = null, int dab = 20,
            int lateBy = 0, bool restart = false)
        {
            string root = Path.Combine(Path.GetTempPath(), "DabTimerFade-" + Guid.NewGuid().ToString("N"));
            Window window = null;
            bool closed = false;
            try
            {
                // Verify that the overlay also covers the open drawer on short sessions.
                var settings = new Settings { AutoClose = enabled, Muted = true, Dab = dab,
                    DrawerOpen = dab < 4 || control == "AutoClose" };
                settings.Save(root);
                long now = 0;
                var timer = new TimerEngine(() => now);
                var app = new Dashboard(root, timer, () => now);
                window = app.Window;
                window.Closed += delegate { closed = true; };
                var surface = (FrameworkElement)window.FindName("Surface");
                var blackout = (Border)window.FindName("Blackout");
                var source = HwndSource.FromHwnd(new WindowInteropHelper(window).EnsureHandle());
                Action<string> click = name => ((ButtonBase)window.FindName(name)).RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
                if (preview)
                    window.RaiseEvent(new KeyEventArgs(Keyboard.PrimaryDevice, source, 0, Key.F8) { RoutedEvent = Keyboard.PreviewKeyDownEvent });
                else click("Primary");

                // Normal defaults end at 121 s. F8 always gives Dab Time a 2 s slot.
                long finish = preview ? 11000 : 101000 + dab * 1000;
                int duration = Math.Min(4, dab);
                int quarter = preview ? 500 * duration / dab : 250 * duration;
                Action<int, double> at = (offset, opacity) =>
                {
                    now = finish + offset;
                    app.Refresh();
                    Require(!closed && Math.Abs(blackout.Opacity - opacity) < 0.002,
                        "Expected opacity " + opacity + ", got " + blackout.Opacity + " at " + offset +
                        " ms from end, preview=" + preview + ", enabled=" + enabled + ", dab=" + dab);
                };
                at(-4 * quarter - 1, 0);
                at(-4 * quarter, 0);
                Require(timer.Phase == Stage.Dab && timer.SecondsLeft == duration, "Wrong fade start.");
                at(-3 * quarter, enabled ? 0.15625 : 0);
                at(-2 * quarter, enabled ? 0.5 : 0);
                if (!enabled)
                {
                    at(-quarter, 0);
                    at(0, 0);
                    at(160, 0);
                    at(5000, 0);
                    Require(timer.Phase == Stage.Complete, "Disabled auto-close did not stay on Complete.");
                    return;
                }

                if (control == "Primary")
                {
                    click(control);
                    Require(timer.Paused, "Pause did not take effect.");
                    finish += 5000;
                    at(-2 * quarter, 0.5);
                    click(control);
                    Require(!timer.Paused, "Resume did not take effect.");
                    at(-2 * quarter, 0.5);
                }
                else if (control != null)
                {
                    if (control == "AutoClose") ((CheckBox)window.FindName(control)).IsChecked = false;
                    click(control);
                    Require(blackout.Opacity == 0, control + " did not immediately restore brightness.");
                    at(-quarter, 0);
                    at(0, 0);
                    at(5000, 0);
                    Require(timer.Phase == (control == "Reset" ? Stage.Idle : Stage.Complete),
                        control + " left the wrong phase.");
                    return;
                }
                at(-quarter, 0.84375);
                Require(timer.Phase == Stage.Dab && Brightness(surface) > 0, "Dab Time disappeared early.");
                // Count the hold from the first observed black frame, even after a late tick.
                at(lateBy, 1);
                Require(timer.Phase == Stage.Complete && timer.Preview == preview, "Wrong end state.");
                Require(Brightness(surface, true) == 0, "Visible pixels remained at full blackout.");
                at(lateBy + 159, 1);
                if (restart)
                {
                    click("Primary");
                    Require(blackout.Opacity == 0 && timer.Phase == Stage.Starting, "Restart remained black.");
                    at(lateBy + 160, 0);
                    at(lateBy + 1500, 0);
                    Require(timer.Phase == Stage.Heat, "Pending exit interrupted the next session.");
                }
                else if (preview)
                {
                    at(lateBy + 160, 1);
                    at(lateBy + 260, 0.84375);
                    at(lateBy + 360, 0.5);
                    at(lateBy + 460, 0.15625);
                    at(lateBy + 560, 0);
                    at(5000, 0);
                    Require(timer.Phase == Stage.Complete && Brightness(surface) > 0,
                        "F8 did not restore the completed dashboard.");
                }
                else
                {
                    now = finish + lateBy + 160;
                    app.Refresh();
                    Require(closed, "Normal cycle did not close after the hold.");
                }
            }
            finally
            {
                if (window != null && !closed) window.Close();
                File.Delete(Path.Combine(root, "settings-v2.txt"));
                if (Directory.Exists(root)) Directory.Delete(root);
            }
        }
    }
}
