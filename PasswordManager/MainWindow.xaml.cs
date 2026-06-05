using System;
using System.Collections.ObjectModel;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Windows;

namespace PasswordManager
{
    public partial class MainWindow : Window
    {
        private ObservableCollection<PasswordEntry> _passwords;
        private readonly string _dataFile = "passwords.json";

        public MainWindow()
        {
            InitializeComponent();
            _passwords = new ObservableCollection<PasswordEntry>();
            PasswordsGrid.ItemsSource = _passwords;
            LoadPasswords();
            GeneratePassword();
        }

        private void LengthSlider_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
        {
            if (LengthText != null)
            {
                LengthText.Text = $"Длина: {(int)e.NewValue}";
            }
        }

        private void Generate_Click(object sender, RoutedEventArgs e)
        {
            GeneratePassword();
        }

        private void GeneratePassword()
        {
            int length = (int)(LengthSlider?.Value ?? 12);
            bool useUpper = ChkUppercase?.IsChecked ?? true;
            bool useLower = ChkLowercase?.IsChecked ?? true;
            bool useNumbers = ChkNumbers?.IsChecked ?? true;
            bool useSymbols = ChkSymbols?.IsChecked ?? true;

            string upper = "ABCDEFGHIJKLMNOPQRSTUVWXYZ";
            string lower = "abcdefghijklmnopqrstuvwxyz";
            string numbers = "0123456789";
            string symbols = "!@#$%^&*()_+-=[]{}|;:,.<>?";

            StringBuilder charPool = new StringBuilder();
            if (useUpper) charPool.Append(upper);
            if (useLower) charPool.Append(lower);
            if (useNumbers) charPool.Append(numbers);
            if (useSymbols) charPool.Append(symbols);

            if (charPool.Length == 0)
            {
                TxtGeneratedPassword.Text = "Выберите хотя бы одну опцию!";
                return;
            }

            Random rand = new Random();
            StringBuilder password = new StringBuilder();

            // Гарантируем, что выбранные типы символов будут присутствовать
            if (useUpper) password.Append(upper[rand.Next(upper.Length)]);
            if (useLower) password.Append(lower[rand.Next(lower.Length)]);
            if (useNumbers) password.Append(numbers[rand.Next(numbers.Length)]);
            if (useSymbols) password.Append(symbols[rand.Next(symbols.Length)]);

            string pool = charPool.ToString();
            while (password.Length < length)
            {
                password.Append(pool[rand.Next(pool.Length)]);
            }

            // Перемешиваем результат
            string result = new string(password.ToString().OrderBy(x => rand.Next()).ToArray());
            
            if (TxtGeneratedPassword != null)
            {
                TxtGeneratedPassword.Text = result;
            }
        }

        private void CopyGenerated_Click(object sender, RoutedEventArgs e)
        {
            if (!string.IsNullOrEmpty(TxtGeneratedPassword.Text) && TxtGeneratedPassword.Text != "Выберите хотя бы одну опцию!")
            {
                Clipboard.SetText(TxtGeneratedPassword.Text);
                MessageBox.Show("Пароль скопирован в буфер обмена", "Успех", MessageBoxButton.OK, MessageBoxImage.Information);
            }
        }

        private void SavePassword_Click(object sender, RoutedEventArgs e)
        {
            if (string.IsNullOrWhiteSpace(TxtSite.Text) || string.IsNullOrWhiteSpace(TxtPassword.Text))
            {
                MessageBox.Show("Пожалуйста, заполните поля 'Сайт / Приложение' и 'Пароль'.", "Ошибка", MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }

            var entry = new PasswordEntry
            {
                Site = TxtSite.Text.Trim(),
                Username = TxtUsername.Text.Trim(),
                Password = TxtPassword.Text
            };

            _passwords.Add(entry);
            SaveData();

            TxtSite.Clear();
            TxtUsername.Clear();
            TxtPassword.Clear();
        }

        private void CopyLogin_Click(object sender, RoutedEventArgs e)
        {
            if (PasswordsGrid.SelectedItem is PasswordEntry entry && !string.IsNullOrEmpty(entry.Username))
            {
                Clipboard.SetText(entry.Username);
            }
        }

        private void CopySavedPassword_Click(object sender, RoutedEventArgs e)
        {
            if (PasswordsGrid.SelectedItem is PasswordEntry entry && !string.IsNullOrEmpty(entry.Password))
            {
                // В реальном приложении здесь должна быть расшифровка
                Clipboard.SetText(Encoding.UTF8.GetString(Convert.FromBase64String(entry.Password)));
            }
        }

        private void DeletePassword_Click(object sender, RoutedEventArgs e)
        {
            if (PasswordsGrid.SelectedItem is PasswordEntry entry)
            {
                if (MessageBox.Show($"Удалить запись для {entry.Site}?", "Подтверждение", MessageBoxButton.YesNo, MessageBoxImage.Question) == MessageBoxResult.Yes)
                {
                    _passwords.Remove(entry);
                    SaveData();
                }
            }
        }

        private void LoadPasswords()
        {
            try
            {
                if (File.Exists(_dataFile))
                {
                    string json = File.ReadAllText(_dataFile);
                    var loaded = JsonSerializer.Deserialize<ObservableCollection<PasswordEntry>>(json);
                    if (loaded != null)
                    {
                        _passwords.Clear();
                        foreach (var item in loaded)
                        {
                            _passwords.Add(item);
                        }
                    }
                }
            }
            catch (Exception ex)
            {
                MessageBox.Show($"Ошибка загрузки данных: {ex.Message}");
            }
        }

        private void SaveData()
        {
            try
            {
                // Простая защита (Base64) для демонстрации, в реальности нужно шифрование (AES)
                var listToSave = _passwords.Select(p => new PasswordEntry
                {
                    Site = p.Site,
                    Username = p.Username,
                    Password = IsBase64String(p.Password) ? p.Password : Convert.ToBase64String(Encoding.UTF8.GetBytes(p.Password))
                }).ToList();

                string json = JsonSerializer.Serialize(listToSave, new JsonSerializerOptions { WriteIndented = true });
                File.WriteAllText(_dataFile, json);
            }
            catch (Exception ex)
            {
                MessageBox.Show($"Ошибка сохранения данных: {ex.Message}");
            }
        }

        private bool IsBase64String(string s)
        {
            s = s.Trim();
            return (s.Length % 4 == 0) && System.Text.RegularExpressions.Regex.IsMatch(s, @"^[a-zA-Z0-9\+/]*={0,3}$", System.Text.RegularExpressions.RegexOptions.None);
        }
    }

    public class PasswordEntry
    {
        public string Site { get; set; } = string.Empty;
        public string Username { get; set; } = string.Empty;
        
        private string _password = string.Empty;
        public string Password
        {
            get 
            {
                // Для отображения в DataGrid показываем ****** если это Base64
                if (IsBase64String(_password)) return new string('*', 8);
                return _password; 
            }
            set { _password = value; }
        }

        private bool IsBase64String(string s)
        {
            s = s.Trim();
            return !string.IsNullOrEmpty(s) && (s.Length % 4 == 0) && System.Text.RegularExpressions.Regex.IsMatch(s, @"^[a-zA-Z0-9\+/]*={0,3}$", System.Text.RegularExpressions.RegexOptions.None);
        }
    }
}