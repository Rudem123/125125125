using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Runtime.CompilerServices;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Windows.Input;
namespace PasswordManagerMaui;

public partial class MainPage : ContentPage
{
    private ObservableCollection<PasswordItem> _all = new();
    private ObservableCollection<PasswordItem> _displayed = new();
    private string _masterKey = string.Empty;
    private bool _isEncryptedDb = false;

    // Сохранённый выбор — читается до того как кнопки снимут выделение
    private List<PasswordItem> _lastSelected = [];
    private PasswordItem? _singleSelected;
    
    // Файл хранится в папке приложения (AppData), доступной для записи на всех ОС
    private static readonly string _dataFile =
        Path.Combine(FileSystem.AppDataDirectory, "passwords.json");

    private bool _passwordVisible = false;
    private bool _masterVisible = false;

    public MainPage()
    {
        InitializeComponent();
        PasswordsList.ItemsSource = _displayed;
        LoadPasswords();
        ApplyFilter();
        GeneratePassword();
        UpdateEncryptionStatus();
    }

    // ═══════════ Модель ═══════════

    public class PasswordItem : INotifyPropertyChanged
    {
        public string Site { get; set; } = string.Empty;
        public string Username { get; set; } = string.Empty;
        public string EncryptedPassword { get; set; } = string.Empty; // хранится в файле
        public string Password { get; set; } = string.Empty;          // в памяти (открытый)
        
        private bool _isFavorite;
        public bool IsFavorite 
        { 
            get => _isFavorite;
            set 
            {
                if (_isFavorite != value)
                {
                    _isFavorite = value;
                    OnPropertyChanged();
                    OnPropertyChanged(nameof(FavIcon));
                }
            }
        }
        
        public string AddedDate { get; set; } = string.Empty;
        public string FavIcon => IsFavorite ? "⭐" : "☆";

        public ICommand? ToggleFavCommand { get; set; }
        public ICommand? CopyPasswordCommand { get; set; }
        public ICommand? ShowPasswordCommand { get; set; }

        public event PropertyChangedEventHandler? PropertyChanged;
        protected void OnPropertyChanged([CallerMemberName] string propertyName = "")
        {
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
        }
    }

    // ═══════════ Глазик ═══════════

    private void EyeToggle_Click(object sender, EventArgs e)
    {
        _passwordVisible = !_passwordVisible;
        TxtPassword.IsPassword = !_passwordVisible;
        BtnEye.Text = _passwordVisible ? "🙈" : "👁";
    }

    private void MasterEyeToggle_Click(object sender, EventArgs e)
    {
        _masterVisible = !_masterVisible;
        MasterPwBox.IsPassword = !_masterVisible;
        BtnMasterEye.Text = _masterVisible ? "🙈" : "👁";
    }

    // ═══════════ Шифрование AES-256 ═══════════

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

    private string Decrypt(string cipherBase64)
    {
        if (string.IsNullOrEmpty(_masterKey)) return cipherBase64;
        try
        {
            byte[] full = Convert.FromBase64String(cipherBase64);
            byte[] key = SHA256.HashData(Encoding.UTF8.GetBytes(_masterKey));
            using var aes = Aes.Create();
            aes.Key = key;
            aes.IV = full[..16];
            using var ms = new MemoryStream(full[16..]);
            using var cs = new CryptoStream(ms, aes.CreateDecryptor(), CryptoStreamMode.Read);
            using var sr = new StreamReader(cs);
            return sr.ReadToEnd();
        }
        catch { return "[неверный мастер-пароль]"; }
    }

    private static bool LooksEncrypted(string s)
    {
        s = s.Trim();
        return s.Length > 20 && s.Length % 4 == 0
            && System.Text.RegularExpressions.Regex.IsMatch(s, @"^[A-Za-z0-9+/]*={0,2}$");
    }

    // ═══════════ Мастер-пароль ═══════════

    private void ApplyMaster_Click(object sender, EventArgs e)
    {
        string pw = MasterPwBox.Text?.Trim() ?? "";
        if (string.IsNullOrEmpty(pw))
        {
            DisplayAlert("Внимание", "Введите мастер-пароль.", "OK");
            return;
        }

        if (_isEncryptedDb && string.IsNullOrEmpty(_masterKey))
        {
            // Попытка разблокировки
            _masterKey = pw;
            LoadPasswords();
            
            if (_all.Count > 0 || !File.Exists(_dataFile)) 
            {
                ApplyFilter();
                UpdateEncryptionStatus();
                DisplayAlert("✅ Успех", "База паролей расшифрована и готова к работе.", "OK");
            }
            else
            {
                _masterKey = string.Empty; // Сброс, если пароль неверный
            }
        }
        else
        {
            // Включение шифрования или смена пароля
            _masterKey = pw;
            _isEncryptedDb = true;
            SaveData();
            UpdateEncryptionStatus();
            DisplayAlert("✅ Готово", "Шифрование включено. Пароли защищены.", "OK");
        }
    }

