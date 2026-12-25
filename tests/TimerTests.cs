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
            Check(timer.Progress == 0.5 && timer.PhaseProgress == 0.375, "Incorrect fractional progress.");
            at(70999, Stage.Cooling, 21);
            at(71000, Stage.Ready, 20);
            at(90999, Stage.Ready, 1);
            at(91000, Stage.Drop, 10);
            Check(events == "HT" && timer.Progress == 1, "Countdown should end at zero.");
            at(100999, Stage.Drop, 1);
            at(101000, Stage.Dab, 20);
            at(111000, Stage.Dab, 10);
            Check(timer.Progress == 1 && timer.PhaseProgress == 0.5, "Incorrect post-stage progress.");
            at(120999, Stage.Dab, 1);
            at(121000, Stage.Complete, 0);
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
            long[] offsets = { 0, 1000, 31000, 71000, 91000, 101000 };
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
            timer.Configure(1, 300, 3);
            foreach (var invalid in new Action[] { () => timer.Configure(0, 2, 3),
                () => timer.Configure(1, 301, 3), () => timer.Configure(1, 2, -1) })
            {
                try { invalid(); }
                catch (ArgumentOutOfRangeException) { continue; }
                throw new Exception("Invalid duration accepted.");
            }
            timer.Start();
            Expect(timer, Stage.Starting, 304);
            bool rejected = false;
            try { timer.Configure(1, 1, 1); }
            catch (InvalidOperationException) { rejected = true; }
            Check(rejected, "Durations changed during a session.");
            now = 2000;
            timer.Tick();
            Expect(timer, Stage.Cooling, 303);
            now = 302000;
            timer.Tick();
            Expect(timer, Stage.Ready, 3);
            now = 305000;
            timer.Tick();
            Expect(timer, Stage.Drop, 10);
            now = 335000;
            timer.Pause();
            Expect(timer, Stage.Complete, 0);
            Check(!timer.Paused, "Pause after expiry must finish the session.");
            timer.Configure(1, 1, 1);
            Expect(timer, Stage.Idle, 3);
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
            timer.Configure(300, 1, 300);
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

            advance(999, Stage.Starting, 601);
            advance(1, Stage.Heat, 601);
            advance(1000, Stage.Heat, 451);
            Check(timer.PhaseProgress == 0.5, "Long phase did not scale smoothly.");
            advance(1000, Stage.Cooling, 301);
            advance(1000, Stage.Cooling, 301);
            Check(timer.Progress == 0.5 && timer.PhaseProgress == 0.5, "Short phase did not stretch.");
            timer.Pause();
            advance(60000, Stage.Cooling, 301);
            timer.Resume();
            advance(1000, Stage.Ready, 300);
            advance(1999, Stage.Ready, 1);
            advance(1, Stage.Drop, 10);
            advance(1000, Stage.Drop, 5);
            advance(1000, Stage.Dab, 20);
            advance(1999, Stage.Dab, 1);
            advance(1, Stage.Complete, 0);
            Check(events == "HTS", "Preview cues did not fire exactly once.");

            timer.StartPreview();
            advance(1000, Stage.Heat, 601);
            timer.Reset();
            Check(!timer.Preview, "Reset did not leave preview mode.");
            timer.StartPreview();
            advance(11000, Stage.Complete, 0);
            timer.Start();
            Check(!timer.Preview, "Normal restart kept preview mode.");
            now += 11000;
            timer.Tick();
            Expect(timer, Stage.Heat, 591);
        }
    }
}
