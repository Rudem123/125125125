using System.Collections.ObjectModel;

namespace FileExplorerMaui;

public partial class MainPage : ContentPage
{
    private string _currentPath;
    private List<FileItem> _allItems = new();
    private FileItem? _selected;
    private FileItem? _clipboard; // для копирования
    private readonly List<string> _favorites = new();
    private readonly string _favsFile;

    public MainPage()
    {
        InitializeComponent();
        _favsFile = Path.Combine(FileSystem.AppDataDirectory, "favorites.txt");
        LoadFavorites();
#if WINDOWS
        _currentPath = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
#else
        _currentPath = FileSystem.AppDataDirectory;
#endif
        LoadDirectory(_currentPath);
    }

    // ═══════════ Загрузка каталога ═══════════

    private void LoadDirectory(string path)
    {
        try
        {
            _currentPath = path;
            PathLabel.Text = path;
            BtnUp.IsEnabled = Directory.GetParent(path) != null;

            var items = new List<FileItem>();

            // Папки
            try
            {
                foreach (var dir in Directory.GetDirectories(path))
                {
                    var di = new DirectoryInfo(dir);
                    items.Add(new FileItem
                    {
                        Name      = di.Name,
                        FullPath  = dir,
                        IsDir     = true,
                        Icon      = "📁",
                        Info      = "<папка>",
                        Date      = di.LastWriteTime.ToString("dd.MM.yy"),
                        FontAttr  = "Bold",
                        RowColor  = "White",
                        FavIcon   = _favorites.Contains(dir) ? "⭐" : ""
                    });
                }
            }
            catch { }

            // Файлы
            try
            {
                foreach (var file in Directory.GetFiles(path))
                {
                    var fi = new FileInfo(file);
                    items.Add(new FileItem
                    {
                        Name      = fi.Name,
                        FullPath  = file,
                        IsDir     = false,
                        Icon      = GetFileIcon(fi.Extension),
                        Info      = FormatSize(fi.Length),
                        Date      = fi.LastWriteTime.ToString("dd.MM.yy"),
                        FontAttr  = "None",
                        RowColor  = "#FAFAFA",
                        FavIcon   = _favorites.Contains(file) ? "⭐" : ""
                    });
                }
            }
            catch { }

            _allItems = items;
            ApplyFilter();
        }
        catch (UnauthorizedAccessException)
        {
            DisplayAlert("Доступ запрещён", "Нет прав на просмотр этой папки.", "OK");
            var parent = Directory.GetParent(_currentPath);
            if (parent != null) LoadDirectory(parent.FullName);
        }
        catch (Exception ex)
        {
            DisplayAlert("Ошибка", ex.Message, "OK");
        }
    }

    private void ApplyFilter()
    {
        string q = SearchBar?.Text?.ToLower() ?? "";
        var filtered = string.IsNullOrEmpty(q)
            ? _allItems
            : _allItems.Where(i => i.Name.ToLower().Contains(q)).ToList();
        FilesList.ItemsSource = filtered;
    }

    private void SearchBar_TextChanged(object sender, TextChangedEventArgs e) => ApplyFilter();

    // ═══════════ Навигация ═══════════

    private void BtnUp_Click(object sender, EventArgs e)
    {
        var parent = Directory.GetParent(_currentPath);
        if (parent != null) LoadDirectory(parent.FullName);
    }