    private void ClearMaster_Click(object sender, EventArgs e)
    {
        _masterKey = string.Empty;
        _isEncryptedDb = false;
        MasterPwBox.Text = string.Empty;
        SaveData();
        UpdateEncryptionStatus();
        DisplayAlert("Шифрование отключено", "Мастер-пароль сброшен. Пароли сохраняются в открытом виде.", "OK");
    }

    private void UpdateEncryptionStatus()
    {
        if (_isEncryptedDb && string.IsNullOrEmpty(_masterKey))
        {
            MasterStatus.Text = "🔒 База заблокирована. Введите мастер-пароль для доступа.";
            MasterStatus.TextColor = Colors.Orange;
            if (BtnApplyMaster != null) BtnApplyMaster.Text = "🔓 Разблокировать";
            if (BtnClearMaster != null) BtnClearMaster.IsVisible = false;
        }
        else if (!string.IsNullOrEmpty(_masterKey))
        {
            MasterStatus.Text = "✅ Шифрование включено (AES-256) — данные защищены";
            MasterStatus.TextColor = Colors.Green;
            if (BtnApplyMaster != null) BtnApplyMaster.Text = "🔑 Обновить пароль";
            if (BtnClearMaster != null) BtnClearMaster.IsVisible = true;
        }
        else
        {
            MasterStatus.Text = "⚠ Шифрование выключено — пароли хранятся в открытом виде";
            MasterStatus.TextColor = Color.FromArgb("#DC3545");
            if (BtnApplyMaster != null) BtnApplyMaster.Text = "🔒 Включить шифрование";
            if (BtnClearMaster != null) BtnClearMaster.IsVisible = false;
        }
    }

    // ═══════════ Сохранение / Загрузка ═══════════

    private void SaveData()
    {
        try
        {
            var list = _all.Select(p => new
            {
                p.Site,
                p.Username,
                Password = string.IsNullOrEmpty(_masterKey) ? p.Password : Encrypt(p.Password),
                p.IsFavorite,
                p.AddedDate
            }).ToList();

            string json = JsonSerializer.Serialize(list, new JsonSerializerOptions { WriteIndented = true });
            File.WriteAllText(_dataFile, json, Encoding.UTF8);
        }
        catch (Exception ex)
        {
            DisplayAlert("Ошибка сохранения", ex.Message, "OK");
        }
    }

    private void LoadPasswords()
    {
        try
        {
            if (!File.Exists(_dataFile)) return;
            var list = JsonSerializer.Deserialize<List<JsonElement>>(File.ReadAllText(_dataFile));
            if (list == null || list.Count == 0) return;

            // Проверяем, зашифрован ли файл по первой записи
            string firstRaw = list[0].GetProperty("Password").GetString() ?? "";
            bool isEncrypted = LooksEncrypted(firstRaw);

            if (isEncrypted && string.IsNullOrEmpty(_masterKey))
            {
                _isEncryptedDb = true;
                UpdateEncryptionStatus();
                return; // База зашифрована, не грузим пароли, ждем ввода
            }

            _all.Clear();
            foreach (var j in list)
            {
                string raw = j.GetProperty("Password").GetString() ?? "";
                if (LooksEncrypted(raw) && !string.IsNullOrEmpty(_masterKey))
                {
                    raw = Decrypt(raw);
                    if (raw == "[неверный мастер-пароль]")
                    {
                        _all.Clear();
                        DisplayAlert("Ошибка", "Неверный мастер-пароль.", "OK");
                        return;
                    }
                }

                AddItem(new PasswordItem
                {
                    Site       = j.GetProperty("Site").GetString() ?? "",
                    Username   = j.GetProperty("Username").GetString() ?? "",
                    Password   = raw,
                    IsFavorite = j.GetProperty("IsFavorite").GetBoolean(),
                    AddedDate  = j.GetProperty("AddedDate").GetString() ?? ""
                });
            }
            
            _isEncryptedDb = !string.IsNullOrEmpty(_masterKey) || isEncrypted;
            UpdateEncryptionStatus();
        }
        catch (Exception ex)
        {
            DisplayAlert("Ошибка загрузки", ex.Message, "OK");
        }
    }

