using System;
using System.Windows.Media;

namespace DabTimer
{
    // One elapsed-time fade keeps the ring, glow and text in step.
    internal sealed class PhasePalette
    {
        private const double DurationMs = 400;
        public readonly SolidColorBrush Ink = new SolidColorBrush();
        public readonly SolidColorBrush Track = new SolidColorBrush();

        private Color from, goal;
        private long started;
        public bool Fading { get; private set; }

        public void Reset(Color color)
        {
            Fading = false;
            goal = color;
            Paint(color);
        }

        public void Select(Color phase, long now)
        {
            if (phase == goal) return;
            // Continue from the visible color if a new phase interrupts a fade.
            from = Ink.Color;
            goal = phase;
            started = now;
            Fading = true;
        }

        public void Advance(long now)
        {
            if (!Fading) return;
            double t = Math.Max(0, (now - started) / DurationMs);
            if (t >= 1)
            {
                Reset(goal);
                return;
            }
            float ease = (float)(t * t * (3 - 2 * t));
            // Blend in linear light so crossing from orange to blue never dips toward black.
            Paint(Color.FromScRgb(1, from.ScR + (goal.ScR - from.ScR) * ease,
                from.ScG + (goal.ScG - from.ScG) * ease, from.ScB + (goal.ScB - from.ScB) * ease));
        }

        private void Paint(Color color)
        {
            Ink.Color = color;
            Track.Color = Color.FromRgb((byte)(color.R * .30), (byte)(color.G * .30), (byte)(color.B * .30));
        }
    }
}
