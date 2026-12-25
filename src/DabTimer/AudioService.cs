using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Security.Cryptography;
using System.Text.RegularExpressions;
using System.Windows.Media;
using System.Windows.Threading;

namespace DabTimer
{
    // A preview and an alert share one player. A newer cue always owns the output.
    internal sealed class AudioService : IDisposable
    {
        private readonly SoundLibrary sounds;
        private MediaPlayer player;
        private DispatcherTimer watchdog;
        private bool opening;
        private bool allowFallback;
        private bool disposed;
        private double level;

        public AudioService(string rootDirectory)
        {
            sounds = new SoundLibrary(rootDirectory);
        }

        public event Action<string> Error;
        public event Action Ended;
        public bool IsPlaying { get { return player != null; } }
        public string Import(string filePath) { return sounds.Import(filePath); }
        public string DisplayName(string id) { return SoundLibrary.DisplayName(id); }
        public string[] CustomSounds() { return sounds.CustomSounds(); }

        public void Play(string soundId, int volume)
        {
            if (disposed) return;
            Stop();
            SetVolume(volume);
            if (soundId == "off" || level == 0)
            {
                Finish();
                return;
            }

            Open(soundId, !SoundLibrary.BuiltIn(soundId));
        }

        private void Open(string id, bool fallback)
        {
            allowFallback = fallback;
            opening = true;
            try
            {
                var uri = new Uri(sounds.Resolve(id), UriKind.Absolute);
                player = new MediaPlayer { Volume = level };
                player.MediaOpened += OnOpened;
                player.MediaFailed += OnFailed;
                player.MediaEnded += OnEnded;
                watchdog = new DispatcherTimer { Interval = TimeSpan.FromSeconds(5) };
                watchdog.Tick += OnTimeout;
                watchdog.Start();
                player.Open(uri);
            }
            catch (Exception)
            {
                Failed();
            }
        }

        public void SetVolume(int volume)
        {
            level = Math.Max(0, Math.Min(100, volume)) / 100.0;
            if (player != null) player.Volume = level;
        }

        private void OnOpened(object sender, EventArgs e)
        {
            if (sender != player) return;
            try
            {
                if (player.HasAudio && !player.HasVideo)
                {
                    opening = false;
                    // Let MediaEnded signal completion, with a 30 s ceiling for lengthy files.
                    watchdog.Stop();
                    watchdog.Interval = TimeSpan.FromSeconds(30);
                    watchdog.Start();
                    player.Play();
                    return;
                }
            }
            catch (Exception)
            {
                // Unsupported codecs and unavailable devices share the fallback path.
            }
            Failed();
        }

        private void OnTimeout(object sender, EventArgs e)
        {
            if (sender != watchdog) return;
            if (opening) Failed();
            else Finish();
        }

        private void OnFailed(object sender, ExceptionEventArgs e)
        {
            if (sender == player) Failed();
        }

        private void OnEnded(object sender, EventArgs e)
        {
            if (sender == player) Finish();
        }

        private void Failed()
        {
            Stop();
            if (allowFallback)
            {
                if (Error != null) Error("Custom audio unavailable. Using Signal instead.");
                if (!disposed) Open("finish", false);
                return;
            }
            if (Error != null) Error("Audio unavailable. Check your Windows output device and media codecs.");
            Finish();
        }

        private void Finish()
        {
            Stop();
            if (Ended != null) Ended();
        }

        public void Stop()
        {
            if (watchdog != null)
            {
                watchdog.Stop();
                watchdog.Tick -= OnTimeout;
                watchdog = null;
            }
            if (player == null) return;
            var previous = player;
            player = null;
            previous.MediaOpened -= OnOpened;
            previous.MediaEnded -= OnEnded;
            previous.MediaFailed -= OnFailed;
            previous.Close();
        }

        public void Dispose()
        {
            disposed = true;
            Stop();
        }
    }

    // Persist only generated file names, never arbitrary paths from settings.
    internal sealed class SoundLibrary
    {
        private const int Limit = 16 * 1024 * 1024;
        private const string Prefix = "custom-";
        private static readonly Regex CustomId = new Regex(@"\Acustom-[\p{L}\p{N}\p{M} _().-]{1,80}\.(wav|mp3)\z");
        private readonly string folder;

        public SoundLibrary(string rootDirectory)
        {
            folder = Path.Combine(Path.GetFullPath(rootDirectory), "sounds-v2");
        }

        public static bool BuiltIn(string id)
        {
            return id == "heat" || id == "finish" || id == "complete";
        }

        public static bool ValidId(string id)
        {
            return id == "off" || BuiltIn(id) || (id != null && CustomId.IsMatch(id));
        }

        public static string DisplayName(string id)
        {
            switch (id)
            {
                case "heat": return "Ripple";
                case "finish": return "Signal";
                case "complete": return "Ember";
                case "off": return "Silent";
                default: return id != null && CustomId.IsMatch(id) ? id.Substring(Prefix.Length) : "Unavailable";
            }
        }

        public string[] CustomSounds()
        {
            var ids = new List<string>();
            try
            {
                if (Directory.Exists(folder))
                {
                    foreach (string file in Directory.GetFiles(folder, Prefix + "*"))
                    {
                        string id = Path.GetFileName(file);
                        if (CustomId.IsMatch(id)) ids.Add(id);
                    }
                }
            }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
            ids.Sort(StringComparer.CurrentCultureIgnoreCase);
            return ids.ToArray();
        }

