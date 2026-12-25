using System;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;

namespace DabTimer
{
    internal sealed partial class Dashboard
    {
        private static readonly string[] Names = { "Heat", "Cooling", "Get ready", "Drop dab", "Dab time" };
        private const string ReadyColor = "#FFE9A6";
        private static readonly string[] ColorsForRows = { "#FF6118", "#90DFFF", ReadyColor, "#FFA6C9", "#90DFFF" };
        private static readonly string[] Symbols = {
            "M11,2 C11,7 5,8 5,14 A7,7 0 1 0 19,14 C19,10 17,8 16,7 Q16,10 14,11 Q15,6 11,2Z M10,20 Q8,17 12,13 Q16,17 14,20",
            "M12,2 V22 M3.3,7 L20.7,17 M3.3,17 L20.7,7 M9,4 L12,7 15,4 M9,20 L12,17 15,20 M4,10 L7.5,9.5 7,6 M17,6 L16.5,9.5 20,10 M4,14 L7.5,14.5 7,18 M17,18 L16.5,14.5 20,14",
            "M10,2 H14 M12,2 V5 M18,7 L20,5 M12,9 V13 L15,14 M12,5 A8,8 0 1 1 12,21 A8,8 0 1 1 12,5",
            "M12,2 C10,6 5,10 5,14 A7,7 0 1 0 19,14 C19,10 14,6 12,2 Z M9,14 Q9,17 12,17",
            "M10,4 Q11,12 18,13 Q11,14 10,21 Q9,14 2,13 Q9,12 10,4 Z M18,2 V8 M15,5 H21"
        };
        private readonly Border[] rows = new Border[5];
        private readonly TextBlock[] times = new TextBlock[5];

        private void Configure()
        {
            engine.Configure(settings.Heat, settings.Cooling, settings.Drop, settings.Dab);
            palette.Configure(Brush(settings.ColorA).Color, Brush(settings.ColorB).Color);
            dial.ShowGlow(settings.RingGlow);
            double[] durations = { settings.Heat, settings.Cooling - settings.Ready, settings.Ready, settings.Drop, settings.Dab };
            for (int i = 0; i < 5; i++)
            {
                if (rows[i] == null) BuildRow(i);
                // Each fifth is an exact number of tenths, including subsecond phases.
                int tenths = (int)Math.Round(durations[i] * 10);
                times[i].Text = Clock(tenths / 10) + (tenths % 10 == 0 ? "" : "." + (tenths % 10));
            }
            lastState = null;
            Refresh();
        }

        private void BuildRow(int i)
        {
            var accent = Brush(ColorsForRows[i]);
            var grid = new Grid { Margin = new Thickness(11, 0, 15, 0) };
            var icon = new Path { Data = Geometry.Parse(Symbols[i]), Stroke = accent, StrokeThickness = 1.7,
                StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round,
                StrokeLineJoin = PenLineJoin.Round, Height = 24, Width = 24, VerticalAlignment = VerticalAlignment.Center,
                HorizontalAlignment = HorizontalAlignment.Center };
            grid.Children.Add(new Border { Background = Brush("#16" + ColorsForRows[i].Substring(1)),
                HorizontalAlignment = HorizontalAlignment.Left, Width = 34, Height = 34, CornerRadius = new CornerRadius(9), Child = icon });
            grid.Children.Add(new TextBlock { Text = Names[i], VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(47, 0, 0, 0), FontSize = 15, FontWeight = FontWeights.SemiBold });
            times[i] = new TextBlock { HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Center,
                FontFamily = new FontFamily("Consolas"), FontSize = 16, Foreground = Brush("#BDCAD9") };
            grid.Children.Add(times[i]);
            rows[i] = new Border { Height = 49, BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(11),
                Margin = new Thickness(0, 0, 0, 6), Child = grid };
            Find<StackPanel>(i < 3 ? "MainRows" : "PostRows").Children.Add(rows[i]);
        }

        private void PaintRows(int current)
        {
            for (int i = 0; i < rows.Length; i++)
            {
                string rgb = ColorsForRows[i].Substring(1);
                bool active = current == i;
                rows[i].Background = Brush(active ? "#18" + rgb : "#191F28");
                rows[i].BorderBrush = Brush(active ? "#B0" + rgb : "#262E3A");
                rows[i].Opacity = current > i && Active ? 0.57 : 1;
                times[i].Foreground = active ? palette.Ink : Brush("#BDCAD9");
            }
        }

