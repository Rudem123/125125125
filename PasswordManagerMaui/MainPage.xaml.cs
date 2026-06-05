using System.Collections.ObjectModel;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Windows.Input;

namespace PasswordManagerMaui;

public partial class MainPage : ContentPage
{
    private ObservableCollection<PasswordItem> _all = new();
    private string _masterKey = string.Empty;
    private readonly string _dataFile;
    private PasswordItem? _selected;

    public MainPage()
    {
        InitializeComponent();
        _dataFile = Path.Combine(FileSystem.AppDataDirectory, "passwords.json");
        LoadPasswords();
        ApplyFilter();
        GeneratePassword();
    }

    // ═══════════ Модель ═══════════

    public class PasswordItem
    {
        public string Site { get; set; } = string.Empty;
        public string Username { get; set; } = string.Empty;
        public string Password { get; set; } = string.Empty;
        public bool IsFavorite { get; set; }
        public string AddedDate { get; set; } = string.Empty;
        public string FavIcon => IsFavorite ? "⭐" : "☆";

        // Команды для кнопок внутри CollectionView
        public ICommand? ToggleFavCommand { get; set; }
        public ICommand? CopyPasswordCommand { get; set; }
    }

    // ═══════════ Шифрование AES ═══════════

    private void ApplyMaster_Click(object sender, EventArgs e)
    {
        string pw = MasterPwBox.Text?.Trim() ?? "";
        if (string.IsNullOrEmpty(pw)) { DisplayAlert("Внимание", "Введите мастер-пароль.", "OK"); return; }
        _masterKey = pw;
        MasterStatus.Text = "✅ Мастер-пароль задан, данные шифруются AES-256";
        MasterStatus.TextColor = Colors.Green;
        SaveData();
        DisplayAlert("Готово", "Мастер-пароль применён. Все записи зашифрованы.", "OK");
    }

    private string Encrypt(string text)
    {
        if (string.IsNullOrEmpty(_masterKey)) return text;
        byte[] key = SHA256.HashData(Encoding.UTF8.GetBytes(_masterKey));
        using var aes = Aes.Create();
        aes.Key = key;
        aes.GenerateIV();
        using var ms = new MemoryStream();
        ms.Write(aes.IV, 0, aes.IV.Length);
        using (var cs = new CryptoStream(ms, aes.CreateEncryptor(), CryptoStreamMode.Write))
        using (var sw = new StreamWriter(cs))
            sw.Write(text);
        return Convert.ToBase64String(ms.ToArray());
    }

    private string Decrypt(string cipher)
    {
        if (string.IsNullOrEmpty(_masterKey)) return cipher;
        try
        {
            byte[] full = Convert.FromBase64String(cipher);
            byte[] key = SHA256.HashData(Encoding.UTF8.GetBytes(_masterKey));
            using var aes = Aes.Create();
            aes.Key = key;
            aes.IV = full[..16];
            using var ms = new MemoryStream(full[16..]);
            using var cs = new CryptoStream(ms, aes.CreateDecryptor(), CryptoStreamMode.Read);
            using var sr = new StreamReader(cs);
            return sr.ReadToEnd();
        }
        catch { return "[ошибка расшифровки]"; }
    }

    private static bool IsBase64(string s)
    {
        s = s.Trim();
        return s.Length > 16 && s.Length % 4 == 0
            && System.Text.RegularExpressions.Regex.IsMatch(s, @"^[A-Za-z0-9+/]*={0,2}$");
    }

    // ═══════════ Сохранение / Загрузка ═══════════

    private void SaveData()
    {
        try
        {
            var list = _all.Select(p => new { p.Site, p.Username, Password = Encrypt(p.Password), p.IsFavorite, p.AddedDate }).ToList();
            File.WriteAllText(_dataFile, JsonSerializer.Serialize(list, new JsonSerializerOptions { WriteIndented = true }));
        }
        catch (Exception ex) { DisplayAlert("Ошибка", ex.Message, "OK"); }
    }

    private void LoadPasswords()
    {
        try
        {
            if (!File.Exists(_dataFile)) return;
            var list = JsonSerializer.Deserialize<List<JsonElement>>(File.ReadAllText(_dataFile));
            if (list == null) return;
            _all.Clear();
            foreach (var j in list)
            {
                string raw = j.GetProperty("Password").GetString() ?? "";
                if (IsBase64(raw) && !string.IsNullOrEmpty(_masterKey)) raw = Decrypt(raw);
                AddItem(new PasswordItem
                {
                    Site      = j.GetProperty("Site").GetString() ?? "",
                    Username  = j.GetProperty("Username").GetString() ?? "",
                    Password  = raw,
                    IsFavorite = j.GetProperty("IsFavorite").GetBoolean(),
                    AddedDate = j.GetProperty("AddedDate").GetString() ?? ""
                });
            }
        }
        catch { }
    }

