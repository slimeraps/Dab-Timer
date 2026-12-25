using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;

namespace DabTimer
{
    // Static dial marks are rebuilt only when the palette changes.
    internal sealed class Dial
    {
        private readonly Canvas canvas;
        private readonly Point center = new Point(254, 205);
        private const int Radius = 162;
        private Path arc;
        private Ellipse bead;
        private Ellipse halo;
        private double last = -1;

        public Dial(Canvas host) { canvas = host; }

        public void ShowGlow(bool visible)
        {
            halo.Visibility = visible ? Visibility.Visible : Visibility.Collapsed;
        }

        private void Add(UIElement element, double x, double y)
        {
            Canvas.SetLeft(element, x);
            Canvas.SetTop(element, y);
            canvas.Children.Add(element);
        }

        private Point Polar(double radius, double sweep)
        {
            double angle = sweep * Math.PI * 2;
            return new Point(center.X + radius * Math.Sin(angle), center.Y - radius * Math.Cos(angle));
        }

        private static Brush WithAlpha(Color color, byte alpha)
        {
            return new SolidColorBrush(Color.FromArgb(alpha, color.R, color.G, color.B));
        }

        public void SetColors(Color a, Color b)
        {
            last = -1;
            canvas.Children.Clear();
            var gradient = new LinearGradientBrush(a, b, new Point(0, 1), new Point(1, 0));
            gradient.MappingMode = BrushMappingMode.Absolute;
            gradient.StartPoint = new Point(132, 335);
            gradient.EndPoint = new Point(375, 74);

            // Confine the halo to the outer rim. The center and crop edges stay pure black.
            const int haloRadius = 178;
            var mask = new RadialGradientBrush();
            mask.GradientStops.Add(new GradientStop(Colors.Transparent, 164.0 / haloRadius));
            mask.GradientStops.Add(new GradientStop(Color.FromArgb(92, 0, 0, 0), 166.0 / haloRadius));
            mask.GradientStops.Add(new GradientStop(Color.FromArgb(34, 0, 0, 0), 170.0 / haloRadius));
            mask.GradientStops.Add(new GradientStop(Color.FromArgb(8, 0, 0, 0), 174.0 / haloRadius));
            mask.GradientStops.Add(new GradientStop(Colors.Transparent, 1));
            halo = new Ellipse { Width = haloRadius * 2, Height = haloRadius * 2, OpacityMask = mask,
                Fill = new LinearGradientBrush(a, b, new Point(.16, .86), new Point(.84, .14)) };
            Add(halo, center.X - haloRadius, center.Y - haloRadius);

            var track = new Ellipse { Width = 332, Height = 332, StrokeThickness = 8,
                Stroke = new SolidColorBrush(Color.FromRgb(40, 52, 64)) };
            Add(track, center.X - 166, center.Y - 166);
            for (int i = 0; i < 120; i++)
            {
                var outer = Polar(146, i / 120.0);
                var inner = Polar(i % 5 == 0 ? 136 : 141, i / 120.0);
                Add(new Line { X1 = outer.X, Y1 = outer.Y, X2 = inner.X, Y2 = inner.Y,
                    Stroke = WithAlpha(Colors.AliceBlue, i % 5 == 0 ? (byte)125 : (byte)51),
                    StrokeThickness = i % 5 == 0 ? 1.6 : 1 }, 0, 0);
            }
            arc = new Path { Stroke = gradient, StrokeThickness = 8, StrokeStartLineCap = PenLineCap.Round,
                StrokeEndLineCap = PenLineCap.Round };
            Add(arc, 0, 0);
            bead = new Ellipse { Width = 16, Height = 16, Stroke = Brushes.White, StrokeThickness = 3,
                Fill = new SolidColorBrush(b) };
            Add(bead, 0, 0);
        }

        public void SetProgress(double elapsed)
        {
            if (elapsed == last) return;
            last = elapsed;
            var end = Polar(Radius, elapsed);
            if (elapsed <= 0) arc.Data = new EllipseGeometry(center, Radius, Radius);
            else if (elapsed >= 1) arc.Data = null;
            else
            {
                var path = new StreamGeometry();
                using (var g = path.Open())
                {
                    g.BeginFigure(end, false, false);
                    g.ArcTo(Polar(Radius, 0), new Size(Radius, Radius), 0, elapsed < .5, SweepDirection.Clockwise, true, true);
                }
                path.Freeze();
                arc.Data = path;
            }
            Canvas.SetLeft(bead, end.X - 8);
            Canvas.SetTop(bead, end.Y - 8);
        }
    }
}