    private void AddItem(PasswordItem item)
    {
        item.ToggleFavCommand = new Command(() =>
        {
            item.IsFavorite = !item.IsFavorite;
            SaveData();
            if (ChkFavOnly?.IsChecked == true)
                ApplyFilter();
        });
        item.CopyPasswordCommand = new Command(async () =>
        {
            await Clipboard.SetTextAsync(item.Password);
            await DisplayAlert("Скопировано", $"Пароль для '{item.Site}' скопирован.", "OK");
        });
        item.ShowPasswordCommand = new Command(async () =>
        {
            await DisplayAlert($"Пароль — {item.Site}", item.Password, "Закрыть");
        });
        _all.Add(item);
    }

    // ═══════════ Поиск / Фильтр ═══════════

    private void SearchBar_TextChanged(object sender, TextChangedEventArgs e) => ApplyFilter();
    private void ChkFavOnly_CheckedChanged(object sender, CheckedChangedEventArgs e) => ApplyFilter();

    private void ApplyFilter()
    {
        string q = SearchBar?.Text?.ToLower() ?? "";
        bool favOnly = ChkFavOnly?.IsChecked == true;
        var filtered = _all
            .Where(p =>
                (string.IsNullOrEmpty(q) || p.Site.ToLower().Contains(q) || p.Username.ToLower().Contains(q)) &&
                (!favOnly || p.IsFavorite))
            .ToList();

        _displayed.Clear();
        foreach (var item in filtered)
            _displayed.Add(item);
    }

    // ═══════════ Выбор записей ═══════════

    private void PasswordsList_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        var current = PasswordsList.SelectedItems?.Cast<PasswordItem>().ToList() ?? [];

