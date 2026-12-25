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
                Check(initial.Heat == 30 && initial.Cooling == 60 && initial.Ready == 12 &&
                    initial.Drop == 10 && initial.Dab == 20 && initial.Volume == 30,
                    "Missing preferences should use default timing and volume.");
                Check(!initial.AutoClose && !initial.Pinned && !initial.Muted && !initial.DrawerOpen && initial.RingGlow,
                    "Unexpected default switches.");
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

                const string earlyV2 = "heat=43\ncooling=25\nready=12\nvolume=27\nringGlow=False\nmuted=True";
                File.WriteAllText(current, earlyV2);
                Settings combined = Settings.Load(root);
                Check(combined.Heat == 43 && combined.Cooling == 37 && combined.Ready == 7.4 &&
                    combined.Drop == 10 && combined.Dab == 20, "Legacy v2 countdown length changed.");
                Check(!combined.RingGlow && combined.Muted && combined.Volume == 27 && !combined.DrawerOpen,
                    "Legacy v2 migration changed unrelated preferences.");
                Check(File.ReadAllText(current) == earlyV2, "Loading rewrote legacy v2 settings.");
                combined.Save(root);
                Check(!File.ReadAllText(current).Contains("ready=") && Settings.Load(root).Cooling == 37,
                    "Get ready was added more than once.");
                File.WriteAllText(current, "cooling=300\nready=300");
                Check(Settings.Load(root).Cooling == 600, "Largest legacy v2 countdown was truncated.");

                var custom = new Settings
                {
                    Heat = 1, Cooling = 600, Drop = 300, Dab = 1, Volume = 0,
                    AutoClose = true, Pinned = true, Muted = true, DrawerOpen = true, RingGlow = false,
                    HeatSound = "off", FinishSound = "custom-My Sound (2).mp3", CompleteSound = "custom-Tone.wav"
                };
                custom.Save(root);
                Settings saved = Settings.Load(root);
                Check(saved.Heat == 1 && saved.Cooling == 600 && saved.Ready == 120 &&
                    saved.Drop == 300 && saved.Dab == 1 && saved.Volume == 0,
                    "Timing or volume did not round-trip.");
                Check(saved.AutoClose && saved.Pinned && saved.Muted && saved.DrawerOpen && !saved.RingGlow,
                    "Switches did not round-trip.");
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
                Check(recovered.Heat == 30 && recovered.Cooling == 60 && recovered.Ready == 12 &&
                    recovered.Volume == 30 && recovered.ColorA == initial.ColorA && !recovered.Muted,
                    "Invalid settings should fall back to defaults independently.");
                Check(recovered.ColorB == "#00ccff" && recovered.Pinned, "Lost usable settings.");
                Check(recovered.HeatSound == "heat" && recovered.FinishSound == "finish" &&
                    recovered.CompleteSound == "complete", "Unexpected audio paths accepted.");

                File.WriteAllText(current, "cooling=601\ndrop=0\ndab=301\ndrawerOpen=bad");
                Settings invalid = Settings.Load(root);
                Check(invalid.Cooling == 60 && invalid.Drop == 10 && invalid.Dab == 20 && !invalid.DrawerOpen,
                    "Invalid new settings should fall back to defaults.");
            }
            finally
            {
                if (Directory.Exists(root)) Directory.Delete(root, true);
            }
        }
    }
}