        public string Import(string filePath)
        {
            if (String.IsNullOrWhiteSpace(filePath) || !File.Exists(filePath))
                throw new FileNotFoundException("Choose an available WAV or MP3 file.");
            string ext = Path.GetExtension(filePath).ToLowerInvariant();
            if (ext != ".wav" && ext != ".mp3")
                throw new InvalidDataException("Choose a WAV or MP3 file.");

            byte[] data;
            using (var source = File.OpenRead(filePath))
            {
                if (source.Length > Limit) throw new InvalidDataException("Choose a sound up to 16 MB.");
                data = new BinaryReader(source).ReadBytes((int)source.Length);
            }
            if (!(ext == ".wav" ? LooksLikeWave(data) : LooksLikeMp3(data)))
                throw new InvalidDataException("This file does not contain recognizable WAV or MP3 audio.");

            string stem = Regex.Replace(Path.GetFileNameWithoutExtension(filePath), @"[^\p{L}\p{N}\p{M} _().-]+", "_").Trim();
            if (stem.Length == 0) stem = "Sound";
            if (stem.Length > 64) stem = stem.Substring(0, 64);
            Directory.CreateDirectory(folder);
            string hash = Hash(data);
            // A revised file of the same name must not alter another alert's selection.
            for (int n = 1; n <= 999; n++)
            {
                string id = Prefix + stem + (n == 1 ? "" : " (" + n + ")") + ext;
                string path = Path.Combine(folder, id);
                if (File.Exists(path))
                {
                    if (Matches(path, data.Length, hash)) return id;
                    continue;
                }
                Save(path, data);
                return id;
            }
            throw new IOException("Choose a different file name for this sound.");
        }

        public string Resolve(string id)
        {
            if (!BuiltIn(id))
            {
                if (id == null || !CustomId.IsMatch(id)) throw new InvalidDataException("Invalid audio selection.");
                string path = Path.Combine(folder, id);
                if (!File.Exists(path)) throw new FileNotFoundException("Custom sound is missing.");
                return path;
            }

            // Distinct, content-addressed copies prevent an old release's cached alerts
            // from masking a new embedded sound. Rebuild damaged copies as well.
            try
            {
                var assembly = Assembly.GetExecutingAssembly();
                using (var source = assembly.GetManifestResourceStream("DabTimer." + id + ".wav"))
                {
                    if (source != null)
                    {
                        var data = new BinaryReader(source).ReadBytes((int)source.Length);
                        string hash = Hash(data);
                        string path = Path.Combine(folder, id + "-" + hash.Substring(0, 16) + ".wav");
                        Directory.CreateDirectory(folder);
                        if (!Matches(path, data.Length, hash)) Save(path, data);
                        return path;
                    }
                }
            }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }

            string sound = id == "heat" ? "ding.wav" : id == "finish" ? "chimes.wav" : "notify.wav";
            return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "Media", sound);
        }

        private static string Hash(byte[] bytes)
        {
            using (var algorithm = SHA256.Create())
                return BitConverter.ToString(algorithm.ComputeHash(bytes)).Replace("-", "");
        }

        private static bool Matches(string path, int length, string expected)
        {
            var file = new FileInfo(path);
            return file.Exists && file.Length == length && Hash(File.ReadAllBytes(path)) == expected;
        }

        private static void Save(string path, byte[] data)
        {
            string temp = Path.Combine(Path.GetDirectoryName(path), Path.GetRandomFileName());
            try
            {
                File.WriteAllBytes(temp, data);
                if (File.Exists(path)) File.Replace(temp, path, null);
                else File.Move(temp, path);
            }
            finally
            {
                if (File.Exists(temp)) File.Delete(temp);
            }
        }

        private static bool LooksLikeWave(byte[] data)
        {
            if (data.Length < 44 || BitConverter.ToUInt32(data, 0) != 0x46464952 || // RIFF
                BitConverter.ToUInt32(data, 8) != 0x45564157) return false;          // WAVE
            bool hasFormat = false;
            for (int offset = 12; offset <= data.Length - 8; )
            {
                uint type = BitConverter.ToUInt32(data, offset);
                uint size = BitConverter.ToUInt32(data, offset + 4);
                offset += 8;
                if (size > data.Length - offset) return false;
                if (type == 0x20746D66 && size >= 16) // fmt
                    hasFormat = BitConverter.ToUInt16(data, offset + 2) > 0 && BitConverter.ToUInt32(data, offset + 4) > 0;
                if (type == 0x61746164 && size > 0 && hasFormat) return true; // data
                offset += (int)(size + size % 2);
            }
            return false;
        }

        private static bool LooksLikeMp3(byte[] data)
        {
            // Skip ID3v2 metadata, then look for a Layer III frame header.
            // Actual codec support is checked by MediaOpened/MediaFailed.
            int offset = 0;
            if (data.Length >= 10 && data[0] == 'I' && data[1] == 'D' && data[2] == '3')
            {
                for (int i = 6; i < 10; ++i)
                {
                    if (data[i] >= 128) return false;
                    offset = (offset << 7) | data[i];
                }
                offset += 10;
            }
            int end = Math.Min(offset + 4096, data.Length - 24);
            for (int i = offset; i <= end; i++)
            {
                if (data[i] == 0xFF && (data[i + 1] & 0xE6) == 0xE2 &&
                    (data[i + 1] & 0x18) != 0x08 && (data[i + 2] & 0x0C) != 0x0C &&
                    (data[i + 2] & 0xF0) != 0xF0 && (data[i + 2] & 0xF0) != 0)
                    return true;
            }
            return false;
        }
    }
}