        // Ключевой момент: если выделение стало пустым из-за клика по кнопке —
        // НЕ затираем _lastSelected, чтобы кнопки действий могли его использовать
        if (current.Count > 0)
        {
            _lastSelected = current;
            _singleSelected = current.Count == 1 ? current[0] : null;
            SelectedLabel.Text = current.Count == 1
                ? $"{current[0].Site} — {current[0].Username}"
                : $"Выбрано: {current.Count} записей";
            ActionsFrame.IsVisible = true;
        }
        // Панель действий остаётся видимой пока _lastSelected не пуст
    }

    // ═══════════ Переключение избранного для выбранных ═══════════

    private void ToggleFav_Click(object sender, EventArgs e)
    {
        if (_lastSelected.Count == 0) return;

        foreach (var item in _lastSelected)
            item.IsFavorite = !item.IsFavorite;
            
        SaveData();
        
        // Принудительно очищаем выделение и скрываем панель
        PasswordsList.SelectedItems?.Clear();
        _lastSelected.Clear();
        ActionsFrame.IsVisible = false;
        
        // Перерисовываем список для обновления визуального статуса звездочек
        ApplyFilter();
    }

    // ═══════════ Сохранение новой записи ═══════════

    private void Save_Click(object sender, EventArgs e) => SaveEntry(false);
    private void SaveFav_Click(object sender, EventArgs e) => SaveEntry(true);

    private void SaveEntry(bool fav)
    {
        if (_isEncryptedDb && string.IsNullOrEmpty(_masterKey))
        {
            DisplayAlert("Ошибка", "База заблокирована. Сначала введите мастер-пароль.", "OK");
            return;
        }

        string site = TxtSite.Text?.Trim() ?? "";
        string user = TxtUsername.Text?.Trim() ?? "";
        string pass = TxtPassword.Text ?? "";

        if (string.IsNullOrWhiteSpace(site))
        {
            DisplayAlert("Ошибка", "Поле 'Сайт / Приложение' обязательно.", "OK");
            return;
        }
        if (string.IsNullOrWhiteSpace(pass))
        {
            DisplayAlert("Ошибка", "Поле 'Пароль' обязательно.", "OK");
            return;
        }

        AddItem(new PasswordItem
        {
            Site       = site,
            Username   = user,
            Password   = pass,
            IsFavorite = fav,
            AddedDate  = DateTime.Now.ToString("dd.MM.yyyy HH:mm")
        });

        SaveData();
        ApplyFilter();

        // Очистить поля
        TxtSite.Text = "";
        TxtUsername.Text = "";
        TxtPassword.Text = "";
        _passwordVisible = false;
        TxtPassword.IsPassword = true;
        BtnEye.Text = "👁";
    }

    // ═══════════ Действия с выбранными ═══════════

    private async void CopyLogin_Click(object sender, EventArgs e)
    {
        if (_singleSelected == null)
        {
            await DisplayAlert("Внимание", "Выберите одну запись для копирования логина.", "OK");
            return;
        }
        await Clipboard.SetTextAsync(_singleSelected.Username);
        await DisplayAlert("Скопировано", "Логин скопирован в буфер.", "OK");
    }

    private async void CopyPassword_Click(object sender, EventArgs e)
    {
        if (_singleSelected == null)
        {
            await DisplayAlert("Внимание", "Выберите одну запись для копирования пароля.", "OK");
            return;
        }
        await Clipboard.SetTextAsync(_singleSelected.Password);
        await DisplayAlert("Скопировано", "Пароль скопирован в буфер.", "OK");
    }

    private async void Delete_Click(object sender, EventArgs e)
    {
        if (_lastSelected.Count == 0) return;

        bool ok = await DisplayAlert("Удаление",
            $"Удалить {_lastSelected.Count} запис(ей)? Это нельзя отменить.", "Да", "Нет");
        if (!ok) return;

        foreach (var item in _lastSelected) _all.Remove(item);
        _lastSelected.Clear();
        SaveData();
        ActionsFrame.IsVisible = false;
        ApplyFilter();
    }

    // ═══════════ Генератор ═══════════

    private void LengthSlider_ValueChanged(object sender, ValueChangedEventArgs e)
    {
        if (LenLabel != null) LenLabel.Text = $"Длина: {(int)e.NewValue}";
    }

    private void Generate_Click(object sender, EventArgs e) => GeneratePassword();

    private void GeneratePassword()
    {
        int len = (int)(LengthSlider?.Value ?? 12);
        string upper = "ABCDEFGHIJKLMNOPQRSTUVWXYZ";
        string lower = "abcdefghijklmnopqrstuvwxyz";
        string nums  = "0123456789";
        string syms  = "!@#$%^&*()-_=+[]{}|;:,.<>?";

        var pool = new StringBuilder();
        var required = new StringBuilder();

        if (ChkUpper?.IsChecked == true) { pool.Append(upper); required.Append(upper[Random.Shared.Next(upper.Length)]); }
        if (ChkLower?.IsChecked == true) { pool.Append(lower); required.Append(lower[Random.Shared.Next(lower.Length)]); }
        if (ChkNums?.IsChecked  == true) { pool.Append(nums);  required.Append(nums[Random.Shared.Next(nums.Length)]); }
        if (ChkSym?.IsChecked   == true) { pool.Append(syms);  required.Append(syms[Random.Shared.Next(syms.Length)]); }

        if (pool.Length == 0) { GenPasswordLabel.Text = "Выберите хотя бы один набор символов"; return; }

        string p = pool.ToString();
        while (required.Length < len) required.Append(p[Random.Shared.Next(p.Length)]);
        GenPasswordLabel.Text = new string(required.ToString().OrderBy(_ => Random.Shared.Next()).ToArray());
    }

    private async void CopyGenerated_Click(object sender, EventArgs e)
    {
        if (string.IsNullOrEmpty(GenPasswordLabel.Text)) return;
        await Clipboard.SetTextAsync(GenPasswordLabel.Text);
        await DisplayAlert("Скопировано", "Пароль скопирован.", "OK");
    }

    private void UseGenerated_Click(object sender, EventArgs e)
    {
        TxtPassword.Text = GenPasswordLabel.Text;
    }

    // ═══════════ Экспорт в CSV (Документы) с выбором имени ═══════════

    private async void ExportCsv_Click(object sender, EventArgs e)
    {
        try
        {
            string defaultName = $"passwords_{DateTime.Now:dd-MM-yyyy}";
            string? fileName = await DisplayPromptAsync(
                "Экспорт в Excel (CSV)",
                "Введите имя файла:",
                initialValue: defaultName,
                maxLength: 100,
                keyboard: Keyboard.Text);

            if (string.IsNullOrWhiteSpace(fileName)) return;

            // Убрать недопустимые символы
            foreach (char c in Path.GetInvalidFileNameChars())
                fileName = fileName.Replace(c.ToString(), "_");

            // Сохраняем в папку Документы пользователя
            string docsFolder = Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments);
            string fullPath = Path.Combine(docsFolder, fileName.TrimEnd('.') + ".csv");

            var sb = new StringBuilder();
            // BOM для Excel — чтобы кириллица читалась правильно
            sb.AppendLine("Сайт;Логин;Пароль;Избранное;Дата");
            foreach (var item in _all)
            {
                // В экспорт пишем пароль в открытом виде (пользователь уже авторизован)
                string pw = item.Password.Replace("\"", "\"\"");
                sb.AppendLine($"\"{item.Site}\";\"{item.Username}\";\"{pw}\";\"{(item.IsFavorite ? "Да" : "Нет")}\";\"{item.AddedDate}\"");
            }

            File.WriteAllText(fullPath, sb.ToString(), new UTF8Encoding(encoderShouldEmitUTF8Identifier: true));

            await DisplayAlert("✅ Экспорт выполнен",
                $"Файл сохранён в папке «Документы»:\n{fullPath}", "OK");
        }
        catch (Exception ex)
        {
            await DisplayAlert("Ошибка", ex.Message, "OK");
        }
    }
}
