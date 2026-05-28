using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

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
            
            LoadDrives();

            leftCurrentPath = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
            rightCurrentPath = Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments);
            activeGrid = LeftGrid;

            LeftGrid.GotFocus += (s, e) => { activeGrid = LeftGrid; UpdateCmdPrompt(); };
            RightGrid.GotFocus += (s, e) => { activeGrid = RightGrid; UpdateCmdPrompt(); };
            
            LeftGrid.SelectionChanged += (s, e) => UpdateStatus(LeftGrid, LeftStatus);
            RightGrid.SelectionChanged += (s, e) => UpdateStatus(RightGrid, RightStatus);

            LoadDirectory(leftCurrentPath, LeftGrid, LeftPathBox, LeftDriveLabel);
            LoadDirectory(rightCurrentPath, RightGrid, RightPathBox, RightDriveLabel);
            UpdateCmdPrompt();

            KeyDown += MainWindow_KeyDown;
        }

        private void LoadDrives()
        {
            var drives = DriveInfo.GetDrives().Where(d => d.IsReady).Select(d => d.Name).ToList();
            LeftDriveCombo.ItemsSource = drives;
            RightDriveCombo.ItemsSource = drives;
        }

        private void LeftDriveCombo_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (LeftDriveCombo.SelectedItem is string drive) LoadDirectory(drive, LeftGrid, LeftPathBox, LeftDriveLabel);
        }

        private void RightDriveCombo_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (RightDriveCombo.SelectedItem is string drive) LoadDirectory(drive, RightGrid, RightPathBox, RightDriveLabel);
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

        private void LeftGrid_KeyDown(object sender, KeyEventArgs e) { if (e.Key == Key.Enter) { e.Handled = true; OpenSelectedItem(LeftGrid, ref leftCurrentPath, LeftPathBox, LeftDriveLabel); } }
        private void RightGrid_KeyDown(object sender, KeyEventArgs e) { if (e.Key == Key.Enter) { e.Handled = true; OpenSelectedItem(RightGrid, ref rightCurrentPath, RightPathBox, RightDriveLabel); } }

        private async void LoadDirectory(string path, DataGrid grid, TextBlock pathBox, TextBlock driveLabel)
        {
            try
            {
                var dirInfo = new DirectoryInfo(path);
                pathBox.Text = dirInfo.FullName;
                driveLabel.Text = dirInfo.Root.Name.TrimEnd('\\');

                if (grid == LeftGrid) leftCurrentPath = dirInfo.FullName;
                else rightCurrentPath = dirInfo.FullName;

                var items = new List<FileItem>();

                if (dirInfo.Parent != null)
                {
                    items.Add(new FileItem { Name = "..", FullPath = dirInfo.Parent.FullName, IsDirectory = true, Ext = "<DIR>", Icon = "⬆️", IconColor = "Blue", FontWeight = "Bold" });
                }

                foreach (var dir in dirInfo.GetDirectories())
                {
                    items.Add(new FileItem { Name = dir.Name, FullPath = dir.FullName, IsDirectory = true, Ext = "<DIR>", Date = dir.LastWriteTime.ToString("g"), Icon = "📁", IconColor = "#E8A317" });
                }

                foreach (var file in dirInfo.GetFiles())
                {
                    items.Add(new FileItem
                    {
                        Name = Path.GetFileNameWithoutExtension(file.Name),
                        Ext = file.Extension.TrimStart('.'),
                        FullPath = file.FullName,
                        IsDirectory = false,
                        Size = file.Length,
                        SizeStr = FormatSize(file.Length),
                        Date = file.LastWriteTime.ToString("g"),
                        Icon = "📄",
                        IconColor = "#808080"
                    });
                }

                grid.ItemsSource = items;
                UpdateCmdPrompt();
                
                // Calculate folder sizes in background
                _ = CalculateFolderSizesAsync(items, grid);
            }
            catch (UnauthorizedAccessException)
            {
                MessageBox.Show("Access denied.");
                // Fallback to parent
                var parent = Directory.GetParent(path);
                if (parent != null) LoadDirectory(parent.FullName, grid, pathBox, driveLabel);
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
            Dispatcher.Invoke(() => {
                grid.Items.Refresh();
                UpdateStatus(grid, grid == LeftGrid ? LeftStatus : RightStatus);
            });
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
            catch (UnauthorizedAccessException) { }
            catch (Exception) { }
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

        private void UpdateCmdPrompt()
        {
            if (CmdPromptLabel != null) CmdPromptLabel.Text = $"{ActivePath}>";
        }

        private void UpdateStatus(DataGrid grid, TextBlock statusBlock)
        {
            var selected = grid.SelectedItems.Cast<FileItem>().ToList();
            long totalSize = selected.Sum(x => x.Size);
            int files = selected.Count(x => !x.IsDirectory);
            int folders = selected.Count(x => x.IsDirectory && x.Name != "..");
            statusBlock.Text = $"Selected: {FormatSize(totalSize)} in {files} files, {folders} folders";
        }

        // Navigation handlers
        private void LeftUp_Click(object sender, RoutedEventArgs e) => NavigateUp(ref leftCurrentPath, LeftGrid, LeftPathBox, LeftDriveLabel);
        private void RightUp_Click(object sender, RoutedEventArgs e) => NavigateUp(ref rightCurrentPath, RightGrid, RightPathBox, RightDriveLabel);
        private void LeftRoot_Click(object sender, RoutedEventArgs e) => LoadDirectory(Path.GetPathRoot(leftCurrentPath) ?? "C:\\", LeftGrid, LeftPathBox, LeftDriveLabel);
        private void RightRoot_Click(object sender, RoutedEventArgs e) => LoadDirectory(Path.GetPathRoot(rightCurrentPath) ?? "C:\\", RightGrid, RightPathBox, RightDriveLabel);
        private void LeftHome_Click(object sender, RoutedEventArgs e) => LoadDirectory(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), LeftGrid, LeftPathBox, LeftDriveLabel);
        private void RightHome_Click(object sender, RoutedEventArgs e) => LoadDirectory(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), RightGrid, RightPathBox, RightDriveLabel);
        
        private void NavigateUp(ref string currentPath, DataGrid grid, TextBlock pathBox, TextBlock driveLabel)
        {
            var parent = Directory.GetParent(currentPath);
            if (parent != null)
            {
                currentPath = parent.FullName;
                LoadDirectory(currentPath, grid, pathBox, driveLabel);
            }
        }

        private void LeftGrid_MouseDoubleClick(object sender, MouseButtonEventArgs e) => OpenSelectedItem(LeftGrid, ref leftCurrentPath, LeftPathBox, LeftDriveLabel);
        private void RightGrid_MouseDoubleClick(object sender, MouseButtonEventArgs e) => OpenSelectedItem(RightGrid, ref rightCurrentPath, RightPathBox, RightDriveLabel);

        private void OpenSelectedItem(DataGrid grid, ref string currentPath, TextBlock pathBox, TextBlock driveLabel)
        {
            if (grid.SelectedItem is FileItem item)
            {
                if (item.IsDirectory)
                {
                    currentPath = item.FullPath;
                    LoadDirectory(currentPath, grid, pathBox, driveLabel);
                }
                else
                {
                    OpenFile(item.FullPath);
                }
            }
        }

        private void OpenFile(string path)
        {
            try { Process.Start(new ProcessStartInfo(path) { UseShellExecute = true }); }
            catch (Exception ex) { MessageBox.Show("Error opening file: " + ex.Message); }
        }

        // Operations
        private List<FileItem> GetSelectedItems()
        {
            if (activeGrid.SelectedItems.Count > 0)
                return activeGrid.SelectedItems.Cast<FileItem>().Where(i => i.Name != "..").ToList();
            MessageBox.Show("Please select files/folders first.");
            return new List<FileItem>();
        }

        private string GetTargetDirectory() => activeGrid == LeftGrid ? rightCurrentPath : leftCurrentPath;

        private void Refresh_Click(object sender, RoutedEventArgs e) => RefreshBoth();

        private void RefreshBoth()
        {
            LoadDirectory(leftCurrentPath, LeftGrid, LeftPathBox, LeftDriveLabel);
            LoadDirectory(rightCurrentPath, RightGrid, RightPathBox, RightDriveLabel);
        }

        private void View_Click(object sender, RoutedEventArgs e)
        {
            var items = GetSelectedItems();
            if (items.Count > 0 && !items[0].IsDirectory) OpenFile(items[0].FullPath);
        }

        private void Edit_Click(object sender, RoutedEventArgs e)
        {
            var items = GetSelectedItems();
            if (items.Count > 0 && !items[0].IsDirectory)
            {
                try 
                { 
                    Process.Start(new ProcessStartInfo("notepad.exe", $"\"{items[0].FullPath}\"") { UseShellExecute = true }); 
                }
                catch (Exception ex) { MessageBox.Show(ex.Message); }
            }
        }

        private void Copy_Click(object sender, RoutedEventArgs e)
        {
            var items = GetSelectedItems();
            if (items.Count == 0) return;
            string targetDir = GetTargetDirectory();
            if (MessageBox.Show($"Copy {items.Count} items to {targetDir}?", "Copy", MessageBoxButton.YesNo) == MessageBoxResult.Yes)
            {
                try
                {
                    foreach (var item in items)
                    {
                        string target = Path.Combine(targetDir, Path.GetFileName(item.FullPath));
                        if (item.IsDirectory) CopyDirectory(item.FullPath, target);
                        else File.Copy(item.FullPath, target, true);
                    }
                    RefreshBoth();
                }
                catch (Exception ex) { MessageBox.Show(ex.Message); }
            }
        }

        private void CopyDirectory(string sourceDir, string destinationDir)
        {
            Directory.CreateDirectory(destinationDir);
            foreach (var file in Directory.GetFiles(sourceDir))
                File.Copy(file, Path.Combine(destinationDir, Path.GetFileName(file)), true);
            foreach (var dir in Directory.GetDirectories(sourceDir))
                CopyDirectory(dir, Path.Combine(destinationDir, Path.GetFileName(dir)));
        }

        private void Move_Click(object sender, RoutedEventArgs e)
        {
            var items = GetSelectedItems();
            if (items.Count == 0) return;
            string targetDir = GetTargetDirectory();
            if (MessageBox.Show($"Move {items.Count} items to {targetDir}?", "Move", MessageBoxButton.YesNo) == MessageBoxResult.Yes)
            {
                try
                {
                    foreach (var item in items)
                    {
                        string target = Path.Combine(targetDir, Path.GetFileName(item.FullPath));
                        if (item.IsDirectory) Directory.Move(item.FullPath, target);
                        else File.Move(item.FullPath, target);
                    }
                    RefreshBoth();
                }
                catch (Exception ex) { MessageBox.Show(ex.Message); }
            }
        }

        private void MakeDir_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                string name = "NewFolder";
                string path = Path.Combine(ActivePath, name);
                int count = 1;
                while (Directory.Exists(path))
                {
                    path = Path.Combine(ActivePath, $"{name} ({count++})");
                }
                Directory.CreateDirectory(path);
                RefreshBoth();
            }
            catch (Exception ex) { MessageBox.Show(ex.Message); }
        }

        private void Delete_Click(object sender, RoutedEventArgs e)
        {
            var items = GetSelectedItems();
            if (items.Count == 0) return;
            if (MessageBox.Show($"Delete {items.Count} items?", "Delete", MessageBoxButton.YesNo, MessageBoxImage.Warning) == MessageBoxResult.Yes)
            {
                try
                {
                    foreach (var item in items)
                    {
                        if (item.IsDirectory) Directory.Delete(item.FullPath, true);
                        else File.Delete(item.FullPath);
                    }
                    RefreshBoth();
                }
                catch (Exception ex) { MessageBox.Show(ex.Message); }
            }
        }

        private void CreateFile_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                string path = Path.Combine(ActivePath, "NewFile.txt");
                int count = 1;
                while (File.Exists(path))
                {
                    path = Path.Combine(ActivePath, $"NewFile ({count++}).txt");
                }
                File.WriteAllText(path, "");
                RefreshBoth();
            }
            catch (Exception ex) { MessageBox.Show(ex.Message); }
        }

        private void Exit_Click(object sender, RoutedEventArgs e) => Close();

        private void AddFavorite_Click(object sender, RoutedEventArgs e)
        {
            string path = ActivePath;
            var item = new MenuItem { Header = path };
            item.Click += (s, ev) =>
            {
                if (activeGrid == LeftGrid) LoadDirectory(path, LeftGrid, LeftPathBox, LeftDriveLabel);
                else LoadDirectory(path, RightGrid, RightPathBox, RightDriveLabel);
            };
            FavoritesMenu.Items.Add(item);
        }

        private void CmdBox_KeyDown(object sender, KeyEventArgs e)
        {
            if (e.Key == Key.Enter && !string.IsNullOrWhiteSpace(CmdBox.Text))
            {
                try
                {
                    Process.Start(new ProcessStartInfo
                    {
                        FileName = "cmd.exe",
                        Arguments = $"/c {CmdBox.Text}",
                        WorkingDirectory = ActivePath,
                        UseShellExecute = false,
                        CreateNoWindow = false
                    });
                    CmdBox.Clear();
                }
                catch (Exception ex) { MessageBox.Show(ex.Message); }
            }
        }
    }

    public class FileItem
    {
        public string Name { get; set; }
        public string Ext { get; set; }
        public string FullPath { get; set; }
        public bool IsDirectory { get; set; }
        public long Size { get; set; }
        public string SizeStr { get; set; }
        public string Date { get; set; }
        public string Icon { get; set; }
        public string IconColor { get; set; }
        public string FontWeight { get; set; } = "Normal";
    }
}