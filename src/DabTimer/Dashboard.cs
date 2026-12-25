using System;
using System.Diagnostics;
using System.Reflection;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Markup;
using System.Windows.Media;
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
        private readonly PhasePalette palette = new PhasePalette();
        private readonly Func<long> visualTime;
        private static readonly TimeSpan TransitionFrame = TimeSpan.FromMilliseconds(16);
        private static readonly TimeSpan CountdownFrame = TimeSpan.FromMilliseconds(40);
        private readonly DispatcherTimer uiTick = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(40) };
        private readonly DispatcherTimer messageTick = new DispatcherTimer { Interval = TimeSpan.FromSeconds(4) };
        private readonly DispatcherTimer saveTick = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(350) };
        private const int FadeSeconds = 4, BlackHoldMs = 160, PreviewReturnMs = 400;
        private readonly Border blackout;
        private long? blackAt;
        private bool editing;
        private bool disposed;
        private string lastState;

        private T Find<T>(string name) where T : class { return (T)Window.FindName(name); }
        private Button Btn(string name) { return Find<Button>(name); }
        private TextBlock Label(string name) { return Find<TextBlock>(name); }
        private void Click(string name, Action action) { Btn(name).Click += delegate { action(); }; }
        private static SolidColorBrush Brush(string hex) { return new SolidColorBrush((Color)ColorConverter.ConvertFromString(hex)); }
        private static string Clock(int seconds) { return String.Format("{0:00}:{1:00}", seconds / 60, seconds % 60); }
        private bool Active { get { return engine.Phase != Stage.Idle && engine.Phase != Stage.Complete; } }

        public Dashboard(string directory, TimerEngine timer) : this(directory, timer, null) { }

        internal Dashboard(string directory, TimerEngine timer, Func<long> clock)
        {
            var watch = Stopwatch.StartNew();
            visualTime = clock ?? (() => watch.ElapsedMilliseconds);
            root = directory;
            settings = Settings.Load(root);
            engine = timer;
            audio = new AudioService(root);
            var assembly = Assembly.GetExecutingAssembly();
            using (var stream = assembly.GetManifestResourceStream("DabTimer.Dashboard.xaml"))
                Window = (Window)XamlReader.Load(stream);
            using (var icon = assembly.GetManifestResourceStream("DabTimer.app.ico"))
                Window.Icon = BitmapFrame.Create(icon, BitmapCreateOptions.None, BitmapCacheOption.OnLoad);
            blackout = Find<Border>("Blackout");
            var area = SystemParameters.WorkArea;
            double scale = Math.Min(1, Math.Min(area.Width / Window.Width, area.Height / Window.Height));
            Window.Width *= scale;
            Window.Height *= scale;
            Window.PreviewKeyDown += HandleKey;
            Window.Closed += delegate
            {
                disposed = true;
                if (saveTick.IsEnabled) Save();
                uiTick.Stop(); messageTick.Stop();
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
                Refresh();
                Save();
            };
            Click("Edit", BeginEdit);
            Click("Apply", Apply);
            Click("Cancel", () => SelectPanel("Timeline"));
            Click("Defaults", () => FillFields(new Settings()));
            SetupDurations();
            SetupAudio();
            dial = new Dial(Find<Canvas>("Orbit"), palette);
            foreach (string name in new[] { "State", "Digits", "BigPhase" })
                Label(name).Foreground = palette.Ink;
            Find<Ellipse>("StateDot").Fill = palette.Ink;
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
                Cue(2);
                // Count the hold from the first fully black frame, even on a late tick.
                if (settings.AutoClose)
                {
                    blackout.Opacity = 1;
                    blackAt = visualTime();
                }
            };
            uiTick.Tick += delegate { Refresh(); };
            saveTick.Tick += delegate { Save(); };
            messageTick.Tick += delegate { messageTick.Stop(); Find<Border>("Notice").Visibility = Visibility.Collapsed; };
            SelectPanel("Timeline");
            Configure();
            InitializeDrawer();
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
            blackAt = null;
            blackout.Opacity = 0;
        }

        private static double Ease(double t)
        {
            return t * t * (3 - 2 * t);
        }

        private void AdvanceExit(long now)
        {
            if (settings.AutoClose && engine.Phase == Stage.Dab)
            {
                // Use the unrounded phase clock so pauses, skipped frames and
                // F8's compressed time all produce the same fade.
                double duration = Math.Min(FadeSeconds, settings.Dab);
                blackout.Opacity = Ease(Math.Max(0, 1 - engine.PhaseSecondsLeft / duration));
                return;
            }
            if (!blackAt.HasValue) return;
            long elapsed = now - blackAt.Value - BlackHoldMs;
            if (elapsed < 0) return;
            if (!engine.Preview)
            {
                if (!audio.IsPlaying) Window.Close();
                return;
            }
            if (elapsed >= PreviewReturnMs) CancelExit();
            else blackout.Opacity = 1 - Ease(elapsed / (double)PreviewReturnMs);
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
            StopAudio();
            if (!Active)
            {
                CancelExit();
                engine.Start();
            }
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
            if (disposed) return;
            engine.Tick();
            long now = visualTime();
            AdvanceExit(now);
            if (disposed) return;
            palette.Advance(now);
            bool post = engine.Phase == Stage.Drop || engine.Phase == Stage.Dab;
            bool sweeping = engine.Phase == Stage.Starting;
            dial.SetProgress(sweeping || post ? engine.PhaseProgress : engine.Progress, sweeping);
            string digits = engine.Phase == Stage.Idle || sweeping || post ? String.Empty : Clock(engine.SecondsLeft);
            if (Label("Digits").Text != digits) Label("Digits").Text = digits;
            string stateKey = engine.Phase.ToString() + engine.Paused + engine.Preview;
            if (lastState != stateKey)
            {
                UpdatePhase(sweeping, post, stateKey, now);
            }
            bool animating = (sweeping && !engine.Paused) || palette.Fading || (blackAt.HasValue && engine.Preview) ||
                (settings.AutoClose && engine.Phase == Stage.Dab && !engine.Paused &&
                    (engine.Preview || engine.PhaseSecondsLeft <= FadeSeconds));
            var interval = animating ? TransitionFrame : CountdownFrame;
            if (uiTick.Interval != interval) uiTick.Interval = interval;
            if (animating || blackAt.HasValue || (Active && !engine.Paused))
            {
                if (!uiTick.IsEnabled) uiTick.Start();
            }
            else uiTick.Stop();
        }

        private void UpdatePhase(bool sweeping, bool post, string stateKey, long now)
        {
            lastState = stateKey;
            int index = (int)engine.Phase - (int)Stage.Heat;
            // Keep the capture area black without hiding the controls or changing the crop.
            bool idle = engine.Phase == Stage.Idle;
            Find<Grid>("Face").Visibility = idle ? Visibility.Hidden : Visibility.Visible;
            Find<Grid>("Readout").Visibility = sweeping ? Visibility.Hidden : Visibility.Visible;
            if (idle || sweeping) palette.Reset(Brush(Pink).Color);
            else palette.Select(engine.Phase == Stage.Complete ? Colors.White : Brush(ColorsForRows[index]).Color, now);
            string state = idle || sweeping || post ? String.Empty :
                engine.Paused ? "Paused" :
                engine.Phase == Stage.Complete ? (engine.Preview ? "Test complete" : "Complete") : Names[index];
            Label("State").Text = state.ToUpperInvariant();
            Find<StackPanel>("CountdownReadout").Visibility = post ? Visibility.Collapsed : Visibility.Visible;
            Find<Viewbox>("Takeover").Visibility = post ? Visibility.Visible : Visibility.Collapsed;
            Label("BigPhase").Text = post ? Names[index].ToUpperInvariant() : String.Empty;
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
