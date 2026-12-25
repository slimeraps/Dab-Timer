using System;

namespace DabTimer
{
    internal static class TimerTests
    {
        public static void Run()
        {
            DefaultTimeline();
            PauseAndReset();
            CustomDurations();
            MissedFrames();
            PreviewTimeline();
        }

        private static void Check(bool condition, string message)
        {
            if (!condition) throw new InvalidOperationException(message);
        }

        private static void Expect(TimerEngine timer, Stage phase, int seconds)
        {
            Check(timer.Phase == phase && timer.SecondsLeft == seconds,
                "Expected " + phase + " " + seconds + ", got " + timer.Phase + " " + timer.SecondsLeft);
            Check(timer.Progress >= 0 && timer.Progress <= 1, "Countdown progress out of range.");
            Check(timer.PhaseProgress >= 0 && timer.PhaseProgress <= 1, "Stage progress out of range.");
        }

        private static void DefaultTimeline()
        {
            long now = 0;
            var timer = new TimerEngine(() => now);
            string events = "";
            timer.HeatEnded += () => events += "H";
            timer.TimerEnded += () => events += "T";
            timer.SessionEnded += () => events += "S";
            Action<long, Stage, int> at = (time, phase, remaining) =>
            {
                now = time;
                timer.Tick();
                timer.Tick(); // Multiple renders at the same instant must be harmless.
                Expect(timer, phase, remaining);
            };

            at(0, Stage.Idle, 90);
            timer.Start();
            at(999, Stage.Starting, 90);
            at(1000, Stage.Heat, 90);
            at(1999, Stage.Heat, 90);
            at(2000, Stage.Heat, 89);
            at(30999, Stage.Heat, 61);
            Check(events == "", "Unexpected alert before cooling.");
            at(31000, Stage.Cooling, 60);
            Check(events == "H", "Heat alert should fire once.");
            at(46000, Stage.Cooling, 45);
            Check(timer.Progress == 0.5 && timer.PhaseProgress == 0.3125, "Incorrect fractional progress.");
            at(78999, Stage.Cooling, 13);
            at(79000, Stage.Ready, 12);
            at(90999, Stage.Ready, 1);
            at(91000, Stage.Drop, 10);
            Check(events == "HT" && timer.Progress == 1, "Countdown should end at zero.");
            at(100999, Stage.Drop, 1);
            at(101000, Stage.Dab, 20);
            at(111000, Stage.Dab, 10);
            Check(timer.Progress == 1 && timer.PhaseProgress == 0.5, "Incorrect post-stage progress.");
            at(117000, Stage.Dab, 4);
            Check(timer.PhaseSecondsLeft == 4, "Final four seconds should start here.");
            at(117123, Stage.Dab, 4);
            Check(timer.PhaseSecondsLeft == 3.877, "Dab remaining time was rounded.");
            at(120999, Stage.Dab, 1);
            Check(timer.PhaseSecondsLeft == 0.001, "Lost the final millisecond.");
            at(121000, Stage.Complete, 0);
            Check(timer.PhaseSecondsLeft == 0, "Completed session still has time left.");
            at(150000, Stage.Complete, 0);
            Check(events == "HTS", "Session end should fire once.");
            timer.Start();
            Expect(timer, Stage.Starting, 90);
            at(181000, Stage.Cooling, 60);
            Check(events == "HTSH", "Restart should rearm the cues.");
        }

        private static void PauseAndReset()
        {
            long now = 500;
            var timer = new TimerEngine(() => now);
            long[] offsets = { 0, 1000, 31000, 79000, 91000, 101000 };
            Stage[] stages = { Stage.Starting, Stage.Heat, Stage.Cooling, Stage.Ready, Stage.Drop, Stage.Dab };
            for (int i = 0; i < stages.Length; i++)
            {
                timer.Start();
                now += offsets[i] + 250;
                timer.Pause(); // Pause must account for time since the last render.
                Check(timer.Paused && timer.Phase == stages[i], "Failed to pause " + stages[i]);
                double fraction = timer.PhaseProgress;
                now += 600000;
                timer.Tick();
                timer.Pause();
                timer.Start();
                Check(timer.Paused && timer.PhaseProgress == fraction, "Paused timer moved.");
                timer.Resume();
                now += 500;
                timer.Tick();
                Check(!timer.Paused && timer.Phase == stages[i] && timer.PhaseProgress > fraction,
                    "Resume lost the fractional position.");
                timer.Pause();
                timer.Reset();
                timer.Resume();
                now += 200000;
                timer.Tick();
                Expect(timer, Stage.Idle, 90);
                Check(!timer.Paused && timer.Progress == 0 && timer.PhaseProgress == 0, "Incomplete reset.");
            }
        }

