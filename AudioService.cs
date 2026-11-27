using System;
using System.Collections.Generic;
using System.Linq;
using SoundFlow.Abstracts;
using SoundFlow.Abstracts.Devices;
using SoundFlow.Backends.MiniAudio;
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

        private readonly AudioEngine _engine;
        private readonly AudioPlaybackDevice _device;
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
            _engine = new MiniAudioEngine();
            _engine.UpdateAudioDevicesInfo();

            // Périphérique par défaut (null = choix automatique par le système).
            DeviceInfo? device = _engine.PlaybackDevices.FirstOrDefault(d => d.IsDefault);

            _device = _engine.InitializePlaybackDevice(device, Format);
            _device.Start();
            IsAvailable = true;

            foreach (GameSound sound in Enum.GetValues<GameSound>())
            {
                var player = new SoundPlayer(_engine, Format, new RawDataProvider(BuildSound(sound), SampleRate))
                {
                    Volume = 0.6f,
                    Pan = 0.5f
                };

                _device.MasterMixer.AddComponent(player);
                _players[sound] = player;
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
                _device.Stop();
                _device.Dispose();
                _engine.Dispose();
                IsAvailable = false;
            }
        }

        // ---------- Génération des sons ----------

        private enum Waveform
        {
            Sine,
            Square,
            Triangle
        }

        private readonly record struct Note(double Frequency, double Seconds, double Volume = 0.35, Waveform Wave = Waveform.Sine);

        private static float[] BuildSound(GameSound sound)
        {
            return sound switch
            {
                // Deux notes montantes : bonne lettre.
                GameSound.Correct => BuildMelody(
                    new Note(880.00, 0.07, 0.30),
                    new Note(1318.51, 0.09, 0.25)),

                // Buzz grave et désagréable : mauvaise lettre.
                GameSound.Wrong => BuildMelody(
                    new Note(160.00, 0.12, 0.25, Waveform.Square),
                    new Note(0, 0.02, 0),
                    new Note(120.00, 0.16, 0.25, Waveform.Square)),

                // Arpège montant : victoire.
                GameSound.Win => BuildMelody(
                    new Note(523.25, 0.11, 0.32),
                    new Note(659.25, 0.11, 0.32),
                    new Note(783.99, 0.11, 0.32),
                    new Note(1046.50, 0.24, 0.32)),

                // Gamme descendante : défaite / temps écoulé.
                GameSound.Lose => BuildMelody(
                    new Note(392.00, 0.16, 0.30, Waveform.Triangle),
                    new Note(329.63, 0.16, 0.30, Waveform.Triangle),
                    new Note(261.63, 0.16, 0.30, Waveform.Triangle),
                    new Note(196.00, 0.32, 0.30, Waveform.Triangle)),

                // Petit "tic" pour les dernières secondes.
                GameSound.Tick => BuildMelody(
                    new Note(1000.00, 0.04, 0.20)),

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
