using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Threading;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;

namespace Hangman_Ilhan
{
    public partial class MainWindow : Window
    {
        private const int MaxErrors = 6;

        /// <summary>Durées (en secondes) associées aux entrées du ComboBox.</summary>
        private static readonly int[] DifficultySeconds = { 60, 30, 15 };

        private const int KeyboardColumns = 10;

        /// <summary>Disposition AZERTY (sans les touches accentuées ni la ponctuation).</summary>
        private static readonly string[] AzertyRows =
        {
            "AZERTYUIOP",
            "QSDFGHJKLM",
            "WXCVBN"
        };

        private readonly Random _random = new Random();
        private readonly List<Button> _letterButtons = new List<Button>();
        private readonly List<Control> _bodyParts;
        private readonly DispatcherTimer _timer;

        // Une image par état du pendu : 0 erreur, puis 1 à 6 erreurs.
        private readonly Bitmap?[] _hangmanImages = new Bitmap?[MaxErrors + 1];

        private Bitmap? _backgroundImage;
        private AudioService? _audio;
        private List<string> _words = new List<string>();
        private string _secretWord = "";
        private char[] _display = new char[0];   // mot masqué, ex : B A * A * A
        private int _errors;
        private int _secondsLeft;
        private bool _gameOver;
        private bool _timerStarted;
        private bool _useImages;
        private bool _suppressDifficultyChange;

        public MainWindow()
        {
            InitializeComponent();

            // Ordre d'apparition des parties du pendu
            _bodyParts = new List<Control>
            {
                Head, Body, LeftArm, RightArm, LeftLeg, RightLeg
            };

            // Chronomètre (1 tick = 1 seconde)
            _timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
            _timer.Tick += Timer_Tick;

            BuildKeyboard();
            LoadWords();
            LoadBackground();
            LoadHangmanImages();
            InitializeAudio();
            InitializeDifficulty();

            NewGame();
        }

        // ---------- Initialisation ----------

        /// <summary>Crée les boutons A à Z en disposition AZERTY.</summary>
        private void BuildKeyboard()
        {
            for (int row = 0; row < AzertyRows.Length; row++)
            {
                string letters = AzertyRows[row];
                int offset = (KeyboardColumns - letters.Length) / 2;

                for (int i = 0; i < letters.Length; i++)
                {
                    char c = letters[i];
                    var button = new Button
                    {
                        Content = c.ToString(),
                        FontSize = 18,
                        FontWeight = FontWeight.SemiBold,
                        Foreground = Brushes.Black,
                        Height = 45,
                        Margin = new Thickness(3),
                        HorizontalAlignment = HorizontalAlignment.Stretch,
                        HorizontalContentAlignment = HorizontalAlignment.Center,
                        Focusable = false
                    };

                    button.Click += Letter_Click;
                    Grid.SetRow(button, row);
                    Grid.SetColumn(button, offset + i);

                    _letterButtons.Add(button);
                    KeyboardPanel.Children.Add(button);
                }
            }
        }

        /// <summary>Lit words.txt (un mot par ligne) ; liste par défaut si absent.</summary>
        private void LoadWords()
        {
            string path = Path.Combine(AppContext.BaseDirectory, "mots/mots.txt");

            try
            {
                if (File.Exists(path))
                {
                    _words = File.ReadAllLines(path)
                                 .Select(NormalizeWord)
                                 .Where(w => w.Length > 0)
                                 .Distinct()
                                 .ToList();
                }
            }
            catch (IOException ex)
            {
                Console.WriteLine("Cannot read mots.txt: " + ex.Message);
            }

            if (_words.Count == 0)
            {
                Console.WriteLine("mots.txt not found or empty. Using a default word list.");
                _words = new List<string> { "BANANA", "COMPUTER", "KEYBOARD", "WINDOW", "PROGRAM" };
            }
        }

