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
        private const int Radius = 162, HaloRadius = 178;
        private readonly Canvas markings = new Canvas();
        private bool sweeping;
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

        private static void Add(Canvas layer, UIElement element, double x, double y)
        {
            Canvas.SetLeft(element, x);
            Canvas.SetTop(element, y);
            layer.Children.Add(element);
        }

        private static Point Polar(Point origin, double radius, double sweep)
        {
            double angle = sweep * Math.PI * 2;
            return new Point(origin.X + radius * Math.Sin(angle), origin.Y - radius * Math.Cos(angle));
        }

        private static Brush WithAlpha(Color color, byte alpha)
        {
            return new SolidColorBrush(Color.FromArgb(alpha, color.R, color.G, color.B));
        }

        private void DrawFace(PhasePalette palette)
        {
            // One halo, capped at 63/255 opacity. Fade on both sides of the
            // 8 px stroke and stop before the edge of a 360 px OBS crop.
            var mask = new RadialGradientBrush();
            mask.GradientStops.Add(new GradientStop(Color.FromArgb(0, 0, 0, 0), 146.0 / HaloRadius));
            mask.GradientStops.Add(new GradientStop(Color.FromArgb(78, 0, 0, 0), 151.0 / HaloRadius));
            mask.GradientStops.Add(new GradientStop(Colors.Black, 158.0 / HaloRadius));
            mask.GradientStops.Add(new GradientStop(Colors.Black, 166.0 / HaloRadius));
            mask.GradientStops.Add(new GradientStop(Color.FromArgb(190, 0, 0, 0), 170.0 / HaloRadius));
            mask.GradientStops.Add(new GradientStop(Color.FromArgb(62, 0, 0, 0), 175.0 / HaloRadius));
            mask.GradientStops.Add(new GradientStop(Color.FromArgb(0, 0, 0, 0), 1));
            mask.Freeze();
            halo = new Ellipse { Width = HaloRadius * 2, Height = HaloRadius * 2, OpacityMask = mask,
                Opacity = 63.0 / 255.0, Fill = palette.Ink };
            Add(canvas, halo, center.X - HaloRadius, center.Y - HaloRadius);

            Add(canvas, markings, 0, 0);
            var track = new Ellipse { Width = 332, Height = 332, StrokeThickness = 8,
                Stroke = palette.Track };
            Add(markings, track, center.X - 166, center.Y - 166);
            for (int i = 0; i < 120; i++)
            {
                var outer = Polar(center, 146, i / 120.0);
                var inner = Polar(center, i % 5 == 0 ? 136 : 141, i / 120.0);
                Add(markings, new Line { X1 = outer.X, Y1 = outer.Y, X2 = inner.X, Y2 = inner.Y,
                    Stroke = WithAlpha(Colors.AliceBlue, i % 5 == 0 ? (byte)125 : (byte)51),
                    StrokeThickness = i % 5 == 0 ? 1.6 : 1 }, 0, 0);
            }
            arc = new Path { Stroke = palette.Ink, StrokeThickness = 8, StrokeStartLineCap = PenLineCap.Round,
                StrokeEndLineCap = PenLineCap.Round };
            Add(canvas, arc, 0, 0);
            bead = new Ellipse { Width = 16, Height = 16, Stroke = Brushes.White, StrokeThickness = 3,
                Fill = palette.Ink };
            Add(canvas, bead, 0, 0);
        }

        // A stroke for the ring, or a filled sector to reveal the same portion of the halo.
        private static Geometry Arc(Point origin, double radius, double start, double end, bool sector)
        {
            var path = new StreamGeometry();
            using (var g = path.Open())
            {
                var first = Polar(origin, radius, start);
                g.BeginFigure(sector ? origin : first, sector, sector);
                if (sector) g.LineTo(first, true, false);
                g.ArcTo(Polar(origin, radius, end), new Size(radius, radius), 0,
                    end - start > .5, SweepDirection.Clockwise, true, true);
            }
            path.Freeze();
            return path;
        }

        public void SetProgress(double elapsed, bool sweep)
        {
            if (elapsed == last && sweeping == sweep) return;
            last = elapsed;
            if (sweeping != sweep)
            {
                sweeping = sweep;
                markings.Visibility = bead.Visibility = sweep ? Visibility.Hidden : Visibility.Visible;
                if (!sweep) halo.Clip = null;
            }

            // Light clockwise from twelve during the lead-in. The countdown
            // then consumes the same circle clockwise from twelve.
            double start = sweep ? 0 : elapsed, end = sweep ? elapsed : 1;
            if (end <= start) arc.Data = null;
            else if (end - start >= 1) arc.Data = new EllipseGeometry(center, Radius, Radius);
            else arc.Data = Arc(center, Radius, start, end, false);

            if (sweep)
            {
                var origin = new Point(HaloRadius, HaloRadius);
                halo.Clip = elapsed <= 0 ? Geometry.Empty : elapsed >= 1 ? null :
                    Arc(origin, HaloRadius + 1, 0, elapsed, true);
                return;
            }
            var tip = Polar(center, Radius, elapsed);
            Canvas.SetLeft(bead, tip.X - 8);
            Canvas.SetTop(bead, tip.Y - 8);
        }
    }
}
