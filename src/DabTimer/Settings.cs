using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Security;
using System.Text.RegularExpressions;

namespace DabTimer
{
    internal sealed class Settings
    {
        private const string FileName = "settings-v2.txt";

        public int Heat = 30, Cooling = 60, Drop = 10, Dab = 20, Volume = 30;
        public double Ready { get { return TimerEngine.ReadySeconds(Cooling); } }
        public bool AutoClose = false, Pinned = false, Muted = false;
        public bool RingGlow = true, DrawerOpen = false;
        public string ColorA = "#4EACFF", ColorB = "#62F2CB";
        public string HeatSound = "heat", FinishSound = "finish", CompleteSound = "complete";

        public static bool ValidColor(string value)
        {
            return value != null && Regex.IsMatch(value, @"\A#[0-9a-fA-F]{6}\z");
        }

        public static Settings Load(string root)
        {
            var result = new Settings();
            if (String.IsNullOrWhiteSpace(root)) return result;
            try
            {
                string path = Path.Combine(root, FileName);
                bool legacy = !File.Exists(path);
                if (legacy) path = Path.Combine(root, "settings.txt");
                if (!File.Exists(path)) return result;

                var values = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                using (var file = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete))
                using (var reader = new StreamReader(file))
                {
                    // Even the longest custom sound names fit comfortably within this limit.
                    if (file.Length > 16384) return result;
                    string line;
                    while ((line = reader.ReadLine()) != null)
                    {
                        int separator = line.IndexOf('=');
                        if (separator > 0)
                            values[line.Substring(0, separator).Trim()] = line.Substring(separator + 1).Trim();
                    }
                }

                // Read v1 only until the first successful v2 save. Leave it intact for rollback.
                string value;
                if (values.TryGetValue(legacy ? "gradientStart" : "colorA", out value) && ValidColor(value))
                    result.ColorA = value;
                if (values.TryGetValue(legacy ? "gradientEnd" : "colorB", out value) && ValidColor(value))
                    result.ColorB = value;
                result.Volume = ReadInt(values, legacy ? "soundVolume" : "volume", 0, 100, result.Volume);
                if (legacy) return result;

                result.Heat = ReadInt(values, "heat", 1, 300, result.Heat);
                // Early v2 stored Get Ready separately. Preserve the old total
                // once, then save just the inclusive cooling duration.
                if (values.ContainsKey("ready") && !values.ContainsKey("drop") && !values.ContainsKey("dab"))
                    result.Cooling = ReadInt(values, "cooling", 1, 300, 40) + ReadInt(values, "ready", 1, 300, 20);
                else
                    result.Cooling = ReadInt(values, "cooling", 1, 600, result.Cooling);
                result.Drop = ReadInt(values, "drop", 1, 300, result.Drop);
                result.Dab = ReadInt(values, "dab", 1, 300, result.Dab);
                bool flag;
                if (values.TryGetValue("drawerOpen", out value) && Boolean.TryParse(value, out flag)) result.DrawerOpen = flag;
                if (values.TryGetValue("ringGlow", out value) && Boolean.TryParse(value, out flag)) result.RingGlow = flag;
                if (values.TryGetValue("autoClose", out value) && Boolean.TryParse(value, out flag)) result.AutoClose = flag;
                if (values.TryGetValue("pinned", out value) && Boolean.TryParse(value, out flag)) result.Pinned = flag;
                if (values.TryGetValue("muted", out value) && Boolean.TryParse(value, out flag)) result.Muted = flag;
                if (values.TryGetValue("heatSound", out value) && SoundLibrary.ValidId(value)) result.HeatSound = value;
                if (values.TryGetValue("finishSound", out value) && SoundLibrary.ValidId(value)) result.FinishSound = value;
                if (values.TryGetValue("completeSound", out value) && SoundLibrary.ValidId(value)) result.CompleteSound = value;
            }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
            catch (SecurityException) { }
            catch (ArgumentException) { }
            catch (NotSupportedException) { }
            return result;
        }

        private static int ReadInt(Dictionary<string, string> values, string key, int min, int max, int fallback)
        {
            string text;
            int number;
            if (values.TryGetValue(key, out text) &&
                Int32.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out number) &&
                number >= min && number <= max) return number;
            return fallback;
        }

        public void Save(string root)
        {
            if (Heat < 1 || Heat > 300 || Cooling < 1 || Cooling > 600 || Drop < 1 || Drop > 300 || Dab < 1 || Dab > 300 ||
                Volume < 0 || Volume > 100 || !ValidColor(ColorA) || !ValidColor(ColorB) ||
                !SoundLibrary.ValidId(HeatSound) || !SoundLibrary.ValidId(FinishSound) || !SoundLibrary.ValidId(CompleteSound))
                throw new InvalidDataException("Check timer durations, colors, and sound selections before saving.");

            Directory.CreateDirectory(root);
            string path = Path.Combine(root, FileName);
            string temp = Path.Combine(root, Path.GetRandomFileName());
            var file = new FileStream(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None);
            try
            {
                using (file)
                using (var writer = new StreamWriter(file))
                {
                    writer.WriteLine("heat=" + Heat);
                    writer.WriteLine("cooling=" + Cooling);
                    writer.WriteLine("drop=" + Drop);
                    writer.WriteLine("dab=" + Dab);
                    writer.WriteLine("volume=" + Volume);
                    writer.WriteLine("autoClose=" + AutoClose);
                    writer.WriteLine("ringGlow=" + RingGlow);
                    writer.WriteLine("drawerOpen=" + DrawerOpen);
                    writer.WriteLine("pinned=" + Pinned);
                    writer.WriteLine("muted=" + Muted);
                    writer.WriteLine("colorA=" + ColorA);
                    writer.WriteLine("colorB=" + ColorB);
                    writer.WriteLine("heatSound=" + HeatSound);
                    writer.WriteLine("finishSound=" + FinishSound);
                    writer.WriteLine("completeSound=" + CompleteSound);
                    writer.Flush();
                    file.Flush(true);
                }
                if (File.Exists(path))
                {
                    // Keep the previous settings recoverable if replacement fails
                    // after moving the original. Remove the backup only on success.
                    string previous = temp + ".bak";
                    File.Replace(temp, path, previous);
                    File.Delete(previous);
                }
                else File.Move(temp, path);
                temp = null;
            }
            finally
            {
                if (temp != null) File.Delete(temp);
            }
        }
    }
}