    private void AddItem(PasswordItem item)
    {
        item.ToggleFavCommand = new Command(() =>
        {
            item.IsFavorite = !item.IsFavorite;
            SaveData();
            ApplyFilter();
        });
        item.CopyPasswordCommand = new Command(async () =>
        {
            await Clipboard.SetTextAsync(item.Password);
            await DisplayAlert("Скопировано", $"Пароль для {item.Site} скопирован.", "OK");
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
        var filtered = _all.Where(p =>
            (string.IsNullOrEmpty(q) || p.Site.ToLower().Contains(q) || p.Username.ToLower().Contains(q)) &&
            (!favOnly || p.IsFavorite)
        ).ToList();
        PasswordsList.ItemsSource = filtered;
    }

    // ═══════════ Выбор записи ═══════════

    private void PasswordsList_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        _selected = e.CurrentSelection.FirstOrDefault() as PasswordItem;
        if (_selected != null)
        {
            SelectedLabel.Text = $"{_selected.Site} — {_selected.Username}";
            ActionsFrame.IsVisible = true;
        }
        else
        {
            ActionsFrame.IsVisible = false;
        }
    }

    // ═══════════ Действия ═══════════

    private void Save_Click(object sender, EventArgs e) => SaveEntry(false);
    private void SaveFav_Click(object sender, EventArgs e) => SaveEntry(true);

    private void SaveEntry(bool fav)
    {
        if (string.IsNullOrWhiteSpace(TxtSite.Text) || string.IsNullOrWhiteSpace(TxtPassword.Text))
        {
            DisplayAlert("Ошибка", "Заполните поля 'Сайт' и 'Пароль'.", "OK");
            return;
        }
        AddItem(new PasswordItem
        {
            Site      = TxtSite.Text.Trim(),
            Username  = TxtUsername.Text?.Trim() ?? "",
            Password  = TxtPassword.Text,
            IsFavorite = fav,
            AddedDate = DateTime.Now.ToString("dd.MM.yyyy HH:mm")
        });
        SaveData();
        ApplyFilter();
        TxtSite.Text = TxtUsername.Text = TxtPassword.Text = "";
    }

    private async void CopyLogin_Click(object sender, EventArgs e)
    {
        if (_selected == null) return;
        await Clipboard.SetTextAsync(_selected.Username);
        await DisplayAlert("Скопировано", "Логин скопирован в буфер.", "OK");
    }

    private async void CopyPassword_Click(object sender, EventArgs e)
    {
        if (_selected == null) return;
        await Clipboard.SetTextAsync(_selected.Password);
        await DisplayAlert("Скопировано", "Пароль скопирован в буфер.", "OK");
    }

    private async void ShowPassword_Click(object sender, EventArgs e)
    {
        if (_selected == null) return;
        await DisplayAlert($"Пароль — {_selected.Site}", _selected.Password, "Закрыть");
    }

    private async void Delete_Click(object sender, EventArgs e)
    {
        if (_selected == null) return;
        bool confirm = await DisplayAlert("Удаление", $"Удалить запись для {_selected.Site}?", "Да", "Нет");
        if (!confirm) return;
        _all.Remove(_selected);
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

        if (pool.Length == 0) { GenPasswordLabel.Text = "Выберите хотя бы один набор"; return; }

        string p = pool.ToString();
        while (required.Length < len) required.Append(p[Random.Shared.Next(p.Length)]);
        GenPasswordLabel.Text = new string(required.ToString().OrderBy(_ => Random.Shared.Next()).ToArray());
    }

    private async void CopyGenerated_Click(object sender, EventArgs e)
    {
        if (!string.IsNullOrEmpty(GenPasswordLabel.Text))
        {
            await Clipboard.SetTextAsync(GenPasswordLabel.Text);
            await DisplayAlert("Скопировано", "Пароль скопирован.", "OK");
        }
    }

    private void UseGenerated_Click(object sender, EventArgs e)
    {
        TxtPassword.Text = GenPasswordLabel.Text;
    }

    // ═══════════ Экспорт в CSV ═══════════

    private async void ExportCsv_Click(object sender, EventArgs e)
    {
        try
        {
            var sb = new StringBuilder();
            sb.AppendLine("Сайт,Логин,Пароль,Избранное,Дата");
            foreach (var p in _all)
                sb.AppendLine($"\"{p.Site}\",\"{p.Username}\",\"{p.Password}\",\"{(p.IsFavorite ? "Да" : "Нет")}\",\"{p.AddedDate}\"");

            string path = Path.Combine(FileSystem.AppDataDirectory, $"passwords_export_{DateTime.Now:dd-MM-yyyy}.csv");
            File.WriteAllText(path, sb.ToString(), Encoding.UTF8);
            await DisplayAlert("Экспорт", $"Файл сохранён:\n{path}", "OK");
        }
        catch (Exception ex) { await DisplayAlert("Ошибка", ex.Message, "OK"); }
    }
}