        /// <summary>Majuscules, sans accents, uniquement les lettres A-Z.</summary>
        private static string NormalizeWord(string word)
        {
            string decomposed = word.Trim().ToUpperInvariant().Normalize(NormalizationForm.FormD);
            var sb = new StringBuilder();

            foreach (char c in decomposed)
            {
                if (CharUnicodeInfo.GetUnicodeCategory(c) == UnicodeCategory.NonSpacingMark)
                    continue;               // supprime les accents
                if (c >= 'A' && c <= 'Z')
                    sb.Append(c);
            }
            return sb.ToString();
        }

        // ---------- Images du pendu ----------

        private static readonly string[] ImageExtensions = { ".png", ".jpg", ".jpeg", ".webp", ".bmp", ".gif" };

        /// <summary>
        /// Charge images/Background.jpg (ou .png, etc.) comme fond de la fenêtre.
        /// Si le fichier est absent, le fond reste celui du thème.
        /// </summary>
        private void LoadBackground()
        {
            try
            {
                string? folder = FindImagesFolder();
                if (folder == null) return;

                string? file = Directory.EnumerateFiles(folder)
                    .FirstOrDefault(path =>
                        Path.GetFileNameWithoutExtension(path)
                            .Equals("background", StringComparison.OrdinalIgnoreCase) &&
                        ImageExtensions.Contains(Path.GetExtension(path).ToLowerInvariant()));

                if (file == null) return;

                _backgroundImage = new Bitmap(file);

                Background = new ImageBrush
                {
                    Source = _backgroundImage,
                    Stretch = Stretch.UniformToFill,
                    Opacity = 0.85
                };

                Console.WriteLine($"Background loaded from '{file}'.");
            }
            catch (Exception ex)
            {
                Console.WriteLine("Cannot load background: " + ex.Message);
            }
        }

        /// <summary>
        /// Cherche un dossier "images" près de l'exécutable (ou dans le dossier courant)
        /// et charge les images pendu0 → pendu6.
        /// </summary>
        private void LoadHangmanImages()
        {
            try
            {
                string? folder = FindImagesFolder();
                if (folder == null) return;

                Dictionary<int, string> files = ScanStageImages(folder);

                bool anyLoaded = false;

                foreach (KeyValuePair<int, string> entry in files)
                {
                    try
                    {
                        _hangmanImages[entry.Key] = new Bitmap(entry.Value);
                        anyLoaded = true;
                    }
                    catch (Exception ex)
                    {
                        Console.WriteLine($"Cannot load hangman image '{entry.Value}': {ex.Message}");
                    }
                }

                if (!anyLoaded) return;

                // Mode images : on masque le dessin vectoriel.
                _useImages = true;
                HangmanCanvas.IsVisible = false;
                HangmanImage.IsVisible = true;

                Console.WriteLine($"Hangman images loaded from '{folder}'.");
            }
            catch (Exception ex)
            {
                _useImages = false;
                Console.WriteLine("Cannot load hangman images: " + ex.Message);
            }
        }

        /// <summary>Cherche le dossier images/ (majuscules/minuscules acceptées).</summary>
        private static string? FindImagesFolder()
        {
            string[] roots = { AppContext.BaseDirectory, Directory.GetCurrentDirectory() };
            string[] names = { "images", "Images" };

            foreach (string root in roots.Distinct())
            {
                foreach (string name in names)
                {
                    string path = Path.Combine(root, name);
                    if (Directory.Exists(path))
                        return path;
                }
            }

            return null;
        }

        /// <summary>
        /// Lit les fichiers du dossier et associe chaque image à un nombre d'erreurs.
        /// Noms acceptés : pendu0.png, pendu-0.png, pendu_0.png, hangman0.png, 0.png, etc.
        /// </summary>
        private static Dictionary<int, string> ScanStageImages(string folder)
        {
            var result = new Dictionary<int, string>();

            foreach (string file in Directory.EnumerateFiles(folder))
            {
                string extension = Path.GetExtension(file).ToLowerInvariant();
                int extensionRank = Array.IndexOf(ImageExtensions, extension);
                if (extensionRank < 0) continue;

                string stem = Path.GetFileNameWithoutExtension(file).Trim();

                // Récupère les chiffres à la fin du nom : "pendu_3" → 3
                string digits = new string(stem.Reverse().TakeWhile(char.IsDigit).Reverse().ToArray());
                if (digits.Length == 0) continue;
                if (!int.TryParse(digits, out int stage)) continue;
                if (stage < 0 || stage > MaxErrors) continue;

                if (!result.ContainsKey(stage) ||
                    ImageRank(file) < ImageRank(result[stage]))
                {
                    result[stage] = file;
                }
            }

            return result;

            static int ImageRank(string path) => Array.IndexOf(ImageExtensions, Path.GetExtension(path).ToLowerInvariant());
        }

