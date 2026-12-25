using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;

namespace DabTimer
{
    // All static geometry is built once. The palette updates the existing brushes.
    internal sealed class Dial
    {
        private readonly Canvas canvas;
        private readonly Point center = new Point(254, 205);
        private const int Radius = 162;
        private Path arc;
        private Ellipse bead;
        private Ellipse halo;
        private double last = -1;

        public Dial(Canvas host, PhasePalette palette)
        {
            canvas = host;
            DrawFace(palette);
        }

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

        private void DrawFace(PhasePalette palette)
        {
            // One halo, capped at 63/255 opacity. Fade on both sides of the
            // 8 px stroke and stop before the edge of a 360 px OBS crop.
            const int haloRadius = 178;
            var mask = new RadialGradientBrush();
            mask.GradientStops.Add(new GradientStop(Color.FromArgb(0, 0, 0, 0), 146.0 / haloRadius));
            mask.GradientStops.Add(new GradientStop(Color.FromArgb(78, 0, 0, 0), 151.0 / haloRadius));
            mask.GradientStops.Add(new GradientStop(Colors.Black, 158.0 / haloRadius));
            mask.GradientStops.Add(new GradientStop(Colors.Black, 166.0 / haloRadius));
            mask.GradientStops.Add(new GradientStop(Color.FromArgb(190, 0, 0, 0), 170.0 / haloRadius));
            mask.GradientStops.Add(new GradientStop(Color.FromArgb(62, 0, 0, 0), 175.0 / haloRadius));
            mask.GradientStops.Add(new GradientStop(Color.FromArgb(0, 0, 0, 0), 1));
            mask.Freeze();
            halo = new Ellipse { Width = haloRadius * 2, Height = haloRadius * 2, OpacityMask = mask,
                Opacity = 63.0 / 255.0, Fill = palette.Ring };
            Add(halo, center.X - haloRadius, center.Y - haloRadius);

            var track = new Ellipse { Width = 332, Height = 332, StrokeThickness = 8,
                Stroke = palette.Track };
            Add(track, center.X - 166, center.Y - 166);
            for (int i = 0; i < 120; i++)
            {
                var outer = Polar(146, i / 120.0);
                var inner = Polar(i % 5 == 0 ? 136 : 141, i / 120.0);
                Add(new Line { X1 = outer.X, Y1 = outer.Y, X2 = inner.X, Y2 = inner.Y,
                    Stroke = WithAlpha(Colors.AliceBlue, i % 5 == 0 ? (byte)125 : (byte)51),
                    StrokeThickness = i % 5 == 0 ? 1.6 : 1 }, 0, 0);
            }
            arc = new Path { Stroke = palette.Ring, StrokeThickness = 8, StrokeStartLineCap = PenLineCap.Round,
                StrokeEndLineCap = PenLineCap.Round };
            Add(arc, 0, 0);
            bead = new Ellipse { Width = 16, Height = 16, Stroke = Brushes.White, StrokeThickness = 3,
                Fill = palette.Ink };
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
