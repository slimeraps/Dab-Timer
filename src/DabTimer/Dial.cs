using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;

namespace DabTimer
{
    // Static face and wave contours are rebuilt only when the palette changes.
    internal sealed class Dial
    {
        private readonly Canvas canvas;
        private readonly Point center = new Point(254, 205);
        private const int Radius = 162;
        private Path arc;
        private Ellipse bead;
        private double last = -1;

        public Dial(Canvas host) { canvas = host; }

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

        private void Circle(double r, Brush fill, Brush border, double thickness)
        {
            var shape = new Ellipse { Height = r * 2, Width = r * 2, Fill = fill,
                Stroke = border, StrokeThickness = thickness };
            Add(shape, center.X - r, center.Y - r);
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

            var haze = new RadialGradientBrush();
            haze.GradientStops.Add(new GradientStop(Color.FromArgb(56, a.R, a.G, a.B), 0.45));
            haze.GradientStops.Add(new GradientStop(Color.FromArgb(26, b.R, b.G, b.B), 0.64));
            haze.GradientStops.Add(new GradientStop(Colors.Transparent, 1));
            Circle(254, haze, null, 0);

            for (int n = 0; n < 29; ++n)
            {
                var curve = new StreamGeometry();
                using (var g = curve.Open())
                {
                    double t = n / 28.0;
                    g.BeginFigure(new Point(-5, 181 + t * 83), false, false);
                    g.BezierTo(new Point(52, 285 - 94 * t), new Point(38, 79 + t * 90),
                        new Point(153, 226 + t * 19), true, true);
                    g.LineTo(new Point(351, 231 - t * 57), true, true);
                    g.BezierTo(new Point(451, 81 + t * 15), new Point(421, 324 - t * 89),
                        new Point(517, 230 - t * 82), true, true);
                }
                curve.Freeze();
                Add(new Path { Data = curve, Stroke = gradient, StrokeThickness = 0.8, Opacity = .13 + .13 * Math.Sin(n * .12) }, 0, 0);
            }

            Circle(172, new SolidColorBrush(Color.FromRgb(13, 20, 28)), WithAlpha(b, 38), 1);
            Circle(167, null, WithAlpha(a, 19), 9);
            Circle(166, null, new SolidColorBrush(Color.FromRgb(40, 52, 64)), 8);
            var face = new LinearGradientBrush(Color.FromRgb(18, 28, 38), Color.FromRgb(12, 16, 23), 80);
            Circle(156, face, null, 0);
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
