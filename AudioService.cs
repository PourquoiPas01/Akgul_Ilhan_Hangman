using System;
using System.Collections.Generic;
using System.IO;
using SoundFlow.Abstracts.Devices;
using SoundFlow.Backends.MiniAudio;
using SoundFlow.Backends.MiniAudio.Enums;
using SoundFlow.Components;
using SoundFlow.Providers;
using SoundFlow.Structs;

namespace Hangman_Ilhan
{
    /// <summary>Les effets sonores du jeu.</summary>
    public enum GameSound
    {
        Correct,
        Wrong,
        Win,
        Lose,
        Tick
    }

    /// <summary>
    /// Version simple du service audio :
    /// - Oof.mp3 pour chaque mauvaise lettre ;
    /// - song.mp3 (ou sons.mp3) en musique de fond ;
    /// - petits sons générés pour les autres événements.
    /// </summary>
    public sealed class AudioService : IDisposable
    {
        private const int SampleRate = 48000;
        private static readonly AudioFormat Format = AudioFormat.DvdHq;

        private readonly MiniAudioEngine _engine;
        private readonly AudioPlaybackDevice _device;
        private readonly Dictionary<GameSound, SoundPlayer> _players = new();

        private SoundPlayer? _music;
        private bool _enabled = true;

        public bool IsEnabled
        {
            get => _enabled;
            set
            {
                _enabled = value;

                if (_music == null) return;
                if (value)
                    _music.Play();
                else
                    _music.Pause();
            }
        }

        public AudioService()
        {
            _engine = CreateEngine();
            _engine.UpdateAudioDevicesInfo();

            // null = périphérique par défaut choisi par le système.
            _device = _engine.InitializePlaybackDevice(null, Format);
            _device.Start();

            // Sons de secours générés par le code.
            foreach (GameSound sound in Enum.GetValues<GameSound>())
            {
                var player = new SoundPlayer(
                    _engine,
                    Format,
                    new RawDataProvider(CreateTone(sound), SampleRate))
                {
                    Volume = 0.9f
                };

                _device.MasterMixer.AddComponent(player);
                _players[sound] = player;
            }

            LoadCustomSounds();
        }

        /// <summary>Joue un effet sonore.</summary>
        public void Play(GameSound sound)
        {
            if (!_enabled) return;
            if (!_players.TryGetValue(sound, out SoundPlayer? player)) return;

            player.Seek(0);
            player.Play();
        }

        public void Dispose()
        {
            _music?.Stop();
            _music?.Dispose();
            _music = null;

            foreach (SoundPlayer player in _players.Values)
                player.Dispose();

            _players.Clear();

            _device.Stop();
            _device.Dispose();
            _engine.Dispose();
        }

        // ---------- Fichiers du dossier sons ----------

        private void LoadCustomSounds()
        {
            try
            {
                string folder = Path.Combine(AppContext.BaseDirectory, "sons");
                if (!Directory.Exists(folder)) return;

                // song.mp3 est le nom du fichier fourni ; sons.mp3 est aussi accepté.
                string? music = FindFile(folder, "song") ?? FindFile(folder, "sons");
                if (music != null)
                {
                    _music = CreateFilePlayer(music, 0.30f, true);
                    _device.MasterMixer.AddComponent(_music);
                    _music.Play();
                }

                // Oof.mp3 remplace le son "mauvaise lettre".
                string? oof = FindFile(folder, "oof");
                if (oof != null)
                    ReplacePlayer(GameSound.Wrong, oof);
            }
            catch (Exception ex)
            {
                _music?.Dispose();
                _music = null;
                Log("Cannot load custom sounds: " + ex.Message);
            }
        }

        private void ReplacePlayer(GameSound sound, string path)
        {
            var player = CreateFilePlayer(path, 0.9f, false);
            _device.MasterMixer.AddComponent(player);

            if (_players.Remove(sound, out SoundPlayer? oldPlayer))
            {
                _device.MasterMixer.RemoveComponent(oldPlayer);
                oldPlayer.Dispose();
            }

            _players[sound] = player;
        }

        private SoundPlayer CreateFilePlayer(string path, float volume, bool loop)
        {
            return new SoundPlayer(_engine, Format, new AssetDataProvider(_engine, path))
            {
                Volume = volume,
                IsLooping = loop
            };
        }

        private static string? FindFile(string folder, string name)
        {
            foreach (string file in Directory.EnumerateFiles(folder))
            {
                if (!Path.GetFileNameWithoutExtension(file)
                    .Equals(name, StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }

                string extension = Path.GetExtension(file).ToLowerInvariant();
                if (extension is ".mp3" or ".wav" or ".ogg" or ".flac" or ".m4a")
                    return file;
            }

            return null;
        }

        // ---------- Moteur audio ----------

        private static MiniAudioEngine CreateEngine()
        {
            // Sous Linux, PulseAudio/PipeWire passe par le mixeur du bureau.
            if (OperatingSystem.IsLinux())
            {
                return new MiniAudioEngine(new[]
                {
                    MiniAudioBackend.PulseAudio,
                    MiniAudioBackend.Alsa
                });
            }

            return new MiniAudioEngine();
        }

        public static void Log(string message)
        {
            string line = $"[{DateTime.Now:yyyy-MM-dd HH:mm:ss}] {message}";

            try
            {
                File.AppendAllText(
                    Path.Combine(AppContext.BaseDirectory, "audio.log"),
                    line + Environment.NewLine);
            }
            catch
            {
                // On ignore si le dossier est protégé.
            }

            Console.WriteLine(line);
        }

        // ---------- Petits sons générés ----------

        private static float[] CreateTone(GameSound sound)
        {
            double frequency = sound switch
            {
                GameSound.Correct => 880,
                GameSound.Wrong => 160,
                GameSound.Win => 1046,
                GameSound.Lose => 196,
                _ => 1000
            };

            double seconds = sound switch
            {
                GameSound.Correct => 0.15,
                GameSound.Wrong => 0.25,
                GameSound.Win => 0.40,
                GameSound.Lose => 0.50,
                _ => 0.05
            };

            int count = (int)(seconds * SampleRate);
            var buffer = new float[count * 2];

            for (int i = 0; i < count; i++)
            {
                // Petit fondu pour éviter les clics au début et à la fin.
                double fade = Math.Min(1, Math.Min(i, count - i) / (0.01 * SampleRate));
                float value = (float)(Math.Sin(2 * Math.PI * frequency * i / SampleRate) * 0.4 * fade);

                buffer[i * 2] = value;
                buffer[i * 2 + 1] = value;
            }

            return buffer;
        }
    }
}