        private void SelectPanel(string panel)
        {
            editing = panel == "SettingsPanel";
            Btn("Primary").IsEnabled = !editing;
            Btn("Reset").IsEnabled = !editing;
            foreach (string name in new[] { "Timeline", "Sounds", "SettingsPanel" })
                Find<FrameworkElement>(name).Visibility = panel == name ? Visibility.Visible : Visibility.Collapsed;
            foreach (string name in new[] { "Timeline", "Sounds" })
            {
                bool chosen = panel == name || (name == "Timeline" && editing);
                Btn(name + "Tab").Background = Brush(chosen ? "#29323D" : "#00000000");
                Btn(name + "Tab").Foreground = Brush(chosen ? "#F6FAFE" : "#A4B1C2");
            }
            if (panel != "Sounds" && previewIndex >= 0) StopAudio();
        }

        private void BeginEdit()
        {
            if (Active) return;
            CancelExit();
            FillFields(settings);
            SelectPanel("SettingsPanel");
        }

        private void FillFields(Settings values)
        {
            Label("Validation").Text = "";
            Find<TextBox>("HeatSeconds").Text = values.Heat.ToString();
            Find<TextBox>("CoolingSeconds").Text = values.Cooling.ToString();
            Find<TextBox>("DropSeconds").Text = values.Drop.ToString();
            Find<TextBox>("DabSeconds").Text = values.Dab.ToString();
            Find<TextBox>("ColorA").Text = values.ColorA;
            Find<TextBox>("ColorB").Text = values.ColorB;
        }

        private void SetupColors(string slot)
        {
            var box = Find<TextBox>("Color" + slot);
            var swatch = Btn("Swatch" + slot);
            box.TextChanged += delegate
            {
                if (Settings.ValidColor(box.Text)) swatch.Background = Brush(box.Text);
            };
            swatch.Click += delegate
            {
                using (var chooser = new System.Windows.Forms.ColorDialog { FullOpen = true })
                {
                    if (Settings.ValidColor(box.Text)) chooser.Color = System.Drawing.ColorTranslator.FromHtml(box.Text);
                    if (chooser.ShowDialog() == System.Windows.Forms.DialogResult.OK)
                        box.Text = String.Format("#{0:X2}{1:X2}{2:X2}", chooser.Color.R, chooser.Color.G, chooser.Color.B);
                }
            };
        }

        private void SetupDurations()
        {
            Label("ReadySummary").Foreground = Brush(ReadyColor);
            Find<TextBox>("CoolingSeconds").TextChanged += delegate
            {
                int cooling;
                Label("ReadySummary").Text = Duration("Cooling", 600, out cooling)
                    ? TimerEngine.ReadySeconds(cooling).ToString("0.#", CultureInfo.InvariantCulture) + " s"
                    : "—";
            };
        }

        private bool Duration(string name, int maximum, out int seconds)
        {
            return int.TryParse(Find<TextBox>(name + "Seconds").Text, NumberStyles.None,
                CultureInfo.InvariantCulture, out seconds) && seconds >= 1 && seconds <= maximum;
        }

        private void Apply()
        {
            if (Active || !editing) return;
            int heat, cooling, drop, dab;
            string a = Find<TextBox>("ColorA").Text, b = Find<TextBox>("ColorB").Text;
            if (!Duration("Cooling", 600, out cooling))
            {
                Label("Validation").Text = "Cooling needs 1 to 600 whole seconds.";
                return;
            }
            if (!Duration("Heat", 300, out heat) || !Duration("Drop", 300, out drop) || !Duration("Dab", 300, out dab))
            {
                Label("Validation").Text = "Use 1 to 300 whole seconds for Heat, Drop dab and Dab time.";
                return;
            }
            if (!Settings.ValidColor(a) || !Settings.ValidColor(b))
            {
                Label("Validation").Text = "Enter two hex colors, such as #62F2CB.";
                return;
            }
            settings.Heat = heat;
            settings.Cooling = cooling;
            settings.Drop = drop;
            settings.Dab = dab;
            settings.ColorA = a;
            settings.ColorB = b;
            Configure();
            SelectPanel("Timeline");
            Save();
        }
    }
}
