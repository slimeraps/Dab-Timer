using System;
using System.Windows;
using System.Windows.Media;

namespace DabTimer
{
    // One elapsed-time fade drives all of the visible phase colors. Sharing the
    // brushes keeps text and ring in step, including when a frame is delayed.
    internal sealed class PhasePalette
    {
        private const double DurationMs = 400;
        private struct Palette
        {
            public Color Ink, Left, Right;
            public Palette(Color ink, Color left, Color right)
            {
                Ink = ink;
                Left = left;
                Right = right;
            }
        }

        public readonly SolidColorBrush Ink = new SolidColorBrush(Colors.White);
        public readonly SolidColorBrush Track = new SolidColorBrush();
        public readonly LinearGradientBrush Ring = new LinearGradientBrush(Colors.White, Colors.White,
            new Point(.16, .86), new Point(.84, .14));

        private Palette idle, from, goal;
        private bool initialized;
        private long started;
        public bool Fading { get; private set; }

        public void Configure(Color left, Color right)
        {
            // Old black backgrounds could migrate to an invisible black-on-black ring.
            if (Dark(left) && Dark(right)) left = right = Colors.White;
            idle = new Palette(Colors.White, left, right);
        }

        private static bool Dark(Color c)
        {
            return c.R < 12 && c.G < 12 && c.B < 12;
        }

        public void Select(Color? phase, long now)
        {
            Palette target = phase.HasValue ? new Palette(phase.Value, phase.Value, phase.Value) : idle;
            if (!initialized)
            {
                initialized = true;
                goal = target;
                Paint(goal);
                return;
            }
            if (target.Ink == goal.Ink && target.Left == goal.Left && target.Right == goal.Right) return;

            // If reset or a new session interrupts a fade, start from what is actually on screen.
            from = new Palette(Ink.Color, Ring.GradientStops[0].Color, Ring.GradientStops[1].Color);
            goal = target;
            started = now;
            Fading = true;
        }

        public void Advance(long now)
        {
            if (!Fading) return;
            double t = Math.Max(0, (now - started) / DurationMs);
            if (t >= 1)
            {
                Paint(goal);
                Fading = false;
                return;
            }
            float ease = (float)(t * t * (3 - 2 * t));
            Paint(new Palette(Mix(from.Ink, goal.Ink, ease), Mix(from.Left, goal.Left, ease),
                Mix(from.Right, goal.Right, ease)));
        }

        // Blend in linear light so crossing from orange to blue never dips toward black.
        private static Color Mix(Color a, Color b, float t)
        {
            if (a == b || t <= 0) return a;
            return Color.FromScRgb(1, a.ScR + (b.ScR - a.ScR) * t,
                a.ScG + (b.ScG - a.ScG) * t, a.ScB + (b.ScB - a.ScB) * t);
        }

        private void Paint(Palette p)
        {
            Ink.Color = p.Ink;
            Ring.GradientStops[0].Color = p.Left;
            Ring.GradientStops[1].Color = p.Right;
            Track.Color = Color.FromRgb((byte)(p.Ink.R * .30), (byte)(p.Ink.G * .30), (byte)(p.Ink.B * .30));
        }
    }
}
