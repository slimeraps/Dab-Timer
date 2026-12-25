using System;
using System.IO;

namespace DabTimer
{
    internal static class SettingsTests
    {
        private static void Check(bool condition, string message)
        {
            if (!condition) throw new InvalidOperationException(message);
        }

        public static void Run()
        {
            string root = Path.Combine(Path.GetTempPath(), "DabTimerSettings-" + Guid.NewGuid().ToString("N"));
            string legacy = Path.Combine(root, "settings.txt");
            string current = Path.Combine(root, "settings-v2.txt");
            try
            {
                Settings initial = Settings.Load(root);
                Check(initial.Heat == 30 && initial.Cooling == 40 && initial.Ready == 20 && initial.Volume == 30,
                    "Missing preferences should use default timing and volume.");
                Check(!initial.AutoClose && !initial.Pinned && !initial.Muted, "Unexpected default switches.");
                Check(initial.ColorA == "#4EACFF" && initial.ColorB == "#62F2CB", "Unexpected default colors.");
                Check(Settings.ValidColor("#aaBB12") && !Settings.ValidColor("#abc") && !Settings.ValidColor(null) &&
                    !Settings.ValidColor("#FFFFFFFF") && !Settings.ValidColor("00CC00") &&
                    !Settings.ValidColor("#FFFFFF\n") && !Settings.ValidColor("#FFFzz0"), "Invalid color handling.");

                Directory.CreateDirectory(root);
                const string oldText = "gradientStart=#112233\ngradientEnd=#AA9988\nsoundVolume=77\npinned=True";
                File.WriteAllText(legacy, oldText);
                Settings migrated = Settings.Load(root);
                Check(migrated.ColorA == "#112233" && migrated.ColorB == "#AA9988" && migrated.Volume == 77 &&
                    !migrated.Pinned, "Legacy migration should include only v1 settings.");
                migrated.Save(root);
                Check(File.ReadAllText(legacy) == oldText, "Migration changed the original file.");

                var custom = new Settings
                {
                    Heat = 1, Cooling = 300, Ready = 67, Volume = 0,
                    AutoClose = true, Pinned = true, Muted = true,
                    HeatSound = "off", FinishSound = "custom-My Sound (2).mp3", CompleteSound = "custom-Tone.wav"
                };
                custom.Save(root);
                Settings saved = Settings.Load(root);
                Check(saved.Heat == 1 && saved.Cooling == 300 && saved.Ready == 67 && saved.Volume == 0,
                    "Timing or volume did not round-trip.");
                Check(saved.AutoClose && saved.Pinned && saved.Muted, "Switches did not round-trip.");
                Check(saved.ColorA == custom.ColorA && saved.ColorB == custom.ColorB, "Legacy colors overrode v2.");
                Check(saved.HeatSound == custom.HeatSound && saved.FinishSound == custom.FinishSound &&
                    saved.CompleteSound == custom.CompleteSound, "Sound choices did not round-trip.");
                Check(File.ReadAllText(legacy) == oldText, "Saving changed the original file.");

                // Simulate a locked settings file. Reads should recover, and failed
                // replacement must propagate to the UI and preserve the old values.
                custom.Volume = 100;
                bool failed = false;
                using (File.Open(current, FileMode.Open, FileAccess.Read, FileShare.None))
                {
                    Check(Settings.Load(root).Volume == 30, "Locked preferences prevented startup.");
                    try { custom.Save(root); }
                    catch (IOException) { failed = true; }
                    catch (UnauthorizedAccessException) { failed = true; }
                }
                Check(failed && Settings.Load(root).Volume == 0, "Failed save lost the old settings.");
                Check(Directory.GetFiles(root).Length == 2, "Orphaned settings temp file.");

                File.WriteAllText(current, "heat=0\ncooling=301\nready=bad\nvolume=101\ncolorA=#zzzzzz\n" +
                    "colorB=#00ccff\nmuted=abc\npinned=true\nheatSound=../alert.wav\nfinishSound=C:\\alert.wav\n" +
                    "completeSound=https://example.org/file.mp3\nignored");
                Settings recovered = Settings.Load(root);
                Check(recovered.Heat == 30 && recovered.Cooling == 40 && recovered.Ready == 20 &&
                    recovered.Volume == 30 && recovered.ColorA == initial.ColorA && !recovered.Muted,
                    "Invalid settings should fall back to defaults independently.");
                Check(recovered.ColorB == "#00ccff" && recovered.Pinned, "Lost usable settings.");
                Check(recovered.HeatSound == "heat" && recovered.FinishSound == "finish" &&
                    recovered.CompleteSound == "complete", "Unexpected audio paths accepted.");
            }
            finally
            {
                File.Delete(current);
                File.Delete(legacy);
                if (Directory.Exists(root)) Directory.Delete(root);
            }
        }
    }
}
