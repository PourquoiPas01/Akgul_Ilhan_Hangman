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
    /// <summary>Les événements sonores du jeu.</summary>
    public enum GameSound
    {
        Correct,
        Wrong,
        Win,
        Lose,
        Tick
    }

    /// <summary>
    /// Service audio simple :
    /// - Oof.mp3 pour chaque mauvaise lettre ;
    /// - song.mp3 (ou sons.mp3) en musique de fond.
    /// Aucun son n'est généré par le code.
    /// </summary>
    public sealed class AudioService : IDisposable
    {
        private static readonly AudioFormat Format = AudioFormat.DvdHq;

        private MiniAudioEngine _engine = null!;
        private AudioPlaybackDevice _device = null!;

        private SoundPlayer? _oof;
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
            InitializeEngineAndDevice();
            LoadSounds();
        }

        /// <summary>Joue Oof.mp3 pour une mauvaise lettre.</summary>
        public void Play(GameSound sound)
        {
            if (!_enabled || sound != GameSound.Wrong || _oof == null) return;

            _oof.Seek(0);
            _oof.Play();
        }

        public void Dispose()
        {
            _music?.Stop();
            _music?.Dispose();
            _music = null;

            _oof?.Stop();
            _oof?.Dispose();
            _oof = null;

            try { _device.Stop(); } catch { }
            _device.Dispose();
            _engine.Dispose();
        }

        // ---------- Fichiers du dossier sons ----------

        private void LoadSounds()
        {
            try
            {
                string folder = Path.Combine(AppContext.BaseDirectory, "sons");
                if (!Directory.Exists(folder)) return;

                // song.mp3 est le nom du fichier fourni ; sons.mp3 est aussi accepté.
                string? music = FindFile(folder, "song") ?? FindFile(folder, "sons");
                if (music != null)
                {
                    _music = CreatePlayer(music, 0.30f, true);
                    _device.MasterMixer.AddComponent(_music);
                    _music.Play();
                }

                string? oof = FindFile(folder, "oof");
                if (oof != null)
                {
                    _oof = CreatePlayer(oof, 0.9f, false);
                    _device.MasterMixer.AddComponent(_oof);
                }
            }
            catch (Exception ex)
            {
                _music?.Dispose();
                _music = null;

                _oof?.Dispose();
                _oof = null;

                Log("Cannot load sounds: " + ex.Message);
            }
        }

        private SoundPlayer CreatePlayer(string path, float volume, bool loop)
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

        /// <summary>
        /// Essaie chaque backend l'un après l'autre. Un backend qui échoue
        /// (PulseAudio non lancé, pas de carte ALSA...) est libéré proprement
        /// avant de passer au suivant. Si aucun ne marche, une exception claire
        /// est levée et le jeu continue sans son.
        /// </summary>
        private void InitializeEngineAndDevice()
        {
            var errors = new List<string>();

            foreach (MiniAudioBackend[] backends in BackendCandidates())
            {
                string label = string.Join("+", backends);
                MiniAudioEngine? engine = null;

                try
                {
                    engine = backends.Length == 0
                        ? new MiniAudioEngine()
                        : new MiniAudioEngine(backends);

                    engine.UpdateAudioDevicesInfo();

                    // null = périphérique par défaut choisi par le système.
                    AudioPlaybackDevice device = engine.InitializePlaybackDevice(null, Format);
                    device.Start();

                    _engine = engine;
                    _device = device;
                    Log("Audio backend: " + (label.Length == 0 ? "auto" : label));
                    return;
                }
                catch (Exception ex)
                {
                    errors.Add($"{(label.Length == 0 ? "auto" : label)}: {ex.Message}");

                    try { engine?.Dispose(); }
                    catch { /* moteur à moitié initialisé : on ignore */ }
                }
            }

            throw new InvalidOperationException(
                "Aucun périphérique audio utilisable (" + string.Join(" | ", errors) + "). " +
                "Vérifiez que PipeWire/PulseAudio tourne : " +
                "systemctl --user enable --now pipewire pipewire-pulse wireplumber");
        }

        private static IEnumerable<MiniAudioBackend[]> BackendCandidates()
        {
            if (OperatingSystem.IsLinux())
            {
                yield return new[] { MiniAudioBackend.PulseAudio };
                yield return new[] { MiniAudioBackend.Alsa };
            }

            // Dernier recours : sélection automatique de miniaudio.
            yield return Array.Empty<MiniAudioBackend>();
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
    }
}