        /// <summary>Affiche l'image correspondant au nombre d'erreurs actuel.</summary>
        private void UpdateHangmanImage()
        {
            if (!_useImages) return;

            int stage = Math.Clamp(_errors, 0, MaxErrors);
            HangmanImage.Source = GetImageForStage(stage);
        }

        /// <summary>
        /// Renvoie l'image de l'étape demandée. Si elle manque, réutilise l'image
        /// précédente (ou la plus proche disponible).
        /// </summary>
        private Bitmap? GetImageForStage(int stage)
        {
            for (int i = stage; i >= 0; i--)
            {
                if (_hangmanImages[i] != null)
                    return _hangmanImages[i];
            }

            for (int i = stage + 1; i <= MaxErrors; i++)
            {
                if (_hangmanImages[i] != null)
                    return _hangmanImages[i];
            }

            return null;
        }

        /// <summary>Prépare le moteur audio ; s'il échoue, le jeu reste jouable sans son.</summary>
        private void InitializeAudio()        {
            try
            {
                _audio = new AudioService();
            }
            catch (Exception ex)
            {
                _audio = null;
                AudioService.Log("Audio unavailable: " + ex);
                SoundToggle.IsChecked = false;
                SoundToggle.IsEnabled = false;
                ToolTip.SetTip(SoundToggle, "Audio indisponible — voir audio.log");
            }
        }

        /// <summary>Remplit la liste des difficultés.</summary>
        private void InitializeDifficulty()
        {
            _suppressDifficultyChange = true;

            DifficultyBox.ItemsSource = new[]
            {
                "Easy - 1 min",
                "Medium - 30 s",
                "Hard - 15 s"
            };

            DifficultyBox.SelectedIndex = 0;   // Easy par défaut
            _suppressDifficultyChange = false;
        }

        private int SelectedDifficultySeconds =>
            DifficultySeconds[Math.Clamp(DifficultyBox.SelectedIndex, 0, DifficultySeconds.Length - 1)];

        // ---------- Logique du jeu ----------

        private void NewGame()
        {
            _secretWord = _words[_random.Next(_words.Count)];
            _display = new string('*', _secretWord.Length).ToCharArray();
            _errors = 0;
            _gameOver = false;

            foreach (Control part in _bodyParts)
                part.IsVisible = false;

            foreach (Button b in _letterButtons)
                b.IsEnabled = true;

            StatusText.Text = "";
            UpdateDisplay();
            UpdateHangmanImage();

            // Le chronomètre est préparé mais ne démarre qu'à la première lettre.
            _timer.Stop();
            _timerStarted = false;
            _secondsLeft = SelectedDifficultySeconds;
            UpdateTimerText();
        }

        private void UpdateDisplay()
        {
            WordText.Text = string.Join(" ", _display);
            TriesText.Text = "Tries left: " + (MaxErrors - _errors);
        }

        private void UpdateTimerText()
        {
            TimerText.Text = string.Format("Time: {0}:{1:00}", _secondsLeft / 60, _secondsLeft % 60);
            TimerText.Classes.Set("low", _secondsLeft <= 10);
        }

