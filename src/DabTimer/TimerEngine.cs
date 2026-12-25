using System;
using System.Diagnostics;

namespace DabTimer
{
    internal enum Stage { Idle, Starting, Heat, Cooling, Ready, Drop, Dab, Complete }

    // Tick samples elapsed time. A slow UI frame never lengthens a stage.
    internal sealed class TimerEngine
    {
        private const int LeadInMilliseconds = 1000;
        private const int PreviewStageMilliseconds = 2000;

        private readonly Func<long> milliseconds;
        private long startedAt;
        private long pausedAt;
        private int countdownEndMs;
        private int[] boundariesMs;

        public Stage Phase { get; private set; }
        public bool Paused { get; private set; }
        public bool Preview { get; private set; }
        public int SecondsLeft { get; private set; }
        public double PhaseSecondsLeft { get; private set; }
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
            Configure(30, 60, 10, 20);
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

        public static double ReadySeconds(int cooling)
        {
            return cooling / 5.0;
        }

        public void Configure(int heat, int cooling, int drop, int dab)
        {
            if (Active) throw new InvalidOperationException("Reset the timer before changing durations.");
            ValidateDuration(heat, "heat", 300);
            ValidateDuration(cooling, "cooling", 600);
            ValidateDuration(drop, "drop", 300);
            ValidateDuration(dab, "dab", 300);

            // Get Ready occupies the final fifth of cooling. Store the exact
            // transition in milliseconds, even when it falls between seconds.
            countdownEndMs = (heat + cooling) * 1000;
            int readyMs = (int)Math.Round(ReadySeconds(cooling) * 1000);
            int dropEndMs = countdownEndMs + drop * 1000;
            boundariesMs = new[] { 0, heat * 1000, countdownEndMs - readyMs,
                countdownEndMs, dropEndMs, dropEndMs + dab * 1000 };
            Reset();
        }

        private static void ValidateDuration(int seconds, string parameter, int maximum)
        {
            if (seconds < 1 || seconds > maximum)
                throw new ArgumentOutOfRangeException(parameter, "Choose a duration from 1 to " + maximum + " seconds.");
        }

        public void Reset()
        {
            Phase = Stage.Idle;
            Paused = false;
            Preview = false;
            SecondsLeft = countdownEndMs / 1000;
            PhaseSecondsLeft = 0;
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
            PhaseSecondsLeft = LeadInMilliseconds / 1000.0;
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
        private double PreviewMilliseconds(long elapsedMs)
        {
            long slot = elapsedMs / PreviewStageMilliseconds;
            if (slot >= boundariesMs.Length - 1) return boundariesMs[boundariesMs.Length - 1];
            int duration = boundariesMs[slot + 1] - boundariesMs[slot];
            return boundariesMs[slot] + (elapsedMs % PreviewStageMilliseconds) * duration / (double)PreviewStageMilliseconds;
        }

        private void Advance(long now)
        {
            Stage previous = Phase;
            long elapsedMs = now - startedAt - LeadInMilliseconds;
            double elapsed = Preview && elapsedMs >= 0 ? PreviewMilliseconds(elapsedMs) : elapsedMs;
            Progress = Math.Max(0, Math.Min(1, elapsed / countdownEndMs));

            if (elapsed < 0)
            {
                Phase = Stage.Starting;
                PhaseSecondsLeft = -elapsed / 1000.0;
                PhaseProgress = (elapsed + LeadInMilliseconds) / LeadInMilliseconds;
            }
            else if (elapsed < boundariesMs[boundariesMs.Length - 1])
            {
                // Normal and preview runs use the same five consecutive stages.
                int slot = 0;
                while (elapsed >= boundariesMs[slot + 1]) slot++;
                Phase = (Stage)((int)Stage.Heat + slot);
                int start = boundariesMs[slot], end = boundariesMs[slot + 1];
                PhaseProgress = (elapsed - start) / (end - start);
                PhaseSecondsLeft = (end - elapsed) / 1000.0;
                int displayEnd = elapsed < countdownEndMs ? countdownEndMs : end;
                SecondsLeft = (int)Math.Ceiling((displayEnd - elapsed) / 1000.0);
            }
            else
            {
                Phase = Stage.Complete;
                Paused = false;
                PhaseProgress = 1;
                PhaseSecondsLeft = 0;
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