        private static void CustomDurations()
        {
            long now = 0;
            var timer = new TimerEngine(() => now);
            timer.Configure(300, 600, 300, 300);
            foreach (var invalid in new Action[] {
                () => timer.Configure(0, 2, 3, 4), () => timer.Configure(301, 2, 3, 4),
                () => timer.Configure(1, 0, 3, 4), () => timer.Configure(1, 601, 3, 4),
                () => timer.Configure(1, 2, 0, 4), () => timer.Configure(1, 2, 301, 4),
                () => timer.Configure(1, 2, 3, 0), () => timer.Configure(1, 2, 3, 301) })
            {
                try { invalid(); }
                catch (ArgumentOutOfRangeException) { continue; }
                throw new Exception("Invalid duration accepted.");
            }
            Expect(timer, Stage.Idle, 900);
            timer.Configure(1, 37, 3, 7);
            timer.Start();
            Expect(timer, Stage.Starting, 38);
            bool rejected = false;
            try { timer.Configure(1, 1, 1, 1); }
            catch (InvalidOperationException) { rejected = true; }
            Check(rejected, "Durations changed during a session.");
            now = 2000;
            timer.Tick();
            Expect(timer, Stage.Cooling, 37);
            Check(timer.PhaseSecondsLeft == 29.6, "Cooling must reserve its final fifth.");
            now = 31599;
            timer.Tick();
            Expect(timer, Stage.Cooling, 8);
            now = 31600;
            timer.Tick();
            Expect(timer, Stage.Ready, 8);
            Check(timer.PhaseSecondsLeft == 7.4, "Get Ready must include fractional seconds.");
            now = 39000;
            timer.Tick();
            Expect(timer, Stage.Drop, 3);
            now = 42000;
            timer.Tick();
            Expect(timer, Stage.Dab, 7);
            now = 49000;
            timer.Pause();
            Expect(timer, Stage.Complete, 0);
            Check(!timer.Paused, "Pause after expiry must finish the session.");

            timer.Configure(1, 1, 1, 1);
            timer.Start();
            now += 2799;
            timer.Tick();
            Expect(timer, Stage.Cooling, 1);
            now++;
            timer.Tick();
            Expect(timer, Stage.Ready, 1);
            Check(timer.PhaseSecondsLeft == 0.2, "Shortest cooling must still give 200 ms of Get Ready.");
            now += 2200;
            timer.Tick();
            Expect(timer, Stage.Complete, 0);
        }

        private static void MissedFrames()
        {
            long now = 0;
            var timer = new TimerEngine(() => now);
            string events = "";
            timer.HeatEnded += () => events += "H";
            timer.TimerEnded += () => events += "T";
            timer.SessionEnded += () => events += "S";
            timer.Start();
            now += 94001;
            timer.Tick();
            Expect(timer, Stage.Drop, 7);
            Check(events == "T", "Late frame replayed a previous cue.");
            timer.Reset();
            timer.Start();
            now += 115000;
            timer.Tick();
            Expect(timer, Stage.Dab, 6);
            Check(events == "T", "Post-stage replayed stale cues.");
            timer.Reset();
            timer.Start();
            now += 600000;
            timer.Tick();
            timer.Tick();
            Expect(timer, Stage.Complete, 0);
            Check(events == "TS", "Expired session should only emit its end event.");
        }

        private static void PreviewTimeline()
        {
            long now = 100;
            var timer = new TimerEngine(() => now);
            timer.Configure(300, 1, 300, 20);
            string events = "";
            timer.HeatEnded += () => events += "H";
            timer.TimerEnded += () => events += "T";
            timer.SessionEnded += () =>
            {
                Check(timer.Preview, "Preview flag cleared before the completion handler.");
                events += "S";
            };
            timer.StartPreview();
            Action<int, Stage, int> advance = (delta, phase, remaining) =>
            {
                now += delta;
                timer.Tick();
                timer.Tick();
                Expect(timer, phase, remaining);
                Check(timer.Preview, "Preview exited too early.");
            };

            advance(999, Stage.Starting, 301);
            advance(1, Stage.Heat, 301);
            advance(1000, Stage.Heat, 151);
            Check(timer.PhaseProgress == 0.5, "Long phase did not scale smoothly.");
            advance(1000, Stage.Cooling, 1);
            advance(1000, Stage.Cooling, 1);
            Check(timer.PhaseSecondsLeft == 0.4 && timer.PhaseProgress == 0.5, "Short phase did not stretch.");
            timer.Pause();
            advance(60000, Stage.Cooling, 1);
            timer.Resume();
            advance(1000, Stage.Ready, 1);
            Check(timer.PhaseSecondsLeft == 0.2, "Preview did not preserve fractional Get Ready.");
            advance(1999, Stage.Ready, 1);
            advance(1, Stage.Drop, 300);
            advance(1000, Stage.Drop, 150);
            advance(1000, Stage.Dab, 20);
            advance(1000, Stage.Dab, 10);
            Check(timer.PhaseSecondsLeft == 10, "Preview must report scaled session seconds.");
            advance(601, Stage.Dab, 4);
            Check(timer.PhaseSecondsLeft == 3.99, "Preview lost fractional Dab time.");
            advance(398, Stage.Dab, 1);
            advance(1, Stage.Complete, 0);
            Check(events == "HTS", "Preview cues did not fire exactly once.");

            timer.StartPreview();
            advance(1000, Stage.Heat, 301);
            timer.Reset();
            Check(!timer.Preview, "Reset did not leave preview mode.");
            timer.StartPreview();
            advance(11000, Stage.Complete, 0);
            timer.Start();
            Check(!timer.Preview, "Normal restart kept preview mode.");
            now += 11000;
            timer.Tick();
            Expect(timer, Stage.Heat, 291);
        }
    }
}