        private void PlayLetter(char letter)
        {
            if (_gameOver) return;

            StartTimerIfNeeded();

            bool isGoodLetter = _secretWord.IndexOf(letter) >= 0;

            if (isGoodLetter)
            {
                // Bonne lettre : on la révèle partout où elle apparaît
                for (int i = 0; i < _secretWord.Length; i++)
                {
                    if (_secretWord[i] == letter)
                        _display[i] = letter;
                }
            }
            else
            {
                // Mauvaise lettre : on dessine une partie du corps
                _bodyParts[_errors].IsVisible = true;
                _errors++;

                UpdateHangmanImage();
            }

            UpdateDisplay();

            if (isGoodLetter)
            {
                if (!CheckEndOfGame())
                    _audio?.Play(GameSound.Correct);
            }
            else
            {
                // Oof.mp3 : joué à chaque mauvaise lettre, donc à chaque vie perdue.
                _audio?.Play(GameSound.Wrong);
                CheckEndOfGame();
            }
        }

        private bool CheckEndOfGame()
        {
            if (!_display.Contains('*'))
            {
                EndGame("You win!", Brushes.Green, GameSound.Win);
                return true;
            }

            if (_errors >= MaxErrors)
            {
                RevealWord();
                // Oof.mp3 a déjà été joué pour cette dernière vie perdue.
                EndGame($"You lose! The word was: {_secretWord}", Brushes.Red, null);
                return true;
            }

            return false;
        }

        /// <summary>Affiche le mot complet dans la zone du mot.</summary>
        private void RevealWord()
        {
            _display = _secretWord.ToCharArray();
            UpdateDisplay();
        }

        private void EndGame(string message, IBrush color, GameSound? sound)
        {
            _gameOver = true;
            _timerStarted = false;
            _timer.Stop();
            StatusText.Text = message;
            StatusText.Foreground = color;

            foreach (Button b in _letterButtons)
                b.IsEnabled = false;

            if (sound.HasValue)
                _audio?.Play(sound.Value);
        }

        // ---------- Chronomètre ----------

        /// <summary>Démarre le chrono au premier coup joué (une seule fois).</summary>
        private void StartTimerIfNeeded()
        {
            if (_timerStarted || _gameOver) return;

            _timerStarted = true;
            _timer.Start();
        }

        private void Timer_Tick(object? sender, EventArgs e)
        {
            if (_gameOver)
            {
                _timer.Stop();
                return;
            }

            _secondsLeft--;
            UpdateTimerText();

            // Petit "tic" pendant les 5 dernières secondes
            if (_secondsLeft is > 0 and <= 5)
                _audio?.Play(GameSound.Tick);

            if (_secondsLeft <= 0)
            {
                RevealWord();
                EndGame($"Time's up! The word was: {_secretWord}", Brushes.Red, GameSound.Lose);
            }
        }

        // ---------- Événements ----------

        private void Letter_Click(object? sender, RoutedEventArgs e)
        {
            var button = (Button)sender!;
            button.IsEnabled = false;                    // touche grisée une fois jouée
            PlayLetter(((string)button.Content!)[0]);
        }

        private void NewWord_Click(object? sender, RoutedEventArgs e)
        {
            NewGame();
        }

        private void Difficulty_SelectionChanged(object? sender, SelectionChangedEventArgs e)
        {
            if (_suppressDifficultyChange) return;

            // Changer de difficulté relance une partie avec la nouvelle durée
            NewGame();
        }

        private void SoundToggle_Click(object? sender, RoutedEventArgs e)
        {
            if (_audio == null) return;

            _audio.IsEnabled = SoundToggle.IsChecked == true;

            if (_audio.IsEnabled)
                _audio.Play(GameSound.Correct);
        }

        /// <summary>Bonus : jouer avec le clavier physique.</summary>
        private void Window_KeyDown(object? sender, KeyEventArgs e)
        {
            if (e.Key < Key.A || e.Key > Key.Z) return;

            char letter = (char)('A' + (e.Key - Key.A));
            Button button = _letterButtons.First(b => (string)b.Content! == letter.ToString());

            if (button.IsEnabled)
                Letter_Click(button, new RoutedEventArgs());
        }

        protected override void OnClosed(EventArgs e)
        {
            _timer.Stop();
            _audio?.Dispose();
            _audio = null;

            foreach (Bitmap? image in _hangmanImages)
                image?.Dispose();

            Background = null;
            _backgroundImage?.Dispose();
            _backgroundImage = null;

            base.OnClosed(e);
        }
    }
}
