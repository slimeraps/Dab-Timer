using System;
using System.IO;
using System.Windows;
using System.Windows.Controls;

namespace DabTimer
{
    internal static class EditorTests
    {
        private static void Check(bool condition, string message)
        {
            if (!condition) throw new InvalidOperationException("Timing editor: " + message);
        }

        private static bool HasText(DependencyObject parent, string text)
        {
            var block = parent as TextBlock;
            if (block != null) return block.Text == text;
            foreach (var item in LogicalTreeHelper.GetChildren(parent))
                if (item is DependencyObject && HasText((DependencyObject)item, text)) return true;
            return false;
        }

        public static void Run()
        {
            string root = Path.Combine(Path.GetTempPath(), "DabTimerEdit-" + Guid.NewGuid().ToString("N"));
            Window window = null;
            try
            {
                new Settings { DrawerOpen = true, Muted = true, RingGlow = false, Volume = 12 }.Save(root);
                long now = 0;
                var timer = new TimerEngine(() => now);
                var app = new Dashboard(root, timer, () => now);
                window = app.Window;
                Action<string> click = name => ((Button)window.FindName(name)).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                Func<string, TextBox> field = name => (TextBox)window.FindName(name + "Seconds");
                var ready = (TextBlock)window.FindName("ReadySummary");
                var panel = (FrameworkElement)window.FindName("SettingsPanel");
                var main = (StackPanel)window.FindName("MainRows");
                var post = (StackPanel)window.FindName("PostRows");
                Check(HasText(main, "00:48") && HasText(main, "00:12"), "Default timeline doubles up on Get ready.");
                click("Edit");
                Check(window.FindName("ReadySeconds") == null && ready.Text == "12 s", "Get ready should be automatic.");
                field("Cooling").Text = "601";
                click("Apply");
                Check(ready.Text == "—" && panel.Visibility == Visibility.Visible, "Invalid cooling accepted.");
                field("Cooling").Text = "600";
                Check(ready.Text == "120 s", "Largest migrated cooling duration is invalid.");
                field("Cooling").Text = "37";
                Check(ready.Text == "7.4 s", "Get ready calculation is stale or rounded.");
                field("Heat").Text = "9";
                field("Drop").Text = "1.5";
                click("Apply");
                Check(panel.Visibility == Visibility.Visible, "Fractional Drop dab accepted.");
                field("Drop").Text = "3";
                field("Dab").Text = "0";
                click("Apply");
                Check(panel.Visibility == Visibility.Visible && timer.SecondsLeft == 90 &&
                    Settings.Load(root).Heat == 30, "Invalid Dab time partially applied.");
                field("Dab").Text = "6";
                click("Apply");
                var saved = Settings.Load(root);
                Check(saved.Heat == 9 && saved.Cooling == 37 && saved.Drop == 3 && saved.Dab == 6 &&
                    saved.Muted && saved.Volume == 12 && !saved.RingGlow && saved.DrawerOpen, "Unexpected saved settings.");
                Check(HasText(main, "00:29.6") && HasText(main, "00:07.4") &&
                    HasText(post, "00:03") && HasText(post, "00:06"), "Timeline does not match phase durations.");
                click("Edit");
                click("Defaults");
                Check(field("Heat").Text == "30" && field("Cooling").Text == "60" && ready.Text == "12 s" &&
                    field("Drop").Text == "10" && field("Dab").Text == "20", "Restore defaults failed.");
                click("Cancel");
                Check(timer.SecondsLeft == 46, "Cancel changed the countdown.");
                click("Primary");
                Action<long, Stage> at = (ms, phase) =>
                {
                    now = ms;
                    app.Refresh();
                    Check(timer.Phase == phase, "Expected " + phase + " at " + ms + " ms.");
                };
                at(39599, Stage.Cooling);
                at(39600, Stage.Ready);
                at(47000, Stage.Drop);
                at(50000, Stage.Dab);
                at(56000, Stage.Complete);
            }
            finally
            {
                if (window != null) window.Close();
                if (Directory.Exists(root)) Directory.Delete(root, true);
            }
        }
    }
}
