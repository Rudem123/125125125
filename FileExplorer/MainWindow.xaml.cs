using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

namespace FileExplorer
{
    public partial class MainWindow : Window
    {
        private string _leftPath = string.Empty;
        private string _rightPath = string.Empty;
        private DataGrid _activeGrid = null!;
        private string ActivePath => _activeGrid == LeftGrid ? _leftPath : _rightPath;
        private enum ViewMode { Table, List, Tiles }
        private ViewMode _currentView = ViewMode.Table;

        public MainWindow()
        {
            InitializeComponent();
            LoadDrives();
            _leftPath = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
            _rightPath = Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments);
            _activeGrid = LeftGrid;

            LeftGrid.GotFocus += (_, _) => _activeGrid = LeftGrid;
            RightGrid.GotFocus += (_, _) => _activeGrid = RightGrid;
            LeftGrid.SelectionChanged += (_, _) => UpdateStatus(LeftGrid, LeftStatus);
            RightGrid.SelectionChanged += (_, _) => UpdateStatus(RightGrid, RightStatus);

            LoadDirectory(_leftPath, true);
            LoadDirectory(_rightPath, false);
        }

        private void LoadDrives()
        {
            var drives = DriveInfo.GetDrives().Where(d => d.IsReady).Select(d => d.Name).ToList();
            LeftDriveCombo.ItemsSource = drives;
            RightDriveCombo.ItemsSource = drives;
        }

        private void LeftDriveCombo_SelectionChanged(object s, SelectionChangedEventArgs e) { if (LeftDriveCombo.SelectedItem is string d) LoadDirectory(d, true); }
        private void RightDriveCombo_SelectionChanged(object s, SelectionChangedEventArgs e) { if (RightDriveCombo.SelectedItem is string d) LoadDirectory(d, false); }

        // ═══════════ Загрузка каталога ═══════════

        private void LoadDirectory(string path, bool isLeft)
        {
            try
            {
                var dir = new DirectoryInfo(path);
                if (!dir.Exists) { MessageBox.Show($"Каталог не найден: {path}", "Ошибка"); return; }

                if (isLeft) { _leftPath = dir.FullName; LeftPathBox.Text = dir.FullName; }
                else { _rightPath = dir.FullName; RightPathBox.Text = dir.FullName; }

                var items = new List<FileItem>();
                if (dir.Parent != null)
                    items.Add(new FileItem { Name = "[..]", FullPath = dir.Parent.FullName, IsDirectory = true, Ext = "<DIR>", FontWeight = "Bold", TileIcon = "⬆", TileBackground = "#EEE", DisplayName = ".." });

                try
                {
                    foreach (var d in dir.GetDirectories())
                        try { items.Add(new FileItem { Name = $"[{d.Name}]", FullPath = d.FullName, IsDirectory = true, Ext = "<DIR>", Date = d.LastWriteTime.ToString("dd.MM.yyyy HH:mm"), FontWeight = "Bold", TileIcon = "📁", TileBackground = "#FFF8E1", DisplayName = d.Name }); } catch { }
                }
                catch { }

                try
                {
                    foreach (var f in dir.GetFiles())
                        try { items.Add(new FileItem { Name = Path.GetFileNameWithoutExtension(f.Name), Ext = f.Extension.TrimStart('.'), FullPath = f.FullName, Size = f.Length, SizeStr = FormatSize(f.Length), Date = f.LastWriteTime.ToString("dd.MM.yyyy HH:mm"), TileIcon = "📄", TileBackground = "#F5F5F5", DisplayName = f.Name }); } catch { }
                }
                catch { }

                if (isLeft) { LeftGrid.ItemsSource = items; LeftListView.ItemsSource = items; LeftTilesView.ItemsSource = items; }
                else { RightGrid.ItemsSource = items; RightListView.ItemsSource = items; RightTilesView.ItemsSource = items; }
            }
            catch (UnauthorizedAccessException) { MessageBox.Show("Доступ запрещён.", "Ошибка"); var p = Directory.GetParent(path); if (p != null) LoadDirectory(p.FullName, isLeft); }
            catch (Exception ex) { MessageBox.Show(ex.Message, "Ошибка"); }
        }

        private static string FormatSize(long bytes)
        {
            string[] s = ["Б", "КБ", "МБ", "ГБ", "ТБ"];
            if (bytes == 0) return "0 Б";
            int p = Math.Min(Convert.ToInt32(Math.Floor(Math.Log(Math.Abs(bytes), 1024))), s.Length - 1);
            return $"{Math.Round(Math.Abs(bytes) / Math.Pow(1024, p), 1)} {s[p]}";
        }

