using System;
using System.Diagnostics;

namespace DabTimer
{
    internal enum Stage { Idle, Starting, Heat, Cooling, Ready, Drop, Dab, Complete }

    // Tick samples elapsed time. A slow UI frame never lengthens a stage.
    internal sealed class TimerEngine
    {
        private const int LeadInSeconds = 1;
        private const int DropSeconds = 10;
        private const int DabSeconds = 20;
        private const int PreviewStageMilliseconds = 2000;

        private readonly Func<long> milliseconds;
        private long startedAt;
        private long pausedAt;
        private int heatEnd;
        private int coolingEnd;
        private int countdownEnd;
        private int[] boundaries;

        public Stage Phase { get; private set; }
        public bool Paused { get; private set; }
        public bool Preview { get; private set; }
        public int SecondsLeft { get; private set; }
        public double Progress { get; private set; }
        public double PhaseProgress { get; private set; }

        public event Action HeatEnded;
        public event Action TimerEnded;
        public event Action SessionEnded;

        public TimerEngine() : this(CreateClock()) { }

        internal TimerEngine(Func<long> elapsedMilliseconds)
        {
            if (elapsedMilliseconds == null) throw new ArgumentNullException("elapsedMilliseconds");
            milliseconds = elapsedMilliseconds;
            Configure(30, 40, 20);
        }

        private static Func<long> CreateClock()
        {
            Stopwatch clock = Stopwatch.StartNew();
            return () => clock.ElapsedMilliseconds;
        }

        private bool Active
        {
            get { return Phase != Stage.Idle && Phase != Stage.Complete; }
        }

        public void Configure(int heatSeconds, int coolingSeconds, int readySeconds)
        {
            if (Active) throw new InvalidOperationException("Reset the timer before changing durations.");
            ValidateDuration(heatSeconds, "heatSeconds");
            ValidateDuration(coolingSeconds, "coolingSeconds");
            ValidateDuration(readySeconds, "readySeconds");

            // All three boundaries are measured from the end of the lead-in.
            heatEnd = heatSeconds;
            coolingEnd = heatEnd + coolingSeconds;
            countdownEnd = coolingEnd + readySeconds;
            boundaries = new[] { 0, heatEnd, coolingEnd, countdownEnd,
                countdownEnd + DropSeconds, countdownEnd + DropSeconds + DabSeconds };
            Reset();
        }

        private static void ValidateDuration(int seconds, string parameter)
        {
            if (seconds < 1 || seconds > 300)
                throw new ArgumentOutOfRangeException(parameter, "Choose a duration from 1 to 300 seconds.");
        }

        public void Reset()
        {
            Phase = Stage.Idle;
            Paused = false;
            Preview = false;
            SecondsLeft = countdownEnd;
            Progress = PhaseProgress = 0;
        }

        public void Start()
        {
            Begin(false);
        }

        public void StartPreview()
        {
            Begin(true);
        }

        private void Begin(bool preview)
        {
            if (Active) return;
            Reset();
            Preview = preview;
            startedAt = milliseconds();
            Phase = Stage.Starting;
        }

        public void Pause()
        {
            if (!Active || Paused) return;
            pausedAt = milliseconds();
            Paused = true;
            Advance(pausedAt);
        }

        public void Resume()
        {
            if (!Paused) return;
            startedAt += milliseconds() - pausedAt;
            Paused = false;
        }

        public void Tick()
        {
            if (Active && !Paused) Advance(milliseconds());
        }

        // Map each two-second preview slot onto its configured duration. All
        // phase logic, including missed alerts and pauses, stays shared.
        private double PreviewSeconds(long elapsedMs)
        {
            long slot = elapsedMs / PreviewStageMilliseconds;
            if (slot >= boundaries.Length - 1) return boundaries[boundaries.Length - 1];
            int duration = boundaries[slot + 1] - boundaries[slot];
            return boundaries[slot] + (elapsedMs % PreviewStageMilliseconds) * duration / (double)PreviewStageMilliseconds;
        }

        private void Advance(long now)
        {
            Stage previous = Phase;
            long elapsedMs = now - startedAt - 1000 * LeadInSeconds;
            double elapsed = Preview && elapsedMs >= 0 ? PreviewSeconds(elapsedMs) : elapsedMs / 1000.0;
            Progress = Math.Max(0, Math.Min(1, elapsed / countdownEnd));
            SecondsLeft = (int)Math.Ceiling(Math.Max(0, countdownEnd - Math.Max(0, elapsed)));

            if (elapsed < 0)
            {
                Phase = Stage.Starting;
                PhaseProgress = (elapsed + LeadInSeconds) / LeadInSeconds;
            }
            else if (elapsed < heatEnd)
            {
                Phase = Stage.Heat;
                PhaseProgress = elapsed / heatEnd;
            }
            else if (elapsed < coolingEnd)
            {
                Phase = Stage.Cooling;
                PhaseProgress = (elapsed - heatEnd) / (coolingEnd - heatEnd);
            }
            else if (elapsed < countdownEnd)
            {
                Phase = Stage.Ready;
                PhaseProgress = (elapsed - coolingEnd) / (countdownEnd - coolingEnd);
            }
            else if (elapsed < countdownEnd + DropSeconds)
            {
                Phase = Stage.Drop;
                PhaseProgress = (elapsed - countdownEnd) / DropSeconds;
                SecondsLeft = (int)Math.Ceiling(countdownEnd + DropSeconds - elapsed);
            }
            else if (elapsed < countdownEnd + DropSeconds + DabSeconds)
            {
                Phase = Stage.Dab;
                PhaseProgress = (elapsed - countdownEnd - DropSeconds) / DabSeconds;
                SecondsLeft = (int)Math.Ceiling(countdownEnd + DropSeconds + DabSeconds - elapsed);
            }
            else
            {
                Phase = Stage.Complete;
                Paused = false;
                PhaseProgress = 1;
                SecondsLeft = 0;
            }

            // Publish only the current phase's cue. Never replay missed alerts
            // in a burst after the window was blocked or the computer slept.
            if (previous == Phase) return;
            if (Phase == Stage.Cooling && HeatEnded != null) HeatEnded();
            else if (Phase == Stage.Drop && TimerEnded != null) TimerEnded();
            else if (Phase == Stage.Complete && SessionEnded != null) SessionEnded();
        }
    }
}
