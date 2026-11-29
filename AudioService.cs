using System;
using System.Collections.Generic;
using System.IO;
using SoundFlow.Abstracts;
using SoundFlow.Abstracts.Devices;
using SoundFlow.Backends.MiniAudio;
using SoundFlow.Backends.MiniAudio.Enums;
using SoundFlow.Components;
using SoundFlow.Providers;
using SoundFlow.Structs;

namespace Hangman_Ilhan
{
    /// <summary>Les différents effets sonores du jeu.</summary>
    public enum GameSound
    {
        Correct,
        Wrong,
        Win,
        Lose,
        Tick
    }

    /// <summary>
    /// Joue de petits effets sonores générés par le code : aucun fichier audio
    /// n'est nécessaire et cela fonctionne sur Windows, Linux et macOS.
    /// </summary>
    public sealed class AudioService : IDisposable
    {
        private const int SampleRate = 48000;
        private const int Channels = 2;

        // Format stéréo 32 bits flottants, le plus simple à générer.
        private static readonly AudioFormat Format = AudioFormat.DvdHq;

        private AudioEngine? _engine;
        private AudioPlaybackDevice? _device;
        private readonly Dictionary<GameSound, SoundPlayer> _players = new();
        private readonly object _sync = new();

        /// <summary>Permet de couper le son (case à cocher).</summary>
        public bool IsEnabled { get; set; } = true;

        /// <summary>Vrai si le moteur audio a pu démarrer.</summary>
        public bool IsAvailable { get; private set; }

        /// <summary>Initialise le moteur audio et prépare les sons.</summary>
        /// <exception cref="Exception">Si aucun périphérique audio n'est disponible.</exception>
        public AudioService()
        {
            MiniAudioEngine? engine = null;

            try
            {
                engine = CreateEngine();
                engine.UpdateAudioDevicesInfo();

                // Important : DeviceInfo est une struct. On utilise donc une boucle
                // pour pouvoir passer "null" (= périphérique par défaut du système)
                // quand aucun périphérique n'est marqué comme défaut.
                DeviceInfo? device = SelectDefaultDevice(engine);

                AudioPlaybackDevice deviceInstance = engine.InitializePlaybackDevice(device, Format);
                deviceInstance.Start();

                _engine = engine;
                _device = deviceInstance;

                foreach (GameSound sound in Enum.GetValues<GameSound>())
                {
                    var player = new SoundPlayer(
                        engine,
                        Format,
                        new RawDataProvider(BuildSound(sound), SampleRate))
                    {
                        Volume = 0.9f,
                        Pan = 0.5f
                    };

                    deviceInstance.MasterMixer.AddComponent(player);
                    _players[sound] = player;
                }

                IsAvailable = true;

                Log($"Audio ready. Backend={engine.ActiveBackend}, " +
                    $"device={(device?.Name ?? "system default")}");
            }
            catch
            {
                // Ne pas laisser le moteur à moitié initialisé derrière nous.
                engine?.Dispose();
                throw;
            }
        }

        /// <summary>Joue un effet sonore (sans bloquer l'interface).</summary>
        public void Play(GameSound sound)
        {
            if (!IsAvailable || !IsEnabled) return;
            if (!_players.TryGetValue(sound, out SoundPlayer? player)) return;

            lock (_sync)
            {
                player.Seek(0);   // revient au début si le son a déjà été joué
                player.Play();
            }
        }

        public void Dispose()
        {
            if (!IsAvailable) return;

            lock (_sync)
            {
                foreach (SoundPlayer player in _players.Values)
                    player.Dispose();

                _players.Clear();
                _device?.Stop();
                _device?.Dispose();
                _engine?.Dispose();

                _device = null;
                _engine = null;
                IsAvailable = false;
            }
        }

        // ---------- Moteur audio ----------

        /// <summary>
        /// Crée le moteur avec un ordre de backends adapté à l'OS.
        /// Sur Linux, PulseAudio/PipeWire est essayé en premier : c'est lui qui
        /// passe par le mixeur du bureau (et donc par les haut-parleurs).
        /// </summary>
        private static MiniAudioEngine CreateEngine()
        {
            try
            {
                if (OperatingSystem.IsLinux())
                {
                    return new MiniAudioEngine(new[]
                    {
                        MiniAudioBackend.PulseAudio,
                        MiniAudioBackend.Alsa,
                        MiniAudioBackend.Jack,
                        MiniAudioBackend.Oss
                    });
                }

                if (OperatingSystem.IsWindows())
                {
                    return new MiniAudioEngine(new[]
                    {
                        MiniAudioBackend.Wasapi,
                        MiniAudioBackend.DirectSound,
                        MiniAudioBackend.WinMm
                    });
                }

                if (OperatingSystem.IsMacOS())
                {
                    return new MiniAudioEngine(new[]
                    {
                        MiniAudioBackend.CoreAudio,
                        MiniAudioBackend.Jack
                    });
                }
            }
            catch (Exception ex)
            {
                Log("Preferred audio backend failed, using automatic selection: " + ex.Message);
            }

            return new MiniAudioEngine();
        }

