using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;

namespace Hangman_Ilhan
{
    public partial class MainWindow : Window
    {
        private const int MaxErrors = 6;

        private readonly Random _random = new Random();
        private readonly List<Button> _letterButtons = new List<Button>();
        private readonly List<Control> _bodyParts;

        private List<string> _words = new List<string>();
        private string _secretWord = "";
        private char[] _display = new char[0];   // mot masqué, ex : B A * A * A
        private int _errors;
        private bool _gameOver;

        public MainWindow()
        {
            InitializeComponent();

            // Ordre d'apparition des parties du pendu
            _bodyParts = new List<Control>
            {
                Head, Body, LeftArm, RightArm, LeftLeg, RightLeg
            };

            BuildKeyboard();
            LoadWords();
            NewGame();
        }

        // ---------- Initialisation ----------

        /// <summary>Crée les boutons A à Z.</summary>
        private void BuildKeyboard()
        {
            for (char c = 'A'; c <= 'Z'; c++)
            {
                var button = new Button
                {
                    Content = c.ToString(),
                    FontSize = 18,
                    FontWeight = FontWeight.SemiBold,
                    Height = 45,
                    Margin = new Thickness(3),
                    HorizontalAlignment = HorizontalAlignment.Stretch,
                    HorizontalContentAlignment = HorizontalAlignment.Center,
                    Focusable = false
                };
                button.Click += Letter_Click;
                _letterButtons.Add(button);
                KeyboardPanel.Children.Add(button);
            }
        }

        /// <summary>Lit words.txt (un mot par ligne) ; liste par défaut si absent.</summary>
        private void LoadWords()
        {
            string path = Path.Combine(AppContext.BaseDirectory, "mots.txt");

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
                Console.WriteLine("Cannot read words.txt: " + ex.Message);
            }

            if (_words.Count == 0)
            {
                Console.WriteLine("words.txt not found or empty. Using a default word list.");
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
        }

        private void UpdateDisplay()
        {
            WordText.Text = string.Join(" ", _display);
            TriesText.Text = "Tries left: " + (MaxErrors - _errors);
        }

        private void PlayLetter(char letter)
        {
            if (_gameOver) return;

            if (_secretWord.IndexOf(letter) >= 0)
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
            }

            UpdateDisplay();
            CheckEndOfGame();
        }

        private void CheckEndOfGame()
        {
            if (!_display.Contains('*'))
            {
                EndGame("You win!", Brushes.Green);
            }
            else if (_errors >= MaxErrors)
            {
                _display = _secretWord.ToCharArray();   // révèle le mot
                UpdateDisplay();
                EndGame("You lose!", Brushes.Red);
            }
        }

        private void EndGame(string message, IBrush color)
        {
            _gameOver = true;
            StatusText.Text = message;
            StatusText.Foreground = color;

            foreach (Button b in _letterButtons)
                b.IsEnabled = false;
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

        /// <summary>Bonus : jouer avec le clavier physique.</summary>
        private void Window_KeyDown(object? sender, KeyEventArgs e)
        {
            if (e.Key < Key.A || e.Key > Key.Z) return;

            char letter = (char)('A' + (e.Key - Key.A));
            Button button = _letterButtons.First(b => (string)b.Content! == letter.ToString());

            if (button.IsEnabled)
                Letter_Click(button, new RoutedEventArgs());
        }
    }
}