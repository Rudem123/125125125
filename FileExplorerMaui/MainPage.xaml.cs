namespace FileExplorerMaui;

public partial class MainPage : ContentPage
{
    // ═══════════ Состояние ═══════════
    private string _leftPath  = string.Empty;
    private string _rightPath = string.Empty;

    // Какая панель активна (true = левая)
    private bool _leftActive = true;
    private string ActivePath => _leftActive ? _leftPath : _rightPath;
    private string TargetPath => _leftActive ? _rightPath : _leftPath;

    private FileItem? _selected;
    private FileItem? _clipboard;
    private bool _clipboardIsCopy; // true=копировать, false=переместить

    private readonly List<string> _favorites = new();
    private readonly string _favsFile;

    public MainPage()
    {
        InitializeComponent();
        _favsFile = Path.Combine(FileSystem.AppDataDirectory, "favorites.txt");
        LoadFavorites();

        string home = GetHomeDir();
        LoadDir(home, isLeft: true);
        LoadDir(GetDocumentsDir(), isLeft: false);
    }

    private static string GetHomeDir()
    {
#if WINDOWS
        return Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
#else
        return FileSystem.AppDataDirectory;
#endif
    }

    private static string GetDocumentsDir()
    {
#if WINDOWS
        return Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments);
#else
        return FileSystem.AppDataDirectory;
#endif
    }

    // ═══════════ Загрузка директории ═══════════

    private void LoadDir(string path, bool isLeft)
    {
        try
        {
            var di = new DirectoryInfo(path);
            if (!di.Exists) return;

            if (isLeft) { _leftPath = di.FullName; LeftPathLabel.Text = di.FullName; }
            else        { _rightPath = di.FullName; RightPathLabel.Text = di.FullName; }

            var items = new List<FileItem>();

            // ".." — родительская папка
            if (di.Parent != null)
                items.Add(new FileItem { Name = "[..]", FullPath = di.Parent.FullName, IsDir = true, Icon = "⬆️", FontAttr = "Bold", RowBg = "#EEF4FF" });

            // Папки
            try
            {
                foreach (var d in di.GetDirectories())
                {
                    try
                    {
                        items.Add(new FileItem
                        {
                            Name    = d.Name,
                            FullPath = d.FullName,
                            IsDir   = true,
                            Icon    = "📁",
                            SizeStr = "<DIR>",
                            Date    = d.LastWriteTime.ToString("dd.MM.yy HH:mm"),
                            FontAttr = "Bold",
                            RowBg   = "#FFFDF5",
                            FavIcon = _favorites.Contains(d.FullName) ? "⭐" : ""
                        });
                    }
                    catch { }
                }
            }
            catch { }

            // Файлы
            try
            {
                foreach (var f in di.GetFiles())
                {
                    try
                    {
                        items.Add(new FileItem
                        {
                            Name    = f.Name,
                            FullPath = f.FullName,
                            IsDir   = false,
                            Icon    = GetIcon(f.Extension),
                            Size    = f.Length,
                            SizeStr = FormatSize(f.Length),
                            Date    = f.LastWriteTime.ToString("dd.MM.yy HH:mm"),
                            RowBg   = "White",
                            FavIcon = _favorites.Contains(f.FullName) ? "⭐" : ""
                        });
                    }
                    catch { }
                }
            }
            catch { }

            if (isLeft) LeftList.ItemsSource  = items;
            else        RightList.ItemsSource = items;
        }
        catch (UnauthorizedAccessException)
        {
            DisplayAlert("Доступ запрещён", "Нет прав на эту папку.", "OK");
            var parent = Directory.GetParent(path);
            if (parent != null) LoadDir(parent.FullName, isLeft);
        }
        catch (Exception ex) { DisplayAlert("Ошибка", ex.Message, "OK"); }
    }

    // ═══════════ Навигация ═══════════

    private void LeftUp_Click(object s, EventArgs e)
    {
        _leftActive = true;
        var p = Directory.GetParent(_leftPath);
        if (p != null) LoadDir(p.FullName, isLeft: true);
    }

    private void RightUp_Click(object s, EventArgs e)
    {
        _leftActive = false;
        var p = Directory.GetParent(_rightPath);
        if (p != null) LoadDir(p.FullName, isLeft: false);
    }

    private void LeftRoot_Click(object s, EventArgs e)
    {
        _leftActive = true;
        LoadDir(Path.GetPathRoot(_leftPath) ?? GetHomeDir(), isLeft: true);
    }

    private void RightRoot_Click(object s, EventArgs e)
    {
        _leftActive = false;
        LoadDir(Path.GetPathRoot(_rightPath) ?? GetHomeDir(), isLeft: false);
    }

    private void LeftHome_Click(object s, EventArgs e)  { _leftActive = true;  LoadDir(GetHomeDir(), isLeft: true); }
    private void RightHome_Click(object s, EventArgs e) { _leftActive = false; LoadDir(GetHomeDir(), isLeft: false); }

    // ═══════════ Выбор элементов ═══════════

    private void LeftList_SelectionChanged(object s, SelectionChangedEventArgs e)
    {
        _leftActive = true;
        _selected = e.CurrentSelection.FirstOrDefault() as FileItem;
        UpdateStatus();
    }

    private void RightList_SelectionChanged(object s, SelectionChangedEventArgs e)
    {
        _leftActive = false;
        _selected = e.CurrentSelection.FirstOrDefault() as FileItem;
        UpdateStatus();
    }

    private void UpdateStatus()
    {
        if (_selected == null) { StatusLabel.Text = $"Левая: {_leftPath}  |  Правая: {_rightPath}"; return; }
        StatusLabel.Text = $"{'(' + (_leftActive ? "Лев" : "Пр") + ')'} {_selected.FullPath}   {_selected.SizeStr}";
    }

    // ═══════════ Кнопки действий ═══════════

    private async void BtnView_Click(object s, EventArgs e)
    {
        if (_selected == null)
        {
            await DisplayAlert("F3 Просмотр", "Сначала выберите файл в одной из панелей.", "OK");
            return;
        }

        // Для папки — войти
        if (_selected.IsDir) { LoadDir(_selected.FullPath, _leftActive); return; }

        string[] textExts = { ".txt", ".log", ".cs", ".xml", ".json", ".md",
                               ".ini", ".cfg", ".yaml", ".yml", ".xaml", ".html",
                               ".css", ".js", ".ts", ".py", ".bat", ".cmd" };

        if (textExts.Contains(Path.GetExtension(_selected.FullPath).ToLower()))
        {
            try
            {
                long fileSize = new FileInfo(_selected.FullPath).Length;
                if (fileSize > 5 * 1024 * 1024)
                {
                    await DisplayAlert("Файл слишком большой", $"Размер {FormatSize(fileSize)} — открытие недоступно.", "OK");
                    return;
                }
                string content = await File.ReadAllTextAsync(_selected.FullPath);
                string preview = content.Length > 3000 ? content[..3000] + "\n\n[...обрезано, файл {FormatSize(fileSize)}...]" : content;
                await DisplayAlert($"📄 {_selected.Name}  ({_selected.SizeStr})", preview, "Закрыть");
            }
            catch (Exception ex) { await DisplayAlert("Ошибка чтения", ex.Message, "OK"); }
        }
        else
        {
            await DisplayAlert($"📄 {_selected.Name}",
                $"Тип файла: {Path.GetExtension(_selected.FullPath)}\nРазмер: {_selected.SizeStr}\nДата изменения: {_selected.Date}\nПуть: {_selected.FullPath}",
                "OK");
        }
    }

    private async void BtnRename_Click(object s, EventArgs e)
    {
        if (_selected == null || _selected.Name == "[..]") return;
        string cur = _selected.IsDir ? new DirectoryInfo(_selected.FullPath).Name : Path.GetFileName(_selected.FullPath);
        string? newName = await DisplayPromptAsync("Переименование", "Новое имя:", initialValue: cur);
        if (string.IsNullOrWhiteSpace(newName) || newName == cur) return;
        try
        {
            string dest = Path.Combine(Path.GetDirectoryName(_selected.FullPath)!, newName);
            if (_selected.IsDir) Directory.Move(_selected.FullPath, dest);
            else File.Move(_selected.FullPath, dest);
            RefreshBoth();
        }
        catch (Exception ex) { await DisplayAlert("Ошибка", ex.Message, "OK"); }
    }

    private void BtnCopy_Click(object s, EventArgs e)
    {
        if (_selected == null || _selected.Name == "[..]") return;
        _clipboard = _selected;
        _clipboardIsCopy = true;
        StatusLabel.Text = $"📋 Скопировано: {_selected.Name} → перейди в нужную папку и нажми Ctrl+V (или используй кнопку \"Вставить\")";
        DoPasteAsync();
    }

    private void BtnMove_Click(object s, EventArgs e)
    {
        if (_selected == null || _selected.Name == "[..]") return;
        _clipboard = _selected;
        _clipboardIsCopy = false;
        DoPasteAsync();
    }

    private async void DoPasteAsync()
    {
        if (_clipboard == null) return;
        string src = _clipboard.FullPath;
        string dest = Path.Combine(TargetPath, Path.GetFileName(src));
        bool isCopy = _clipboardIsCopy;
        string action = isCopy ? "Копировать" : "Переместить";

        bool ok = await DisplayAlert(action, $"{action} '{Path.GetFileName(src)}'\n→ {TargetPath}?", "Да", "Нет");
        if (!ok) return;

        try
        {
            if (_clipboard.IsDir)
            {
                if (isCopy) CopyDir(src, dest);
                else { Directory.Move(src, dest); }
            }
            else
            {
                if (isCopy) File.Copy(src, dest, true);
                else File.Move(src, dest, true);
            }
            _clipboard = null;
            RefreshBoth();
        }
        catch (Exception ex) { await DisplayAlert("Ошибка", ex.Message, "OK"); }
    }

    private static void CopyDir(string src, string dst)
    {
        Directory.CreateDirectory(dst);
        foreach (var f in Directory.GetFiles(src)) File.Copy(f, Path.Combine(dst, Path.GetFileName(f)), true);
        foreach (var d in Directory.GetDirectories(src)) CopyDir(d, Path.Combine(dst, Path.GetFileName(d)));
    }

    private async void BtnDelete_Click(object s, EventArgs e)
    {
        if (_selected == null || _selected.Name == "[..]") return;
        bool ok = await DisplayAlert("Удаление", $"Удалить '{_selected.Name}'?\nОтменить нельзя!", "Да", "Нет");
        if (!ok) return;
        try
        {
            if (_selected.IsDir) Directory.Delete(_selected.FullPath, true);
            else File.Delete(_selected.FullPath);
            _selected = null;
            RefreshActive();
        }
        catch (Exception ex) { await DisplayAlert("Ошибка", ex.Message, "OK"); }
    }

    private async void BtnNewDir_Click(object s, EventArgs e)
    {
        string? name = await DisplayPromptAsync("Новая папка", "Имя папки:", initialValue: "Новая папка");
        if (string.IsNullOrWhiteSpace(name)) return;
        try { Directory.CreateDirectory(Path.Combine(ActivePath, name)); RefreshActive(); }
        catch (Exception ex) { await DisplayAlert("Ошибка", ex.Message, "OK"); }
    }

    private async void BtnNewFile_Click(object s, EventArgs e)
    {
        string? name = await DisplayPromptAsync("Новый файл", "Имя файла:", initialValue: "Новый файл.txt");
        if (string.IsNullOrWhiteSpace(name)) return;
        try { File.WriteAllText(Path.Combine(ActivePath, name), ""); RefreshActive(); }
        catch (Exception ex) { await DisplayAlert("Ошибка", ex.Message, "OK"); }
    }

    private async void BtnCalcSize_Click(object s, EventArgs e)
    {
        if (_selected == null || !_selected.IsDir) { await DisplayAlert("Внимание", "Выберите папку.", "OK"); return; }
        long size = await Task.Run(() => CalcSize(new DirectoryInfo(_selected.FullPath)));
        await DisplayAlert($"Размер: {_selected.Name}", FormatSize(size), "OK");
    }

    private async void BtnFav_Click(object s, EventArgs e)
    {
        string path = _selected?.FullPath ?? ActivePath;
        string label = Path.GetFileName(path);
        if (string.IsNullOrEmpty(label)) label = path;

        if (_favorites.Contains(path))
        {
            _favorites.Remove(path);
            await DisplayAlert("Избранное", $"Убрано из избранного:\n{label}", "OK");
        }
        else
        {
            _favorites.Add(path);
            await DisplayAlert("Избранное", $"Добавлено в избранное:\n{label}", "OK");
        }

        try { await File.WriteAllLinesAsync(_favsFile, _favorites); } catch { }
        Dispatcher.Dispatch(() => { UpdateFavPanel(); RefreshBoth(); });
    }

    // ═══════════ Избранное ═══════════

    private void LoadFavorites()
    {
        try
        {
            if (File.Exists(_favsFile))
                _favorites.AddRange(File.ReadAllLines(_favsFile).Where(l => !string.IsNullOrWhiteSpace(l)));
        }
        catch { }
        UpdateFavPanel();
    }

    private void UpdateFavPanel()
    {
        FavPanel.Children.Clear();
        foreach (var fav in _favorites)
        {
            string lbl = Path.GetFileName(fav);
            if (string.IsNullOrEmpty(lbl)) lbl = fav;
            string path = fav;

            var grid = new Grid
            {
                ColumnDefinitions = new ColumnDefinitionCollection
                {
                    new ColumnDefinition { Width = GridLength.Auto },
                    new ColumnDefinition { Width = GridLength.Auto }
                }
            };

            var mainBtn = new Button
            {
                Text = $"⭐ {lbl}",
                BackgroundColor = Colors.Transparent,
                TextColor = Color.FromArgb("#FFD700"),
                Padding = new Thickness(8, 4, 4, 4),
                FontSize = 12,
                BorderWidth = 0,
                CornerRadius = 0
            };
            mainBtn.Clicked += async (_, _) =>
            {
                if (Directory.Exists(path)) LoadDir(path, _leftActive);
                else if (File.Exists(path))
                {
                    try
                    {
                        await Launcher.Default.OpenAsync(new OpenFileRequest(Path.GetFileName(path), new ReadOnlyFile(path)));
                    }
                    catch (Exception ex)
                    {
                        await DisplayAlert("Ошибка", ex.Message, "OK");
                    }
                }
                else await DisplayAlert("Избранное", $"Путь не найден: {path}", "OK");
            };

            var closeBtn = new Button
            {
                Text = "✖",
                BackgroundColor = Colors.Transparent,
                TextColor = Color.FromArgb("#A0A0A0"),
                Padding = new Thickness(4, 4, 8, 4),
                FontSize = 10,
                BorderWidth = 0,
                CornerRadius = 0
            };
            closeBtn.Clicked += async (_, _) =>
            {
                if (_favorites.Contains(path))
                {
                    _favorites.Remove(path);
                    try { await File.WriteAllLinesAsync(_favsFile, _favorites); } catch { }
                    Dispatcher.Dispatch(() => { UpdateFavPanel(); RefreshBoth(); });
                }
            };

            grid.Add(mainBtn, 0, 0);
            grid.Add(closeBtn, 1, 0);

            var btn = new Border
            {
                StrokeShape = new Microsoft.Maui.Controls.Shapes.RoundRectangle { CornerRadius = new CornerRadius(4) },
                BackgroundColor = Color.FromArgb("#3A3A3A"),
                StrokeThickness = 0,
                Padding = 0,
                Content = grid
            };
            FavPanel.Children.Add(btn);
        }
    }

    // ═══════════ Вспомогательные методы ═══════════

    private void RefreshActive() { if (_leftActive) LoadDir(_leftPath, true); else LoadDir(_rightPath, false); }
    private void RefreshBoth()   { LoadDir(_leftPath, true); LoadDir(_rightPath, false); }

    private static long CalcSize(DirectoryInfo d)
    {
        long size = 0;
        try
        {
            foreach (var f in d.GetFiles()) size += f.Length;
            foreach (var sub in d.GetDirectories()) size += CalcSize(sub);
        }
        catch { }
        return size;
    }

    private static string FormatSize(long b)
    {
        string[] s = { "Б", "КБ", "МБ", "ГБ" };
        if (b == 0) return "0 Б";
        int i = Math.Min(Convert.ToInt32(Math.Floor(Math.Log(Math.Abs(b), 1024))), s.Length - 1);
        return $"{Math.Round(b / Math.Pow(1024, i), 1)} {s[i]}";
    }

    private static string GetIcon(string ext) => ext.ToLower() switch
    {
        ".jpg" or ".jpeg" or ".png" or ".gif" or ".bmp" or ".webp" => "🖼️",
        ".mp4" or ".avi" or ".mov" or ".mkv"                       => "🎬",
        ".mp3" or ".wav" or ".ogg" or ".flac"                      => "🎵",
        ".pdf"                                                      => "📕",
        ".zip" or ".rar" or ".7z" or ".tar" or ".gz"               => "🗜️",
        ".exe" or ".apk" or ".msi"                                  => "⚙️",
        ".cs" or ".py" or ".js" or ".ts" or ".java" or ".cpp"      => "💻",
        ".txt" or ".md" or ".log"                                   => "📝",
        ".json" or ".xml" or ".yaml" or ".yml"                      => "🔧",
        ".xlsx" or ".xls" or ".csv"                                 => "📊",
        ".docx" or ".doc"                                           => "📄",
        _                                                           => "📄"
    };

    private void LeftItem_DoubleTapped(object s, TappedEventArgs e)
    {
        if (e.Parameter is FileItem item)
            HandleDoubleClick(item, isLeft: true);
    }

    private void RightItem_DoubleTapped(object s, TappedEventArgs e)
    {
        if (e.Parameter is FileItem item)
            HandleDoubleClick(item, isLeft: false);
    }

    private async void HandleDoubleClick(FileItem item, bool isLeft)
    {
        if (item.IsDir)
        {
            LoadDir(item.FullPath, isLeft);
        }
        else
        {
            try
            {
                await Launcher.Default.OpenAsync(new OpenFileRequest(item.Name, new ReadOnlyFile(item.FullPath)));
            }
            catch (Exception ex)
            {
                await DisplayAlert("Ошибка", ex.Message, "OK");
            }
        }
    }
}

public class FileItem
{
    public string Name     { get; set; } = string.Empty;
    public string FullPath { get; set; } = string.Empty;
    public bool   IsDir    { get; set; }
    public string Icon     { get; set; } = "📄";
    public long   Size     { get; set; }
    public string SizeStr  { get; set; } = string.Empty;
    public string Date     { get; set; } = string.Empty;
    public string FontAttr { get; set; } = "None";
    public string RowBg    { get; set; } = "White";
    public string FavIcon  { get; set; } = string.Empty;
}