        private static DeviceInfo? SelectDefaultDevice(AudioEngine engine)
        {
            foreach (DeviceInfo device in engine.PlaybackDevices)
            {
                if (device.IsDefault)
                    return device;
            }

            // null = laisse le système choisir le périphérique par défaut.
            return null;
        }

        /// <summary>Écrit un petit journal près de l'exécutable (utile en cas de souci de son).</summary>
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
                // Si le dossier est protégé, on ignore simplement.
            }

            Console.WriteLine(line);
        }

        // ---------- Génération des sons ----------

        private enum Waveform
        {
            Sine,
            Square,
            Triangle
        }

        private readonly record struct Note(double Frequency, double Seconds, double Volume = 0.45, Waveform Wave = Waveform.Sine);

        private static float[] BuildSound(GameSound sound)
        {
            return sound switch
            {
                // Deux notes montantes : bonne lettre.
                GameSound.Correct => BuildMelody(
                    new Note(880.00, 0.08),
                    new Note(1318.51, 0.10, 0.40)),

                // Buzz grave et désagréable : mauvaise lettre.
                GameSound.Wrong => BuildMelody(
                    new Note(160.00, 0.12, 0.32, Waveform.Square),
                    new Note(0, 0.02, 0),
                    new Note(120.00, 0.16, 0.32, Waveform.Square)),

                // Arpège montant : victoire.
                GameSound.Win => BuildMelody(
                    new Note(523.25, 0.12),
                    new Note(659.25, 0.12),
                    new Note(783.99, 0.12),
                    new Note(1046.50, 0.28)),

                // Gamme descendante : défaite / temps écoulé.
                GameSound.Lose => BuildMelody(
                    new Note(392.00, 0.16, 0.45, Waveform.Triangle),
                    new Note(329.63, 0.16, 0.45, Waveform.Triangle),
                    new Note(261.63, 0.16, 0.45, Waveform.Triangle),
                    new Note(196.00, 0.32, 0.45, Waveform.Triangle)),

                // Petit "tic" pour les dernières secondes.
                GameSound.Tick => BuildMelody(
                    new Note(1000.00, 0.05, 0.30)),

                _ => Array.Empty<float>()
            };
        }

        /// <summary>Construit un buffer stéréo à partir d'une suite de notes.</summary>
        private static float[] BuildMelody(params Note[] notes)
        {
            int totalSamples = 0;
            foreach (Note note in notes)
                totalSamples += Samples(note.Seconds);

            var buffer = new float[totalSamples * Channels];
            int position = 0;

            foreach (Note note in notes)
            {
                int count = Samples(note.Seconds);
                double phase = 0;

                for (int i = 0; i < count; i++)
                {
                    double value = 0;

                    if (note.Frequency > 0)
                    {
                        phase += 2 * Math.PI * note.Frequency / SampleRate;
                        value = note.Wave switch
                        {
                            Waveform.Square => Math.Sign(Math.Sin(phase)),
                            Waveform.Triangle => 2 / Math.PI * Math.Asin(Math.Sin(phase)),
                            _ => Math.Sin(phase)
                        };
                    }

                    float sample = (float)(value * note.Volume * Envelope(i, count));

                    for (int c = 0; c < Channels; c++)
                        buffer[(position + i) * Channels + c] = sample;
                }

                position += count;
            }

            return buffer;
        }

        private static int Samples(double seconds) => Math.Max(1, (int)(seconds * SampleRate));

        /// <summary>Petite enveloppe attaque/relâchement pour éviter les clics.</summary>
        private static double Envelope(int index, int count)
        {
            int attack = Math.Max(1, Math.Min(count / 4, (int)(0.004 * SampleRate)));
            int release = Math.Max(1, Math.Min(count / 2, (int)(0.02 * SampleRate)));

            if (index < attack)
                return (double)index / attack;

            if (index >= count - release)
                return (double)(count - index) / release;

            return 1.0;
        }
    }
}