        private void UpdateStatus(DataGrid grid, TextBlock sb)
        {
            var sel = grid.SelectedItems.Cast<FileItem>().Where(i => i.Name != "[..]").ToList();
            sb.Text = $"Выбрано: {FormatSize(sel.Sum(x => x.Size))} в {sel.Count(x => !x.IsDirectory)} файл., {sel.Count(x => x.IsDirectory)} папк.";
        }

        // ═══════════ Навигация ═══════════

        private void LeftUp_Click(object s, RoutedEventArgs e) { var p = Directory.GetParent(_leftPath); if (p != null) LoadDirectory(p.FullName, true); }
        private void RightUp_Click(object s, RoutedEventArgs e) { var p = Directory.GetParent(_rightPath); if (p != null) LoadDirectory(p.FullName, false); }
        private void LeftRoot_Click(object s, RoutedEventArgs e) => LoadDirectory(Path.GetPathRoot(_leftPath) ?? "C:\\", true);
        private void RightRoot_Click(object s, RoutedEventArgs e) => LoadDirectory(Path.GetPathRoot(_rightPath) ?? "C:\\", false);
        private void LeftHome_Click(object s, RoutedEventArgs e) => LoadDirectory(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), true);
        private void RightHome_Click(object s, RoutedEventArgs e) => LoadDirectory(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), false);

        private void LeftGrid_MouseDoubleClick(object s, MouseButtonEventArgs e) => OpenSelected(true);
        private void RightGrid_MouseDoubleClick(object s, MouseButtonEventArgs e) => OpenSelected(false);
        private void LeftGrid_KeyDown(object s, KeyEventArgs e) { if (e.Key == Key.Enter) { e.Handled = true; OpenSelected(true); } }
        private void RightGrid_KeyDown(object s, KeyEventArgs e) { if (e.Key == Key.Enter) { e.Handled = true; OpenSelected(false); } }

        private void OpenSelected(bool isLeft)
        {
            var item = GetSelectedItemFromAnyView(isLeft);
            if (item == null) return;
            if (item.IsDirectory) LoadDirectory(item.FullPath, isLeft);
            else { try { Process.Start(new ProcessStartInfo(item.FullPath) { UseShellExecute = true }); } catch (Exception ex) { MessageBox.Show(ex.Message); } }
        }

        private FileItem? GetSelectedItemFromAnyView(bool isLeft)
        {
            return _currentView switch
            {
                ViewMode.Table => (isLeft ? LeftGrid.SelectedItem : RightGrid.SelectedItem) as FileItem,
                ViewMode.List => (isLeft ? LeftListView.SelectedItem : RightListView.SelectedItem) as FileItem,
                ViewMode.Tiles => (isLeft ? LeftTilesView.SelectedItem : RightTilesView.SelectedItem) as FileItem,
                _ => null
            };
        }

        // ═══════════ Горячие клавиши ═══════════

        private void MainWindow_KeyDown(object s, KeyEventArgs e)
        {
            switch (e.Key)
            {
                case Key.F2: Rename_Click(s, e); break;
                case Key.F3: View_Click(s, e); break;
                case Key.F4: Edit_Click(s, e); break;
                case Key.F5: Copy_Click(s, e); break;
                case Key.F6: Move_Click(s, e); break;
                case Key.F7: MakeDir_Click(s, e); break;
                case Key.F8: Delete_Click(s, e); break;
                case Key.F9: Refresh_Click(s, e); break;
                case Key.F10: CreateFile_Click(s, e); e.Handled = true; break;
            }
        }

        // ═══════════ Помощники ═══════════

        private bool IsLeftActive => _activeGrid == LeftGrid;

        private List<FileItem> GetSelectedItems()
        {
            System.Collections.IList? selected = _currentView switch
            {
                ViewMode.List => IsLeftActive ? LeftListView.SelectedItems : RightListView.SelectedItems,
                ViewMode.Tiles => IsLeftActive ? LeftTilesView.SelectedItems : RightTilesView.SelectedItems,
                _ => _activeGrid.SelectedItems
            };

            var items = selected.Cast<FileItem>().Where(i => i.Name != "[..]").ToList();
            if (items.Count == 0) MessageBox.Show("Сначала выберите файлы или папки.", "Внимание");
            return items;
        }

        private string TargetDir => _activeGrid == LeftGrid ? _rightPath : _leftPath;
        private void RefreshBoth() { LoadDirectory(_leftPath, true); LoadDirectory(_rightPath, false); }
        private void RefreshActive() { if (_activeGrid == LeftGrid) LoadDirectory(_leftPath, true); else LoadDirectory(_rightPath, false); }
        private void Refresh_Click(object s, RoutedEventArgs e) => RefreshBoth();

        // ═══════════ Виды просмотра ═══════════

        private void SetView(ViewMode mode)
        {
            _currentView = mode;
            MenuViewTable.IsChecked = mode == ViewMode.Table;
            MenuViewList.IsChecked = mode == ViewMode.List;
            MenuViewTiles.IsChecked = mode == ViewMode.Tiles;

            LeftGrid.Visibility = RightGrid.Visibility = mode == ViewMode.Table ? Visibility.Visible : Visibility.Collapsed;
            LeftListView.Visibility = RightListView.Visibility = mode == ViewMode.List ? Visibility.Visible : Visibility.Collapsed;
            LeftTilesView.Visibility = RightTilesView.Visibility = mode == ViewMode.Tiles ? Visibility.Visible : Visibility.Collapsed;
        }

        private void ViewTable_Click(object s, RoutedEventArgs e) => SetView(ViewMode.Table);
        private void ViewList_Click(object s, RoutedEventArgs e) => SetView(ViewMode.List);
        private void ViewTiles_Click(object s, RoutedEventArgs e) => SetView(ViewMode.Tiles);

        // ═══════════ Расчёт размера каталога ═══════════

        private async void CalcSize_Click(object s, RoutedEventArgs e)
        {
            var items = GetSelectedItems();
            var dirs = items.Where(i => i.IsDirectory).ToList();
            if (dirs.Count == 0) { MessageBox.Show("Выберите папку для расчёта размера.", "Внимание"); return; }

            foreach (var dir in dirs)
            {
                try
                {
                    long size = await Task.Run(() => CalcDirSize(new DirectoryInfo(dir.FullPath)));
                    dir.Size = size;
                    dir.SizeStr = FormatSize(size);
                }
                catch { }
            }

            _activeGrid.Items.Refresh();
            UpdateStatus(_activeGrid, _activeGrid == LeftGrid ? LeftStatus : RightStatus);
        }

        private static long CalcDirSize(DirectoryInfo d)
        {
            long size = 0;
            try { foreach (var f in d.GetFiles()) size += f.Length; foreach (var sub in d.GetDirectories()) size += CalcDirSize(sub); } catch { }
            return size;
        }

        // ═══════════ Встроенный просмотр (F3) ═══════════

        private void View_Click(object s, RoutedEventArgs e)
        {
            var items = GetSelectedItems();
            if (items.Count == 0 || items[0].IsDirectory) return;
            ShowBuiltInViewer(items[0].FullPath);
        }

        private void ShowBuiltInViewer(string path)
        {
            try
            {
                string content = File.ReadAllText(path);
                var win = new Window
                {
                    Title = $"Просмотр — {Path.GetFileName(path)}",
                    Width = 700, Height = 500,
                    WindowStartupLocation = WindowStartupLocation.CenterOwner,
                    Owner = this
                };
                var grid = new Grid();
                grid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
                grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

                var tb = new TextBox
                {
                    Text = content, IsReadOnly = true, AcceptsReturn = true, TextWrapping = TextWrapping.Wrap,
                    VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Auto,
                    FontFamily = new System.Windows.Media.FontFamily("Consolas"), FontSize = 13, Margin = new Thickness(5)
                };
                Grid.SetRow(tb, 0);

                var btnPanel = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(5) };
                var btnEdit = new Button { Content = "Редактировать", Padding = new Thickness(15, 5, 15, 5), Margin = new Thickness(0, 0, 5, 0) };
                btnEdit.Click += (_, _) => { tb.IsReadOnly = false; tb.Background = new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromRgb(255, 255, 230)); win.Title = $"Редактирование — {Path.GetFileName(path)}"; };
                var btnSave = new Button { Content = "Сохранить", Padding = new Thickness(15, 5, 15, 5), Margin = new Thickness(0, 0, 5, 0) };
                btnSave.Click += (_, _) => { try { File.WriteAllText(path, tb.Text); MessageBox.Show("Файл сохранён.", "Успех"); } catch (Exception ex) { MessageBox.Show(ex.Message); } };
                var btnClose = new Button { Content = "Закрыть", Padding = new Thickness(15, 5, 15, 5) };
                btnClose.Click += (_, _) => win.Close();

                btnPanel.Children.Add(btnEdit);
                btnPanel.Children.Add(btnSave);
                btnPanel.Children.Add(btnClose);
                Grid.SetRow(btnPanel, 1);

                grid.Children.Add(tb);
                grid.Children.Add(btnPanel);
                win.Content = grid;
                win.ShowDialog();
            }
            catch (Exception ex) { MessageBox.Show($"Не удалось открыть файл: {ex.Message}", "Ошибка"); }
        }

        private void OpenExternal_Click(object s, RoutedEventArgs e)
        {
            var items = GetSelectedItems();
            if (items.Count > 0 && !items[0].IsDirectory)
                try { Process.Start(new ProcessStartInfo(items[0].FullPath) { UseShellExecute = true }); } catch (Exception ex) { MessageBox.Show(ex.Message); }
        }

        private void Edit_Click(object s, RoutedEventArgs e)
        {
            var items = GetSelectedItems();
            if (items.Count > 0 && !items[0].IsDirectory)
                try { Process.Start(new ProcessStartInfo("notepad.exe", $"\"{items[0].FullPath}\"") { UseShellExecute = true }); } catch (Exception ex) { MessageBox.Show(ex.Message); }
        }

        // ═══════════ Создание файла ═══════════

        private void CreateFile_Click(object s, RoutedEventArgs e)
        {
            string? name = ShowInputDialog("Создание файла", "Имя файла (с расширением):", "Новый файл.txt");
            if (string.IsNullOrWhiteSpace(name)) return;
            try
            {
                string path = Path.Combine(ActivePath, name);
                if (File.Exists(path)) { MessageBox.Show($"Файл '{name}' уже существует.", "Ошибка"); return; }
                File.WriteAllText(path, string.Empty);
                RefreshActive();
            }
            catch (Exception ex) { MessageBox.Show(ex.Message, "Ошибка"); }
        }

        private void MakeDir_Click(object s, RoutedEventArgs e)
        {
            string? name = ShowInputDialog("Создание папки", "Имя папки:", "Новая папка");
            if (string.IsNullOrWhiteSpace(name)) return;
            try
            {
                string path = Path.Combine(ActivePath, name);
                if (Directory.Exists(path)) { MessageBox.Show($"Папка '{name}' уже существует.", "Ошибка"); return; }
                Directory.CreateDirectory(path);
                RefreshActive();
            }
            catch (Exception ex) { MessageBox.Show(ex.Message, "Ошибка"); }
        }

        // ═══════════ Переименование ═══════════

        private void Rename_Click(object s, RoutedEventArgs e)
        {
            var items = GetSelectedItems();
            if (items.Count == 0) return;
            var item = items[0];
            string curName = item.IsDirectory ? new DirectoryInfo(item.FullPath).Name : Path.GetFileName(item.FullPath);
            string? newName = ShowInputDialog("Переименование", $"Новое имя для '{curName}':", curName);
            if (string.IsNullOrWhiteSpace(newName) || newName == curName) return;
            try
            {
                string newPath = Path.Combine(Path.GetDirectoryName(item.FullPath)!, newName);
                if (item.IsDirectory) { if (Directory.Exists(newPath)) { MessageBox.Show("Папка уже существует."); return; } Directory.Move(item.FullPath, newPath); }
                else { if (File.Exists(newPath)) { MessageBox.Show("Файл уже существует."); return; } File.Move(item.FullPath, newPath); }
                RefreshActive();
            }
            catch (Exception ex) { MessageBox.Show(ex.Message, "Ошибка"); }
        }

        // ═══════════ Копирование / Перемещение / Удаление ═══════════

        private void Copy_Click(object s, RoutedEventArgs e)
        {
            var items = GetSelectedItems();
            if (items.Count == 0) return;
            if (MessageBox.Show($"Копировать {items.Count} эл. в:\n{TargetDir}?", "Копирование", MessageBoxButton.YesNo) != MessageBoxResult.Yes) return;
            try { foreach (var i in items) { string t = Path.Combine(TargetDir, Path.GetFileName(i.FullPath)); if (i.IsDirectory) CopyDir(i.FullPath, t); else File.Copy(i.FullPath, t, true); } RefreshBoth(); }
            catch (Exception ex) { MessageBox.Show(ex.Message, "Ошибка"); }
        }

        private static void CopyDir(string src, string dst)
        {
            Directory.CreateDirectory(dst);
            foreach (var f in Directory.GetFiles(src)) File.Copy(f, Path.Combine(dst, Path.GetFileName(f)), true);
            foreach (var d in Directory.GetDirectories(src)) CopyDir(d, Path.Combine(dst, Path.GetFileName(d)));
        }

        private void Move_Click(object s, RoutedEventArgs e)
        {
            var items = GetSelectedItems();
            if (items.Count == 0) return;
            if (MessageBox.Show($"Переместить {items.Count} эл. в:\n{TargetDir}?", "Перемещение", MessageBoxButton.YesNo) != MessageBoxResult.Yes) return;
            try { foreach (var i in items) { string t = Path.Combine(TargetDir, Path.GetFileName(i.FullPath)); if (i.IsDirectory) { if (Directory.Exists(t)) Directory.Delete(t, true); Directory.Move(i.FullPath, t); } else { if (File.Exists(t)) File.Delete(t); File.Move(i.FullPath, t); } } RefreshBoth(); }
            catch (Exception ex) { MessageBox.Show(ex.Message, "Ошибка"); }
        }

        private void Delete_Click(object s, RoutedEventArgs e)
        {
            var items = GetSelectedItems();
            if (items.Count == 0) return;
            if (MessageBox.Show($"Удалить {items.Count} эл.? Отменить нельзя!", "Удаление", MessageBoxButton.YesNo, MessageBoxImage.Warning) != MessageBoxResult.Yes) return;
            try { foreach (var i in items) { if (i.IsDirectory) Directory.Delete(i.FullPath, true); else File.Delete(i.FullPath); } RefreshBoth(); }
            catch (Exception ex) { MessageBox.Show(ex.Message, "Ошибка"); }
        }

        // ═══════════ Избранное ═══════════

        private void AddFavorite_Click(object s, RoutedEventArgs e)
        {
            string path = ActivePath;
            var mi = new MenuItem { Header = path };
            mi.Click += (_, _) => { if (_activeGrid == LeftGrid) LoadDirectory(path, true); else LoadDirectory(path, false); };
            FavoritesMenu.Items.Add(mi);
        }

        private void AddFavoriteItem_Click(object s, RoutedEventArgs e)
        {
            var items = GetSelectedItems();
            if (items.Count == 0) return;
            var item = items[0];
            string label = item.IsDirectory ? $"[Папка] {Path.GetFileName(item.FullPath)}" : $"[Файл] {Path.GetFileName(item.FullPath)}";
            var mi = new MenuItem { Header = label, Tag = item };
            mi.Click += (_, _) =>
            {
                if (item.IsDirectory) { if (_activeGrid == LeftGrid) LoadDirectory(item.FullPath, true); else LoadDirectory(item.FullPath, false); }
                else { try { Process.Start(new ProcessStartInfo(item.FullPath) { UseShellExecute = true }); } catch { } }
            };
            FavoritesMenu.Items.Add(mi);
        }

        private void Exit_Click(object s, RoutedEventArgs e) => Close();

        // ═══════════ Диалог ввода ═══════════

        private string? ShowInputDialog(string title, string prompt, string defaultVal)
        {
            var dlg = new Window
            {
                Title = title,
                Width = 450,
                Height = 180,
                WindowStartupLocation = WindowStartupLocation.CenterOwner,
                ResizeMode = ResizeMode.NoResize,
                WindowStyle = WindowStyle.ToolWindow
            };

            try { dlg.Owner = this; } catch { dlg.WindowStartupLocation = WindowStartupLocation.CenterScreen; }

            var panel = new StackPanel { Margin = new Thickness(15) };
            panel.Children.Add(new TextBlock { Text = prompt, Margin = new Thickness(0, 0, 0, 10) });
            var tb = new TextBox { Text = defaultVal, Padding = new Thickness(5) };
            panel.Children.Add(tb);
            string? result = null;
            var bp = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 15, 0, 0) };
            var ok = new Button { Content = "ОК", Width = 80, Padding = new Thickness(5), Margin = new Thickness(0, 0, 10, 0), IsDefault = true };
            ok.Click += (_, _) => { result = tb.Text; dlg.Close(); };
            bp.Children.Add(ok);
            bp.Children.Add(new Button { Content = "Отмена", Width = 80, Padding = new Thickness(5), IsCancel = true });
            panel.Children.Add(bp);
            dlg.Content = panel;
            dlg.ContentRendered += (_, _) => { tb.Focus(); tb.SelectAll(); };
            dlg.ShowDialog();
            return result;
        }
    }

    public class FileItem
    {
        public string Name { get; set; } = string.Empty;
        public string Ext { get; set; } = string.Empty;
        public string FullPath { get; set; } = string.Empty;
        public bool IsDirectory { get; set; }
        public long Size { get; set; }
        public string SizeStr { get; set; } = string.Empty;
        public string Date { get; set; } = string.Empty;
        public string FontWeight { get; set; } = "Normal";
        public string TileIcon { get; set; } = "📄";
        public string TileBackground { get; set; } = "#F5F5F5";
        public string DisplayName { get; set; } = string.Empty;
    }
}