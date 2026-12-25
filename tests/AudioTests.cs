using System;
using System.IO;
using System.Linq;

namespace DabTimer
{
    // Deliberately silent. No audio device or access to user preferences required.
    internal static class AudioTests
    {
        public static void Run()
        {
            string temp = Path.GetFullPath(Path.GetTempPath());
            string root = Path.GetFullPath(Path.Combine(temp, "DabTimer-Audio-" + Guid.NewGuid().ToString("N")));
            Check(Path.GetDirectoryName(root) == temp.TrimEnd(Path.DirectorySeparatorChar), "temporary directory");
            Directory.CreateDirectory(root);
            try
            {
                var library = new SoundLibrary(root);
                string first = library.Resolve("heat");
                string second = library.Resolve("finish");
                string third = library.Resolve("complete");
                Check(first != second && second != third && first != third, "distinct cue paths");
                Check(File.Exists(first) && File.Exists(second) && File.Exists(third), "available built-ins");
                Check(new[] { first, second, third }.All(path => Path.GetDirectoryName(path) == Path.Combine(root, "sounds-v2")),
                    "all three cues must be embedded");
                Check(!File.ReadAllBytes(first).SequenceEqual(File.ReadAllBytes(second)) &&
                    !File.ReadAllBytes(second).SequenceEqual(File.ReadAllBytes(third)) &&
                    !File.ReadAllBytes(first).SequenceEqual(File.ReadAllBytes(third)), "distinct cue recordings");
                Check(SoundLibrary.ValidId("off") && SoundLibrary.ValidId("heat"), "built-in IDs");
                Check(!SoundLibrary.ValidId("custom-..\\outside.wav") && !SoundLibrary.ValidId(null), "invalid IDs");
                Check(!SoundLibrary.ValidId("custom-file.wav:stream.mp3"), "alternate data stream");
                Reject<InvalidDataException>(delegate { library.Resolve("..\\outside.wav"); });
                Reject<InvalidDataException>(delegate { library.Resolve("https://example.com/file.mp3"); });
                Reject<FileNotFoundException>(delegate { library.Resolve("custom-missing.wav"); });

                byte[] original = File.ReadAllBytes(first);
                if (Path.GetDirectoryName(first) == Path.Combine(root, "sounds-v2"))
                {
                    // Same size, different bytes. A length-only cache check would miss it.
                    File.WriteAllBytes(first, new byte[original.Length]);
                    Check(File.ReadAllBytes(library.Resolve("heat")).SequenceEqual(original), "repair cache");
                }

                using (var service = new AudioService(root))
                {
                    string sample = Path.Combine(root, "Bell #1.WAV");
                    File.Copy(first, sample);
                    string id = service.Import(sample);
                    Check(SoundLibrary.ValidId(id), "persistable import ID");
                    Check(service.Import(sample) == id, "repeat imports deduplicated");
                    Check(service.DisplayName(id) == "Bell _1.wav", "custom file label");
                    File.Copy(second, sample, true);
                    string revision = service.Import(sample);
                    Check(revision != id, "preserve both versions");
                    File.Delete(sample);
                    Check(File.ReadAllBytes(library.Resolve(id)).SequenceEqual(original), "copy survives source deletion");
                    Check(new SoundLibrary(root).CustomSounds().Length == 2, "picker survives relaunch");

                    Reject<FileNotFoundException>(delegate { service.Import(sample); });
                    File.WriteAllText(sample, "RIFF broken audio");
                    Reject<InvalidDataException>(delegate { service.Import(sample); });
                    File.WriteAllText(sample + ".mp3", "ID3 invalid metadata");
                    Reject<InvalidDataException>(delegate { service.Import(sample + ".mp3"); });
                    File.WriteAllText(sample + ".txt", "not audio");
                    Reject<InvalidDataException>(delegate { service.Import(sample + ".txt"); });
                    using (var stream = File.OpenWrite(sample)) stream.SetLength(16 * 1024 * 1024 + 1);
                    Reject<InvalidDataException>(delegate { service.Import(sample); });
                    Check(service.CustomSounds().Length == 2, "no invalid files in picker");

                    int ended = 0;
                    service.Ended += delegate { ended++; };
                    service.Play("off", 80);
                    service.Play("finish", 0);
                    service.Play("complete", -1);
                    service.Stop();
                    service.Stop();
                    Check(ended == 3 && !service.IsPlaying, "muted and disabled alerts finish once");
                }
            }
            finally
            {
                Directory.Delete(root, true);
            }
        }

        private static void Reject<T>(Action action) where T : Exception
        {
            try { action(); }
            catch (T) { return; }
            throw new Exception("Expected " + typeof(T).Name);
        }

        private static void Check(bool condition, string name)
        {
            if (!condition) throw new Exception("Audio: " + name);
        }
    }
}