    private void BtnHome_Click(object sender, EventArgs e)
    {
#if WINDOWS
        LoadDirectory(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile));
#else
        LoadDirectory(FileSystem.AppDataDirectory);
#endif
    }

    private void FilesList_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        _selected = e.CurrentSelection.FirstOrDefault() as FileItem;
        SelectedLabel.Text = _selected != null ? _selected.FullPath : "Ничего не выбрано";
    }

    // ═══════════ Действия ═══════════

    private async void BtnOpen_Click(object sender, EventArgs e)
    {
        if (_selected == null) return;
        if (_selected.IsDir)
        {
            LoadDirectory(_selected.FullPath);
        }
        else
        {
            // Просмотр текстовых файлов
            string[] textExts = { ".txt", ".log", ".cs", ".xml", ".json", ".md", ".ini", ".cfg" };
            if (textExts.Contains(Path.GetExtension(_selected.FullPath).ToLower()))
            {
                try
                {
                    string content = await File.ReadAllTextAsync(_selected.FullPath);
                    string preview = content.Length > 2000 ? content[..2000] + "\n\n[...обрезано...]" : content;
                    await DisplayAlert($"📄 {_selected.Name}", preview, "Закрыть");
                }
                catch (Exception ex) { await DisplayAlert("Ошибка", ex.Message, "OK"); }
            }
            else
            {
                await DisplayAlert("Файл", $"Тип файла: {Path.GetExtension(_selected.FullPath)}\nРазмер: {_selected.Info}", "OK");
            }
        }
    }

    private void BtnFav_Click(object sender, EventArgs e)
    {
        if (_selected == null) return;
        if (_favorites.Contains(_selected.FullPath))
            _favorites.Remove(_selected.FullPath);
        else
            _favorites.Add(_selected.FullPath);
        SaveFavorites();
        UpdateFavPanel();
        LoadDirectory(_currentPath);
    }

    private void BtnCopy_Click(object sender, EventArgs e)
    {
        if (_selected == null) return;
        _clipboard = _selected;
        DisplayAlert("Скопировано", $"'{_selected.Name}' помещён в буфер.\nПерейдите в нужную папку и вставьте.", "OK");
    }

    private async void BtnRename_Click(object sender, EventArgs e)
    {
        if (_selected == null) return;
        string newName = await DisplayPromptAsync("Переименование", "Новое имя:", initialValue: _selected.Name);
        if (string.IsNullOrWhiteSpace(newName) || newName == _selected.Name) return;
        try
        {
            string dest = Path.Combine(Path.GetDirectoryName(_selected.FullPath)!, newName);
            if (_selected.IsDir) Directory.Move(_selected.FullPath, dest);
            else File.Move(_selected.FullPath, dest);
            LoadDirectory(_currentPath);
        }
        catch (Exception ex) { await DisplayAlert("Ошибка", ex.Message, "OK"); }
    }

    private async void BtnDelete_Click(object sender, EventArgs e)
    {
        if (_selected == null) return;
        bool ok = await DisplayAlert("Удаление", $"Удалить '{_selected.Name}'? Это нельзя отменить.", "Да", "Нет");
        if (!ok) return;
        try
        {
            if (_selected.IsDir) Directory.Delete(_selected.FullPath, true);
            else File.Delete(_selected.FullPath);
            LoadDirectory(_currentPath);
        }
        catch (Exception ex) { await DisplayAlert("Ошибка", ex.Message, "OK"); }
    }

    private async void BtnNewFile_Click(object sender, EventArgs e)
    {
        string name = await DisplayPromptAsync("Новый файл", "Имя файла:", initialValue: "Новый файл.txt");
        if (string.IsNullOrWhiteSpace(name)) return;
        try { File.WriteAllText(Path.Combine(_currentPath, name), ""); LoadDirectory(_currentPath); }
        catch (Exception ex) { await DisplayAlert("Ошибка", ex.Message, "OK"); }
    }

    private async void BtnNewDir_Click(object sender, EventArgs e)
    {
        string name = await DisplayPromptAsync("Новая папка", "Имя папки:", initialValue: "Новая папка");
        if (string.IsNullOrWhiteSpace(name)) return;
        try { Directory.CreateDirectory(Path.Combine(_currentPath, name)); LoadDirectory(_currentPath); }
        catch (Exception ex) { await DisplayAlert("Ошибка", ex.Message, "OK"); }
    }

    private async void BtnCalcSize_Click(object sender, EventArgs e)
    {
        if (_selected == null || !_selected.IsDir) { await DisplayAlert("Внимание", "Выберите папку.", "OK"); return; }
        await DisplayAlert("Подождите", "Идёт подсчёт размера...", "OK");
        long size = await Task.Run(() => CalcDirSize(new DirectoryInfo(_selected.FullPath)));
        await DisplayAlert($"Размер папки", $"{_selected.Name}:\n{FormatSize(size)}", "OK");
    }

    // ═══════════ Избранное ═══════════

    private void LoadFavorites()
    {
        try
        {
            if (File.Exists(_favsFile))
                _favorites.AddRange(File.ReadAllLines(_favsFile).Where(l => !string.IsNullOrWhiteSpace(l)));
            UpdateFavPanel();
        }
        catch { }
    }

    private void SaveFavorites()
    {
        try { File.WriteAllLines(_favsFile, _favorites); }
        catch { }
    }

    private void UpdateFavPanel()
    {
        FavPanel.Children.Clear();
        if (_favorites.Count == 0) { FavScroll.IsVisible = false; return; }
        FavScroll.IsVisible = true;
        foreach (var fav in _favorites)
        {
            string label = Path.GetFileName(fav);
            if (string.IsNullOrEmpty(label)) label = fav;
            var btn = new Button
            {
                Text = $"⭐ {label}",
                BackgroundColor = Color.FromArgb("#FFF3CD"),
                TextColor = Color.FromArgb("#856404"),
                CornerRadius = 6,
                Padding = new Thickness(8, 4),
                FontSize = 12
            };
            string path = fav;
            btn.Clicked += (_, _) =>
            {
                if (Directory.Exists(path)) LoadDirectory(path);
                else DisplayAlert("Избранное", $"Путь не найден: {path}", "OK");
            };
            FavPanel.Children.Add(btn);
        }
    }

    // ═══════════ Утилиты ═══════════

    private static long CalcDirSize(DirectoryInfo d)
    {
        long size = 0;
        try
        {
            foreach (var f in d.GetFiles()) size += f.Length;
            foreach (var sub in d.GetDirectories()) size += CalcDirSize(sub);
        }
        catch { }
        return size;
    }

    private static string FormatSize(long bytes)
    {
        string[] s = { "Б", "КБ", "МБ", "ГБ" };
        if (bytes == 0) return "0 Б";
        int i = Math.Min(Convert.ToInt32(Math.Floor(Math.Log(Math.Abs(bytes), 1024))), s.Length - 1);
        return $"{Math.Round(bytes / Math.Pow(1024, i), 1)} {s[i]}";
    }

    private static string GetFileIcon(string ext) => ext.ToLower() switch
    {
        ".jpg" or ".jpeg" or ".png" or ".gif" or ".bmp" or ".webp" => "🖼️",
        ".mp4" or ".avi" or ".mov" or ".mkv" => "🎬",
        ".mp3" or ".wav" or ".ogg" => "🎵",
        ".pdf" => "📕",
        ".zip" or ".rar" or ".7z" => "🗜️",
        ".exe" or ".apk" => "⚙️",
        ".cs" or ".py" or ".js" or ".ts" or ".java" => "💻",
        ".txt" or ".md" or ".log" => "📝",
        ".json" or ".xml" or ".yaml" => "🔧",
        _ => "📄"
    };
}

public class FileItem
{
    public string Name      { get; set; } = string.Empty;
    public string FullPath  { get; set; } = string.Empty;
    public bool   IsDir     { get; set; }
    public string Icon      { get; set; } = "📄";
    public string Info      { get; set; } = string.Empty;
    public string Date      { get; set; } = string.Empty;
    public string FontAttr  { get; set; } = "None";
    public string RowColor  { get; set; } = "White";
    public string FavIcon   { get; set; } = string.Empty;
}
