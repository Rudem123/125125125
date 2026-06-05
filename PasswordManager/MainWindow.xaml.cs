using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using ClosedXML.Excel;

namespace PasswordManager
{
    public partial class MainWindow : Window
    {
        private ObservableCollection<PasswordEntry> _allPasswords = new();
        private readonly string _dataFile = "passwords.json";
        private string _masterKey = string.Empty; // AES ключ (пусто = без шифрования)

        public MainWindow()
        {
            InitializeComponent();
            LoadPasswords();
            ApplyFilter();
            GeneratePassword();
        }

        // ═══════════ Мастер-пароль / Шифрование ═══════════

        private void ApplyMaster_Click(object sender, RoutedEventArgs e)
        {
            string pw = MasterPasswordBox.Password;
            if (string.IsNullOrEmpty(pw))
            {
                MessageBox.Show("Введите мастер-пароль.", "Внимание", MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }
            _masterKey = pw;
            MasterStatus.Text = "✅ Мастер-пароль задан, данные зашифрованы";
            MasterStatus.Foreground = System.Windows.Media.Brushes.Green;
            // Пересохраняем с новым ключом
            SaveData();
            MessageBox.Show("Мастер-пароль применён. Все записи теперь шифруются AES.", "Готово", MessageBoxButton.OK, MessageBoxImage.Information);
        }

        private string Encrypt(string plainText)
        {
            if (string.IsNullOrEmpty(_masterKey)) return plainText;
            byte[] key = SHA256.HashData(Encoding.UTF8.GetBytes(_masterKey));
            using var aes = Aes.Create();
            aes.Key = key;
            aes.GenerateIV();
            using var ms = new MemoryStream();
            ms.Write(aes.IV, 0, aes.IV.Length);
            using (var cs = new CryptoStream(ms, aes.CreateEncryptor(), CryptoStreamMode.Write))
            using (var sw = new StreamWriter(cs))
                sw.Write(plainText);
            return Convert.ToBase64String(ms.ToArray());
        }

        private string Decrypt(string cipherText)
        {
            if (string.IsNullOrEmpty(_masterKey)) return cipherText;
            try
            {
                byte[] full = Convert.FromBase64String(cipherText);
                byte[] key = SHA256.HashData(Encoding.UTF8.GetBytes(_masterKey));
                using var aes = Aes.Create();
                aes.Key = key;
                byte[] iv = full[..16];
                byte[] data = full[16..];
                aes.IV = iv;
                using var ms = new MemoryStream(data);
                using var cs = new CryptoStream(ms, aes.CreateDecryptor(), CryptoStreamMode.Read);
                using var sr = new StreamReader(cs);
                return sr.ReadToEnd();
            }
            catch { return "[ошибка расшифровки]"; }
        }

        private bool IsEncrypted(string s)
        {
            if (string.IsNullOrEmpty(s)) return false;
            s = s.Trim();
            return s.Length > 16 && s.Length % 4 == 0
                && System.Text.RegularExpressions.Regex.IsMatch(s, @"^[A-Za-z0-9+/]*={0,2}$");
        }

        // ═══════════ Генератор ═══════════

        private void LengthSlider_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
        {
            if (LengthText != null) LengthText.Text = $"Длина: {(int)e.NewValue}";
        }

        private void Generate_Click(object sender, RoutedEventArgs e) => GeneratePassword();

        private void GeneratePassword()
        {
            int length = (int)(LengthSlider?.Value ?? 12);
            bool useUpper   = ChkUppercase?.IsChecked ?? true;
            bool useLower   = ChkLowercase?.IsChecked ?? true;
            bool useNumbers = ChkNumbers?.IsChecked   ?? true;
            bool useSymbols = ChkSymbols?.IsChecked   ?? true;

            string upper = "ABCDEFGHIJKLMNOPQRSTUVWXYZ";
            string lower = "abcdefghijklmnopqrstuvwxyz";
            string numbers = "0123456789";
            string symbols = "!@#$%^&*()_+-=[]{}|;:,.<>?";

            var pool = new StringBuilder();
            if (useUpper)   pool.Append(upper);
            if (useLower)   pool.Append(lower);
            if (useNumbers) pool.Append(numbers);
            if (useSymbols) pool.Append(symbols);

            if (pool.Length == 0) { TxtGeneratedPassword.Text = "Выберите хотя бы одну опцию!"; return; }

            var rand = new Random();
            var sb = new StringBuilder();
            if (useUpper)   sb.Append(upper[rand.Next(upper.Length)]);
            if (useLower)   sb.Append(lower[rand.Next(lower.Length)]);
            if (useNumbers) sb.Append(numbers[rand.Next(numbers.Length)]);
            if (useSymbols) sb.Append(symbols[rand.Next(symbols.Length)]);

            string p = pool.ToString();
            while (sb.Length < length) sb.Append(p[rand.Next(p.Length)]);
            TxtGeneratedPassword.Text = new string(sb.ToString().OrderBy(_ => rand.Next()).ToArray());
        }

        private void CopyGenerated_Click(object sender, RoutedEventArgs e)
        {
            if (!string.IsNullOrEmpty(TxtGeneratedPassword.Text) && TxtGeneratedPassword.Text != "Выберите хотя бы одну опцию!")
            {
                Clipboard.SetText(TxtGeneratedPassword.Text);
                MessageBox.Show("Пароль скопирован в буфер.", "Готово", MessageBoxButton.OK, MessageBoxImage.Information);
            }
        }

        // ═══════════ Сохранение / Загрузка ═══════════

        private void SavePassword_Click(object sender, RoutedEventArgs e)
        {
            if (string.IsNullOrWhiteSpace(TxtSite.Text) || string.IsNullOrWhiteSpace(TxtPassword.Text))
            {
                MessageBox.Show("Заполните поля 'Сайт' и 'Пароль'.", "Ошибка", MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }
            var entry = new PasswordEntry
            {
                Site      = TxtSite.Text.Trim(),
                Username  = TxtUsername.Text.Trim(),
                Password  = TxtPassword.Text,
                AddedDate = DateTime.Now.ToString("dd.MM.yyyy HH:mm")
            };
            _allPasswords.Add(entry);
            SaveData();
            ApplyFilter();
            TxtSite.Clear(); TxtUsername.Clear(); TxtPassword.Clear();
        }

        private void AddToFavorite_Click(object sender, RoutedEventArgs e)
        {
            if (string.IsNullOrWhiteSpace(TxtSite.Text) || string.IsNullOrWhiteSpace(TxtPassword.Text))
            {
                MessageBox.Show("Заполните поля 'Сайт' и 'Пароль'.", "Ошибка", MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }
            var entry = new PasswordEntry
            {
                Site      = TxtSite.Text.Trim(),
                Username  = TxtUsername.Text.Trim(),
                Password  = TxtPassword.Text,
                IsFavorite = true,
                AddedDate = DateTime.Now.ToString("dd.MM.yyyy HH:mm")
            };
            _allPasswords.Add(entry);
            SaveData();
            ApplyFilter();
            TxtSite.Clear(); TxtUsername.Clear(); TxtPassword.Clear();
        }

        private void SaveData()
        {
            try
            {
                var toSave = _allPasswords.Select(p => new PasswordEntryJson
                {
                    Site       = p.Site,
                    Username   = p.Username,
                    Password   = Encrypt(p.Password),
                    IsFavorite = p.IsFavorite,
                    AddedDate  = p.AddedDate
                }).ToList();
                File.WriteAllText(_dataFile, JsonSerializer.Serialize(toSave, new JsonSerializerOptions { WriteIndented = true }));
            }
            catch (Exception ex) { MessageBox.Show($"Ошибка сохранения: {ex.Message}"); }
        }

        private void LoadPasswords()
        {
            try
            {
                if (!File.Exists(_dataFile)) return;
                var list = JsonSerializer.Deserialize<List<PasswordEntryJson>>(File.ReadAllText(_dataFile));
                if (list == null) return;
                _allPasswords.Clear();
                foreach (var j in list)
                {
                    string rawPassword = IsEncrypted(j.Password) && !string.IsNullOrEmpty(_masterKey)
                        ? Decrypt(j.Password) : j.Password;
                    _allPasswords.Add(new PasswordEntry
                    {
                        Site       = j.Site,
                        Username   = j.Username,
                        Password   = rawPassword,
                        IsFavorite = j.IsFavorite,
                        AddedDate  = j.AddedDate
                    });
                }
            }
            catch (Exception ex) { MessageBox.Show($"Ошибка загрузки: {ex.Message}"); }
        }

        // ═══════════ Поиск и фильтрация ═══════════

        private void TxtSearch_TextChanged(object sender, TextChangedEventArgs e) => ApplyFilter();
        private void Filter_Changed(object sender, RoutedEventArgs e) => ApplyFilter();

        private void ApplyFilter()
        {
            string q = TxtSearch?.Text?.ToLower() ?? "";
            bool favOnly = ChkFavOnly?.IsChecked == true;

            var filtered = _allPasswords.Where(p =>
                (string.IsNullOrEmpty(q) || p.Site.ToLower().Contains(q) || p.Username.ToLower().Contains(q)) &&
                (!favOnly || p.IsFavorite)
            ).ToList();

            PasswordsGrid.ItemsSource = filtered;
        }

        // ═══════════ Избранное ═══════════

        private void ToggleFavorite_Click(object sender, RoutedEventArgs e)
        {
            if (PasswordsGrid.SelectedItem is not PasswordEntry entry) return;
            ToggleEntryFavorite(entry);
        }

        // Клик по звёздочке прямо в строке таблицы
        private void FavStar_Click(object sender, RoutedEventArgs e)
        {
            if (sender is Button btn && btn.DataContext is PasswordEntry entry)
                ToggleEntryFavorite(entry);
        }

        private void ToggleEntryFavorite(PasswordEntry entry)
        {
            // entry — это уже объект из _allPasswords (тот же reference)
            entry.IsFavorite = !entry.IsFavorite;
            SaveData();
            ApplyFilter();

            // Обновляем текст кнопки внизу
            if (BtnToggleFav != null)
                BtnToggleFav.Content = entry.IsFavorite ? "★ Убрать из избранного" : "★ В избранное";
        }

        // ═══════════ Действия с таблицей ═══════════

        private void ShowPassword_Click(object sender, RoutedEventArgs e)
        {
            if (PasswordsGrid.SelectedItem is PasswordEntry entry)
                MessageBox.Show($"Пароль для {entry.Site}:\n\n{entry.Password}", "Показать пароль", MessageBoxButton.OK, MessageBoxImage.Information);
        }

        private void CopyLogin_Click(object sender, RoutedEventArgs e)
        {
            if (PasswordsGrid.SelectedItem is PasswordEntry entry && !string.IsNullOrEmpty(entry.Username))
                Clipboard.SetText(entry.Username);
        }

        private void CopySavedPassword_Click(object sender, RoutedEventArgs e)
        {
            if (PasswordsGrid.SelectedItem is PasswordEntry entry && !string.IsNullOrEmpty(entry.Password))
                Clipboard.SetText(entry.Password);
        }

        private void DeletePassword_Click(object sender, RoutedEventArgs e)
        {
            if (PasswordsGrid.SelectedItem is not PasswordEntry entry) return;
            if (MessageBox.Show($"Удалить запись для {entry.Site}?", "Подтверждение", MessageBoxButton.YesNo, MessageBoxImage.Question) == MessageBoxResult.Yes)
            {
                var real = _allPasswords.FirstOrDefault(p => p.Site == entry.Site && p.Username == entry.Username);
                if (real != null) _allPasswords.Remove(real);
                SaveData();
                ApplyFilter();
            }
        }

        // ═══════════ Экспорт в Excel ═══════════

        private void ExportExcel_Click(object sender, RoutedEventArgs e)
        {
            var dlg = new Microsoft.Win32.SaveFileDialog
            {
                Filter = "Excel файл (*.xlsx)|*.xlsx",
                FileName = $"Пароли_{DateTime.Now:dd-MM-yyyy}",
                Title = "Экспорт в Excel"
            };

            if (dlg.ShowDialog() != true) return;

            try
            {
                using var wb = new XLWorkbook();
                var ws = wb.Worksheets.Add("Пароли");

                // Шапка
                ws.Cell(1, 1).Value = "Сайт / Приложение";
                ws.Cell(1, 2).Value = "Логин / Email";
                ws.Cell(1, 3).Value = "Пароль";
                ws.Cell(1, 4).Value = "Избранное";
                ws.Cell(1, 5).Value = "Дата добавления";

                var header = ws.Range(1, 1, 1, 5);
                header.Style.Font.Bold = true;
                header.Style.Fill.BackgroundColor = XLColor.FromHtml("#0078D7");
                header.Style.Font.FontColor = XLColor.White;
                header.Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Center;

                // Данные
                var items = PasswordsGrid.ItemsSource as IEnumerable<PasswordEntry> ?? _allPasswords;
                int row = 2;
                foreach (var p in items)
                {
                    ws.Cell(row, 1).Value = p.Site;
                    ws.Cell(row, 2).Value = p.Username;
                    ws.Cell(row, 3).Value = p.Password; // экспортируем реальный пароль
                    ws.Cell(row, 4).Value = p.IsFavorite ? "★" : "";
                    ws.Cell(row, 5).Value = p.AddedDate;

                    if (row % 2 == 0)
                        ws.Range(row, 1, row, 5).Style.Fill.BackgroundColor = XLColor.FromHtml("#F0F4FF");
                    row++;
                }

                ws.Columns().AdjustToContents();
                ws.Range(1, 1, row - 1, 5).Style.Border.OutsideBorder = XLBorderStyleValues.Thin;
                ws.Range(1, 1, row - 1, 5).Style.Border.InsideBorder  = XLBorderStyleValues.Thin;

                wb.SaveAs(dlg.FileName);
                MessageBox.Show($"Экспорт успешен!\n{dlg.FileName}", "Готово", MessageBoxButton.OK, MessageBoxImage.Information);
            }
            catch (Exception ex) { MessageBox.Show($"Ошибка экспорта: {ex.Message}"); }
        }
    }

    // ───── Модели ─────

    public class PasswordEntry
    {
        public string Site      { get; set; } = string.Empty;
        public string Username  { get; set; } = string.Empty;
        public string Password  { get; set; } = string.Empty;
        public bool   IsFavorite { get; set; }
        public string AddedDate { get; set; } = string.Empty;

        public string PasswordDisplay => string.IsNullOrEmpty(Password) ? "" : new string('•', 8);
        public string FavIcon => IsFavorite ? "⭐" : "";
    }

    // JSON-хранилище (пароль хранится в зашифрованном виде)
    public class PasswordEntryJson
    {
        public string Site      { get; set; } = string.Empty;
        public string Username  { get; set; } = string.Empty;
        public string Password  { get; set; } = string.Empty;
        public bool   IsFavorite { get; set; }
        public string AddedDate { get; set; } = string.Empty;
    }
}