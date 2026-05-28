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
        private string leftCurrentPath;
        private string rightCurrentPath;
        private DataGrid activeGrid;
        private string ActivePath => activeGrid == LeftGrid ? leftCurrentPath : rightCurrentPath;

        public MainWindow()
        {
            InitializeComponent();
            leftCurrentPath = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
            rightCurrentPath = Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments);
            activeGrid = LeftGrid;

            LeftGrid.GotFocus += (s, e) => activeGrid = LeftGrid;
            RightGrid.GotFocus += (s, e) => activeGrid = RightGrid;

            LoadDirectory(leftCurrentPath, LeftGrid, LeftListBox, LeftPathBox);
            LoadDirectory(rightCurrentPath, RightGrid, RightListBox, RightPathBox);

            KeyDown += MainWindow_KeyDown;
        }

        private void MainWindow_KeyDown(object sender, KeyEventArgs e)
        {
            if (e.Key == Key.F3) View_Click(sender, e);
            else if (e.Key == Key.F4) Edit_Click(sender, e);
            else if (e.Key == Key.F5) Copy_Click(sender, e);
            else if (e.Key == Key.F6) Move_Click(sender, e);
            else if (e.Key == Key.F7) MakeDir_Click(sender, e);
            else if (e.Key == Key.F8) Delete_Click(sender, e);
        }

        private async void LoadDirectory(string path, DataGrid grid, ListBox list, TextBox pathBox)
        {
            try
            {
                pathBox.Text = path;
                var items = new List<FileItem>();
                var dirInfo = new DirectoryInfo(path);

                if (dirInfo.Parent != null)
                {
                    items.Add(new FileItem { Name = "..", FullPath = dirInfo.Parent.FullName, IsDirectory = true, Type = "<DIR>" });
                }

                foreach (var dir in dirInfo.GetDirectories())
                {
                    items.Add(new FileItem { Name = dir.Name, FullPath = dir.FullName, IsDirectory = true, Type = "<DIR>", Date = dir.LastWriteTime.ToString("g") });
                }

                foreach (var file in dirInfo.GetFiles())
                {
                    items.Add(new FileItem
                    {
                        Name = file.Name,
                        FullPath = file.FullName,
                        IsDirectory = false,
                        Type = file.Extension,
                        Size = file.Length,
                        SizeStr = FormatSize(file.Length),
                        Date = file.LastWriteTime.ToString("g")
                    });
                }

                grid.ItemsSource = items;
                list.ItemsSource = items;

                // Fire and forget size calculation for directories
                _ = CalculateFolderSizesAsync(items, grid);
            }
            catch (UnauthorizedAccessException)
            {
                MessageBox.Show("Нет доступа к папке.");
            }
            catch (Exception ex)
            {
                MessageBox.Show(ex.Message);
            }
        }

        private async Task CalculateFolderSizesAsync(List<FileItem> items, DataGrid grid)
        {
            var dirs = items.Where(i => i.IsDirectory && i.Name != "..").ToList();
            foreach (var dir in dirs)
            {
                try
                {
                    long size = await Task.Run(() => GetDirectorySize(new DirectoryInfo(dir.FullPath)));
                    dir.Size = size;
                    dir.SizeStr = FormatSize(size);
                }
                catch { }
            }
            Dispatcher.Invoke(() => grid.Items.Refresh());
        }

        private long GetDirectorySize(DirectoryInfo d)
        {
            long size = 0;
            try
            {
                FileInfo[] fis = d.GetFiles();
                foreach (FileInfo fi in fis) size += fi.Length;
                DirectoryInfo[] dis = d.GetDirectories();
                foreach (DirectoryInfo di in dis) size += GetDirectorySize(di);
            }
            catch (UnauthorizedAccessException) { /* Игнорируем папки без доступа */ }
            catch (Exception) { /* Игнорируем другие ошибки чтения */ }
            return size;
        }

        private string FormatSize(long bytes)
        {
            string[] suf = { "B", "KB", "MB", "GB", "TB" };
            if (bytes == 0) return "0 B";
            long bytesCopy = Math.Abs(bytes);
            int place = Convert.ToInt32(Math.Floor(Math.Log(bytesCopy, 1024)));
            double num = Math.Round(bytesCopy / Math.Pow(1024, place), 1);
            return (Math.Sign(bytes) * num).ToString() + " " + suf[place];
        }

        // Navigation handlers
        private void LeftUp_Click(object sender, RoutedEventArgs e) => NavigateUp(ref leftCurrentPath, LeftGrid, LeftListBox, LeftPathBox);
        private void RightUp_Click(object sender, RoutedEventArgs e) => NavigateUp(ref rightCurrentPath, RightGrid, RightListBox, RightPathBox);
        
        private void NavigateUp(ref string currentPath, DataGrid grid, ListBox list, TextBox pathBox)
        {
            var parent = Directory.GetParent(currentPath);
            if (parent != null)
            {
                currentPath = parent.FullName;
                LoadDirectory(currentPath, grid, list, pathBox);
            }
        }

        private void LeftGo_Click(object sender, RoutedEventArgs e) { leftCurrentPath = LeftPathBox.Text; LoadDirectory(leftCurrentPath, LeftGrid, LeftListBox, LeftPathBox); }
        private void RightGo_Click(object sender, RoutedEventArgs e) { rightCurrentPath = RightPathBox.Text; LoadDirectory(rightCurrentPath, RightGrid, RightListBox, RightPathBox); }
        private void LeftPathBox_KeyDown(object sender, KeyEventArgs e) { if (e.Key == Key.Enter) LeftGo_Click(sender, e); }
        private void RightPathBox_KeyDown(object sender, KeyEventArgs e) { if (e.Key == Key.Enter) RightGo_Click(sender, e); }

        private void LeftGrid_MouseDoubleClick(object sender, MouseButtonEventArgs e) => HandleDoubleClick(LeftGrid, ref leftCurrentPath, LeftGrid, LeftListBox, LeftPathBox);
        private void RightGrid_MouseDoubleClick(object sender, MouseButtonEventArgs e) => HandleDoubleClick(RightGrid, ref rightCurrentPath, RightGrid, RightListBox, RightPathBox);
        private void LeftListBox_MouseDoubleClick(object sender, MouseButtonEventArgs e) => HandleDoubleClick(LeftListBox, ref leftCurrentPath, LeftGrid, LeftListBox, LeftPathBox);
        private void RightListBox_MouseDoubleClick(object sender, MouseButtonEventArgs e) => HandleDoubleClick(RightListBox, ref rightCurrentPath, RightGrid, RightListBox, RightPathBox);

        private void HandleDoubleClick(Control control, ref string currentPath, DataGrid grid, ListBox list, TextBox pathBox)
        {
            FileItem item = null;
            if (control is DataGrid dg && dg.SelectedItem is FileItem i1) item = i1;
            else if (control is ListBox lb && lb.SelectedItem is FileItem i2) item = i2;

            if (item == null) return;

            if (item.IsDirectory)
            {
                currentPath = item.FullPath;
                LoadDirectory(currentPath, grid, list, pathBox);
            }
            else
            {
                OpenFile(item.FullPath);
            }
        }

        private void OpenFile(string path)
        {
            try { Process.Start(new ProcessStartInfo(path) { UseShellExecute = true }); }
            catch (Exception ex) { MessageBox.Show("Не удалось открыть файл: " + ex.Message); }
        }

        // Operations
        private FileItem GetSelectedItem()
        {
            if (activeGrid.SelectedItem is FileItem item) return item;
            MessageBox.Show("Сначала выберите файл или папку.");
            return null;
        }

        private string GetTargetDirectory() => activeGrid == LeftGrid ? rightCurrentPath : leftCurrentPath;

        private void RefreshBoth()
        {
            LoadDirectory(leftCurrentPath, LeftGrid, LeftListBox, LeftPathBox);
            LoadDirectory(rightCurrentPath, RightGrid, RightListBox, RightPathBox);
        }

        private void View_Click(object sender, RoutedEventArgs e)
        {
            var item = GetSelectedItem();
            if (item != null && !item.IsDirectory) OpenFile(item.FullPath);
        }

        private void Edit_Click(object sender, RoutedEventArgs e)
        {
            var item = GetSelectedItem();
            if (item != null && !item.IsDirectory)
            {
                try { Process.Start(new ProcessStartInfo("notepad.exe", item.FullPath) { UseShellExecute = true }); }
                catch (Exception ex) { MessageBox.Show(ex.Message); }
            }
        }

        private void Copy_Click(object sender, RoutedEventArgs e)
        {
            var item = GetSelectedItem();
            if (item == null || item.Name == "..") return;
            string target = Path.Combine(GetTargetDirectory(), item.Name);
            try
            {
                if (item.IsDirectory) CopyDirectory(item.FullPath, target);
                else File.Copy(item.FullPath, target);
                RefreshBoth();
            }
            catch (Exception ex) { MessageBox.Show(ex.Message); }
        }

        private void CopyDirectory(string sourceDir, string destinationDir)
        {
            Directory.CreateDirectory(destinationDir);
            foreach (var file in Directory.GetFiles(sourceDir))
                File.Copy(file, Path.Combine(destinationDir, Path.GetFileName(file)));
            foreach (var dir in Directory.GetDirectories(sourceDir))
                CopyDirectory(dir, Path.Combine(destinationDir, Path.GetFileName(dir)));
        }

        private void Move_Click(object sender, RoutedEventArgs e)
        {
            var item = GetSelectedItem();
            if (item == null || item.Name == "..") return;
            string target = Path.Combine(GetTargetDirectory(), item.Name);
            try
            {
                if (item.IsDirectory) Directory.Move(item.FullPath, target);
                else File.Move(item.FullPath, target);
                RefreshBoth();
            }
            catch (Exception ex) { MessageBox.Show(ex.Message); }
        }

        private void MakeDir_Click(object sender, RoutedEventArgs e)
        {
            string name = "Новая_папка";
            string path = Path.Combine(ActivePath, name);
            try
            {
                Directory.CreateDirectory(path);
                RefreshBoth();
            }
            catch (Exception ex) { MessageBox.Show(ex.Message); }
        }

        private void Delete_Click(object sender, RoutedEventArgs e)
        {
            var item = GetSelectedItem();
            if (item == null || item.Name == "..") return;
            if (MessageBox.Show($"Удалить {item.Name}?", "Подтверждение", MessageBoxButton.YesNo) == MessageBoxResult.Yes)
            {
                try
                {
                    if (item.IsDirectory) Directory.Delete(item.FullPath, true);
                    else File.Delete(item.FullPath);
                    RefreshBoth();
                }
                catch (Exception ex) { MessageBox.Show(ex.Message); }
            }
        }

        // Menu actions
        private void CreateFile_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                string path = Path.Combine(ActivePath, "Новый_файл.txt");
                File.WriteAllText(path, "");
                RefreshBoth();
            }
            catch (Exception ex) { MessageBox.Show(ex.Message); }
        }

        private void Exit_Click(object sender, RoutedEventArgs e) => Close();

        private void AddFavoriteLeft_Click(object sender, RoutedEventArgs e) => AddFavorite(leftCurrentPath);
        private void AddFavoriteRight_Click(object sender, RoutedEventArgs e) => AddFavorite(rightCurrentPath);

        private void AddFavorite(string path)
        {
            var item = new MenuItem { Header = path };
            item.Click += (s, e) =>
            {
                if (activeGrid == LeftGrid) { leftCurrentPath = path; LoadDirectory(leftCurrentPath, LeftGrid, LeftListBox, LeftPathBox); }
                else { rightCurrentPath = path; LoadDirectory(rightCurrentPath, RightGrid, RightListBox, RightPathBox); }
            };
            FavoritesMenu.Items.Add(item);
        }

        private void ViewDetails_Click(object sender, RoutedEventArgs e)
        {
            LeftGrid.Visibility = Visibility.Visible; RightGrid.Visibility = Visibility.Visible;
            LeftListBox.Visibility = Visibility.Collapsed; RightListBox.Visibility = Visibility.Collapsed;
        }

        private void ViewList_Click(object sender, RoutedEventArgs e)
        {
            LeftGrid.Visibility = Visibility.Collapsed; RightGrid.Visibility = Visibility.Collapsed;
            LeftListBox.Visibility = Visibility.Visible; RightListBox.Visibility = Visibility.Visible;
        }
    }

    public class FileItem
    {
        public string Name { get; set; }
        public string FullPath { get; set; }
        public bool IsDirectory { get; set; }
        public long Size { get; set; }
        public string SizeStr { get; set; }
        public string Date { get; set; }
        public string Type { get; set; }
    }
}