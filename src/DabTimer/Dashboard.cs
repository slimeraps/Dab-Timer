using System;
using System.Reflection;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using System.Windows.Threading;

namespace DabTimer
{
    internal sealed partial class Dashboard
    {
        public Window Window { get; private set; }
        private readonly string root;
        private readonly Settings settings;
        private readonly AudioService audio;
        private readonly TimerEngine engine;
        private readonly Dial dial;
        private readonly DispatcherTimer uiTick = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(40) };
        private readonly DispatcherTimer messageTick = new DispatcherTimer { Interval = TimeSpan.FromSeconds(4) };
        private readonly DispatcherTimer saveTick = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(350) };
        private readonly DispatcherTimer exitTick = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(650) };
        private bool editing;
        private bool waitingToClose;
        private bool disposed;
        private string lastState;

        private T Find<T>(string name) where T : class { return (T)Window.FindName(name); }
        private Button Btn(string name) { return Find<Button>(name); }
        private TextBlock Label(string name) { return Find<TextBlock>(name); }
        private void Click(string name, Action action) { Btn(name).Click += delegate { action(); }; }
        private static SolidColorBrush Brush(string hex) { return new SolidColorBrush((Color)ColorConverter.ConvertFromString(hex)); }
        private static string Clock(int seconds) { return String.Format("{0:00}:{1:00}", seconds / 60, seconds % 60); }
        private bool Active { get { return engine.Phase != Stage.Idle && engine.Phase != Stage.Complete; } }

        public Dashboard(string directory, TimerEngine timer)
        {
            root = directory;
            settings = Settings.Load(root);
            engine = timer;
            audio = new AudioService(root);
            var assembly = Assembly.GetExecutingAssembly();
            using (var stream = assembly.GetManifestResourceStream("DabTimer.Dashboard.xaml"))
                Window = (Window)XamlReader.Load(stream);
            using (var icon = assembly.GetManifestResourceStream("DabTimer.app.ico"))
                Window.Icon = BitmapFrame.Create(icon, BitmapCreateOptions.None, BitmapCacheOption.OnLoad);
            var area = SystemParameters.WorkArea;
            double scale = Math.Min(1, Math.Min(area.Width / Window.Width, area.Height / Window.Height));
            Window.Width *= scale;
            Window.Height *= scale;
            Window.PreviewKeyDown += HandleKey;
            Window.Closed += delegate
            {
                disposed = true;
                if (saveTick.IsEnabled) Save();
                uiTick.Stop(); messageTick.Stop(); exitTick.Stop();
                audio.Dispose();
            };
            Find<Border>("TitleBar").MouseLeftButtonDown += delegate(object sender, MouseButtonEventArgs e)
            {
                if (e.LeftButton == MouseButtonState.Pressed) Window.DragMove();
            };
            Click("Close", Window.Close);
            Click("Minimize", () => Window.WindowState = WindowState.Minimized);
            Click("Pin", () => { settings.Pinned = !settings.Pinned; UpdatePin(); Save(); });
            UpdatePin();
            Click("Test", TestCycle);
            Click("Primary", Toggle);
            Click("Reset", Reset);
            Click("SoundsTab", () => SelectPanel("Sounds"));
            Click("TimelineTab", () => SelectPanel("Timeline"));
            var autoClose = Find<CheckBox>("AutoClose");
            autoClose.IsChecked = settings.AutoClose;
            autoClose.Click += delegate
            {
                settings.AutoClose = autoClose.IsChecked == true;
                if (!settings.AutoClose) CancelExit();
                Save();
            };
            Click("Edit", BeginEdit);
            Click("Apply", Apply);
            Click("Cancel", () => SelectPanel("Timeline"));
            Click("Defaults", () => FillFields(new Settings()));
            SetupColors("A");
            SetupColors("B");
            SetupAudio();
            dial = new Dial(Find<Canvas>("Orbit"));
            var glow = Find<CheckBox>("RingGlow");
            glow.IsChecked = settings.RingGlow;
            glow.Click += delegate
            {
                settings.RingGlow = glow.IsChecked == true;
                dial.ShowGlow(settings.RingGlow);
                Save();
            };
            engine.HeatEnded += () => Cue(0);
            engine.TimerEnded += () => Cue(1);
            engine.SessionEnded += delegate
            {
                waitingToClose = settings.AutoClose && !engine.Preview;
                Cue(2);
            };
            uiTick.Tick += delegate { Refresh(); };
            saveTick.Tick += delegate { Save(); };
            messageTick.Tick += delegate { messageTick.Stop(); Find<Border>("Notice").Visibility = Visibility.Collapsed; };
            exitTick.Tick += delegate
            {
                exitTick.Stop();
                if (waitingToClose && !disposed) Window.Close();
            };
            SelectPanel("Timeline");
            Configure();
        }

        private void UpdatePin()
        {
            Window.Topmost = settings.Pinned;
            Btn("Pin").Foreground = Brush(settings.Pinned ? "#6DEACE" : "#D9E1E9");
            Btn("Pin").ToolTip = settings.Pinned ? "Unpin window" : "Always on top";
        }

        private void ShowMessage(string message)
        {
            if (disposed) return;
            messageTick.Stop();
            Label("Message").Text = message;
            Find<Border>("Notice").Visibility = Visibility.Visible;
            messageTick.Start();
        }

        private void Save()
        {
            saveTick.Stop();
            try { settings.Save(root); }
            catch (Exception) { ShowMessage("Settings couldn’t be saved. Check access to the DabTimer folder in AppData."); }
        }

        private void CancelExit()
        {
            waitingToClose = false;
            exitTick.Stop();
        }

        private void HandleKey(object sender, KeyEventArgs e)
        {
            if (Keyboard.Modifiers != ModifierKeys.None) return;
            if (e.Key == Key.Escape && editing) { SelectPanel("Timeline"); e.Handled = true; return; }
            if (editing && e.Key == Key.Enter) { Apply(); e.Handled = true; return; }
            if (e.Key != Key.F8 && e.Key != Key.Space && e.Key != Key.R) return;
            if (editing && e.Key != Key.F8) return;
            e.Handled = true;
            if (e.IsRepeat) return;
            if (e.Key == Key.F8) TestCycle();
            else if (e.Key == Key.Space) Toggle();
            else Reset();
        }

        private void TestCycle()
        {
            if (editing) { ShowMessage("Apply or cancel edits before testing."); return; }
            if (Active)
            {
                if (engine.Preview) Reset();
                else ShowMessage("Reset the current timer before starting a test.");
                return;
            }
            CancelExit();
            StopAudio();
            SelectPanel("Timeline");
            engine.StartPreview();
            Refresh();
        }

        private void Toggle()
        {
            if (editing) return;
            CancelExit();
            StopAudio();
            if (!Active) engine.Start();
            else if (engine.Paused) engine.Resume();
            else
            {
                engine.Pause();
                if (engine.Paused) StopAudio();
            }
            Refresh();
        }

        private void Reset()
        {
            CancelExit();
            StopAudio();
            engine.Reset();
            Refresh();
        }

        public void Refresh()
        {
            engine.Tick();
            if (Active && !engine.Paused) { if (!uiTick.IsEnabled) uiTick.Start(); }
            else uiTick.Stop();
            bool post = engine.Phase == Stage.Drop || engine.Phase == Stage.Dab;
            dial.SetProgress(post ? engine.PhaseProgress : engine.Progress);
            string digits = Clock(engine.SecondsLeft);
            if (Label("Digits").Text != digits) Label("Digits").Text = digits;
            if (post) Label("Subline").Text = digits + " remaining";
            string stateKey = engine.Phase.ToString() + engine.Paused + engine.Preview;
            if (lastState == stateKey) return;
            lastState = stateKey;
            int index = (int)engine.Phase - (int)Stage.Heat;
            var color = Brush(index >= 0 && index < 5 ? ColorsForRows[index] : "#6DEACE");
            string state = engine.Phase == Stage.Idle ? "Ready" :
                engine.Phase == Stage.Starting ? "Starting" :
                engine.Phase == Stage.Complete ? "Complete" : Names[index];
            Label("State").Text = (engine.Paused ? "Paused" : post ? "After countdown" : state).ToUpperInvariant();
            Label("State").Foreground = color;
            Find<Ellipse>("StateDot").Fill = color;
            Label("Digits").Visibility = post ? Visibility.Collapsed : Visibility.Visible;
            Find<Viewbox>("Takeover").Visibility = post ? Visibility.Visible : Visibility.Collapsed;
            Label("BigPhase").Text = state.ToUpperInvariant();
            Label("BigPhase").Foreground = color;
            if (!post) Label("Subline").Text = engine.Paused ? state : engine.Phase == Stage.Complete ?
                (engine.Preview ? "Test finished" : "Session finished") :
                Active ? "Time remaining" : "Total countdown";
            if (Window.IsVisible && SystemParameters.ClientAreaAnimation)
            {
                var fade = new DoubleAnimation(0.52, 1, TimeSpan.FromMilliseconds(180)) { FillBehavior = FillBehavior.Stop };
                Find<StackPanel>("Readout").BeginAnimation(UIElement.OpacityProperty, fade);
            }
            bool pause = Active && !engine.Paused;
            Label("PrimaryText").Text = pause ? "Pause" : Active ? "Resume" :
                engine.Phase == Stage.Complete && !engine.Preview ? "Start again" : "Start timer";
            Find<Path>("PrimaryIcon").Data = Geometry.Parse(pause ? "M1,1 H7 V19 H1Z M11,1 H17 V19 H11Z" : "M1,1 L16,10 1,19Z");
            Label("TestLabel").Text = engine.Preview && Active ? "End test" : "Test cycle";
            Btn("Test").Foreground = Brush(engine.Preview && Active ? "#6DEACE" : "#D9E1E9");
            Label("Hint").Text = engine.Preview && Active ? "TEST CYCLE     /     2 seconds per phase     •     F8 to exit" :
                "Space  •  Start or pause       R  •  Reset";
            Btn("Edit").IsEnabled = !Active;
            PaintRows(index);
        }
    }
}
