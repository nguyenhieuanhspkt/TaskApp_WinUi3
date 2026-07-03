using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Navigation;
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Threading.Tasks;
using TaskApp_WinUI3.Helpers;
using TaskApp_WinUI3.Models;
using TaskApp_WinUI3.Services;

namespace TaskApp_WinUI3.Views
{
    public sealed partial class FileExplorerPage : Page
    {
        private TaskItem? _task;
        private string _rootPath = string.Empty;
        private readonly System.Collections.Generic.Stack<string> _backStack = new();
        private readonly System.Collections.Generic.Stack<string> _forwardStack = new();
        private string _currentPath = string.Empty;

        public FileExplorerPage()
        {
            InitializeComponent();
        }

        protected override void OnNavigatedTo(NavigationEventArgs e)
        {
            base.OnNavigatedTo(e);
            if (e.Parameter is TaskItem task)
            {
                _task = task;
                TaskTitleText.Text = task.Title;
                TaskYearText.Text = $"Năm {task.Year}";
                ResolveAndBuildTree();

                // Register keyboard accelerators for Alt+Arrow
                var altUp = new KeyboardAccelerator
                {
                    Key = Windows.System.VirtualKey.Up,
                    Modifiers = Windows.System.VirtualKeyModifiers.Menu,
                };
                altUp.Invoked += (s, args) => { GoToParent(); args.Handled = true; };
                KeyboardAccelerators.Add(altUp);

                var altLeft = new KeyboardAccelerator
                {
                    Key = Windows.System.VirtualKey.Left,
                    Modifiers = Windows.System.VirtualKeyModifiers.Menu,
                };
                altLeft.Invoked += (s, args) => { GoBack(); args.Handled = true; };
                KeyboardAccelerators.Add(altLeft);

                var altRight = new KeyboardAccelerator
                {
                    Key = Windows.System.VirtualKey.Right,
                    Modifiers = Windows.System.VirtualKeyModifiers.Menu,
                };
                altRight.Invoked += (s, args) => { GoForward(); args.Handled = true; };
                KeyboardAccelerators.Add(altRight);
            }
        }

        private void ResolveAndBuildTree()
        {
            if (_task == null) return;

            if (!string.IsNullOrEmpty(_task.CalculatedLocalPath) && Directory.Exists(_task.CalculatedLocalPath))
            {
                _rootPath = _task.CalculatedLocalPath;
            }
            else
            {
                _rootPath = SettingsService.GetCalculatedPath(_task.Folder);
            }

            if (string.IsNullOrEmpty(_rootPath) || !Directory.Exists(_rootPath))
            {
                string? oneDriveRoot = ConfigLoader.GetPathForCurrentUser();
                if (!string.IsNullOrEmpty(oneDriveRoot))
                {
                    _rootPath = Path.Combine(oneDriveRoot, $"Năm {_task.Year}", _task.Folder.TrimStart('\\', '/'));
                }
            }

            if (string.IsNullOrEmpty(_rootPath) || !Directory.Exists(_rootPath))
            {
                BreadcrumbText.Text = "Không tìm thấy thư mục hồ sơ";
                return;
            }

            BuildTree();
        }

        private void BuildTree()
        {
            FolderTree.RootNodes.Clear();

            var dirInfo = new DirectoryInfo(_rootPath);
            var rootNode = new FileTreeNode
            {
                Name = dirInfo.Name,
                FullPath = dirInfo.FullName,
                IsFolder = true,
                IsLeaf = !HasSubDirectories(dirInfo.FullName),
                IconPath = FileTreeNode.GetIconPath(dirInfo.Name, true),
            };

            var tvn = new TreeViewNode
            {
                Content = rootNode,
                HasUnrealizedChildren = !rootNode.IsLeaf,
            };

            FolderTree.RootNodes.Add(tvn);
            _ = PreloadChildrenAsync(tvn, rootNode);

            // Show root folder contents as initial view
            NavigateToFolder(rootNode);
        }

        private bool HasSubDirectories(string path)
        {
            try
            {
                return Directory.EnumerateDirectories(path).Any();
            }
            catch { return false; }
        }

        private async Task PreloadChildrenAsync(TreeViewNode tvn, FileTreeNode data)
        {
            try
            {
                var children = await Task.Run(() => ScanFolder(data.FullPath));
                foreach (var child in children)
                {
                    var childTvn = new TreeViewNode
                    {
                        Content = child,
                        HasUnrealizedChildren = child.IsFolder && !child.IsLeaf,
                    };
                    tvn.Children.Add(childTvn);
                }

                foreach (var childTvn in tvn.Children)
                {
                    if (childTvn.Content is FileTreeNode childData && childData.IsFolder && !childData.IsLeaf)
                    {
                        await Task.Run(() => PreScanChildren(childData));
                    }
                }
            }
            catch { }
        }

        private void PreScanChildren(FileTreeNode parent)
        {
            try
            {
                var children = ScanFolder(parent.FullPath);
                foreach (var child in children)
                {
                    parent.Children.Add(child);
                    if (child.IsFolder && !child.IsLeaf)
                    {
                        PreScanChildren(child);
                    }
                }
            }
            catch { }
        }

        private ObservableCollection<FileTreeNode> ScanFolder(string folderPath)
        {
            var result = new ObservableCollection<FileTreeNode>();

            try
            {
                foreach (string dir in Directory.GetDirectories(folderPath))
                {
                    string name = Path.GetFileName(dir);
                    if (name.EndsWith("_đã xóa")) continue;

                    var attr = File.GetAttributes(dir);
                    if (attr.HasFlag(FileAttributes.Hidden) || attr.HasFlag(FileAttributes.System)) continue;

                    result.Add(new FileTreeNode
                    {
                        Name = name,
                        FullPath = dir,
                        IsFolder = true,
                        IsLeaf = !Directory.EnumerateDirectories(dir).Any(),
                        IconPath = FileTreeNode.GetIconPath(name, true),
                        LastModified = Directory.GetLastWriteTime(dir),
                    });
                }

                foreach (string file in Directory.GetFiles(folderPath))
                {
                    string name = Path.GetFileName(file);
                    if (name.StartsWith('.')) continue;

                    var fi = new FileInfo(file);
                    result.Add(new FileTreeNode
                    {
                        Name = name,
                        FullPath = file,
                        IsFolder = false,
                        IsLeaf = true,
                        Extension = fi.Extension,
                        SizeBytes = fi.Length,
                        LastModified = fi.LastWriteTime,
                        IconPath = FileTreeNode.GetIconPath(name, false),
                    });
                }
            }
            catch { }

            var sorted = new ObservableCollection<FileTreeNode>(
                result.OrderByDescending(n => n.IsFolder)
                      .ThenBy(n => n.Name, StringComparer.OrdinalIgnoreCase)
            );
            return sorted;
        }

        private async void TV_Expanding(TreeView sender, TreeViewExpandingEventArgs args)
        {
            if (args.Node.Content is FileTreeNode data && data.IsFolder)
            {
                if (args.Node.Children.Count > 0)
                {
                    // Children already loaded as TreeViewNodes; just ensure cache is populated for deeper nodes
                    foreach (var childTvn in args.Node.Children)
                    {
                        if (childTvn.Content is FileTreeNode childData && childData.IsFolder && childData.Children.Count == 0 && !childData.IsLeaf)
                        {
                            childData.Children = await Task.Run(() => ScanFolder(childData.FullPath));
                        }
                    }
                    return;
                }

                // Reuse cached data.Children if available, otherwise scan disk
                ObservableCollection<FileTreeNode> children;
                if (data.Children.Count > 0)
                    children = data.Children;
                else
                    children = await Task.Run(() => ScanFolder(data.FullPath));

                foreach (var child in children)
                {
                    var childTvn = new TreeViewNode
                    {
                        Content = child,
                        HasUnrealizedChildren = child.IsFolder && !child.IsLeaf,
                    };
                    args.Node.Children.Add(childTvn);
                }
            }
        }

        private void NavigateToFolder(FileTreeNode folder)
        {
            // Push current path to back stack
            if (!string.IsNullOrEmpty(_currentPath))
                _backStack.Push(_currentPath);
            _forwardStack.Clear();

            _currentPath = folder.FullPath;
            ShowFolderContents(folder);
        }

        private void TV_ItemInvoked(TreeView sender, TreeViewItemInvokedEventArgs args)
        {
            if (args.InvokedItem is TreeViewNode tvn && tvn.Content is FileTreeNode data)
            {
                if (data.IsFolder)
                {
                    NavigateToFolder(data);
                }
                else
                {
                    OpenFile(data);
                }
            }
        }

        private void ShowFolderContents(FileTreeNode folder)
        {
            BreadcrumbText.Text = folder.FullPath;
            try
            {
                var items = folder.Children.Count > 0
                    ? folder.Children
                    : ScanFolder(folder.FullPath);
                FileListView.ItemsSource = items;
                EmptyFolderText.Visibility = items.Count == 0 ? Visibility.Visible : Visibility.Collapsed;

                int fileCount = items.Count(f => !f.IsFolder);
                int folderCount = items.Count(f => f.IsFolder);
                long totalSize = items.Where(f => !f.IsFolder).Sum(f => f.SizeBytes);
                StatusItemCount.Text = $"{items.Count} mục • {FileTreeNode.FormatSize(totalSize)}";
                StatusFolderPath.Text = folder.FullPath;
            }
            catch
            {
                FileListView.ItemsSource = null;
                EmptyFolderText.Visibility = Visibility.Visible;
            }
        }

        private void FileList_DoubleTapped(object sender, DoubleTappedRoutedEventArgs e)
        {
            if (e.OriginalSource is FrameworkElement fe && fe.DataContext is FileTreeNode file)
            {
                if (file.IsFolder)
                {
                    var node = FindTreeNode(FolderTree.RootNodes, file.FullPath);
                    if (node != null)
                        FolderTree.Expand(node);
                    NavigateToFolder(file);
                }
                else
                {
                    OpenFile(file);
                }
            }
        }

        private void GoToParent()
        {
            if (string.IsNullOrEmpty(_currentPath)) return;

            // Block: không cho phép lên cao hơn folder công việc
            if (string.Equals(_currentPath.TrimEnd('\\'), _rootPath.TrimEnd('\\'),
                StringComparison.OrdinalIgnoreCase))
                return;

            var parent = Directory.GetParent(_currentPath);
            if (parent == null) return;

            var parentNode = FindTreeNode(FolderTree.RootNodes, parent.FullName);
            if (parentNode?.Content is FileTreeNode folder)
            {
                NavigateToFolder(folder);
            }
            else
            {
                // Parent not in tree (above root) — just show in list view
                _backStack.Push(_currentPath);
                _forwardStack.Clear();
                _currentPath = parent.FullName;
                var dummy = new FileTreeNode
                {
                    Name = parent.Name,
                    FullPath = parent.FullName,
                    IsFolder = true,
                    IsLeaf = !HasSubDirectories(parent.FullName),
                    IconPath = FileTreeNode.GetIconPath(parent.Name, true),
                };
                ShowFolderContents(dummy);
            }
        }

        private void GoBack()
        {
            if (_backStack.Count == 0) return;
            _forwardStack.Push(_currentPath);
            _currentPath = _backStack.Pop();
            ShowFolderContents(new FileTreeNode
            {
                Name = Path.GetFileName(_currentPath),
                FullPath = _currentPath,
                IsFolder = true,
            });
        }

        private void GoForward()
        {
            if (_forwardStack.Count == 0) return;
            _backStack.Push(_currentPath);
            _currentPath = _forwardStack.Pop();
            ShowFolderContents(new FileTreeNode
            {
                Name = Path.GetFileName(_currentPath),
                FullPath = _currentPath,
                IsFolder = true,
            });
        }

        private static readonly HashSet<string> ArchiveExtensions = new(StringComparer.OrdinalIgnoreCase)
            { ".zip", ".rar", ".7z", ".tar", ".gz", ".tgz" };

        private void FileList_RightTapped(object sender, RightTappedRoutedEventArgs e)
        {
            var element = e.OriginalSource as FrameworkElement;
            var file = element?.DataContext as FileTreeNode;
            if (file == null || file.IsFolder) return;

            string ext = Path.GetExtension(file.Name)?.ToLowerInvariant() ?? "";
            if (!ArchiveExtensions.Contains(ext)) return;

            var flyout = new MenuFlyout();
            var extractItem = new MenuFlyoutItem
            {
                Text = "Giải nén...",
                Icon = new FontIcon { Glyph = "\uE9C5", FontSize = 14 },
            };
            extractItem.Click += async (_, _) => await ExtractArchiveAsync(file);
            flyout.Items.Add(extractItem);
            flyout.ShowAt(element, e.GetPosition(element));
        }

        private async Task ExtractArchiveAsync(FileTreeNode archive)
        {
            string ext = Path.GetExtension(archive.Name)?.ToLowerInvariant() ?? "";
            string destDir = Path.Combine(
                Path.GetDirectoryName(archive.FullPath) ?? "",
                Path.GetFileNameWithoutExtension(archive.Name));

            try
            {
                StatusItemCount.Text = $"Đang giải nén {archive.Name}...";

                if (ext == ".zip")
                {
                    ZipFile.ExtractToDirectory(archive.FullPath, destDir);
                }
                else
                {
                    // Use 7-Zip CLI for non-zip archives
                    string? sevenZipPath = FindSevenZip();
                    if (sevenZipPath == null)
                    {
                        await ShowDialog("Giải nén",
                            $"Không tìm thấy 7-Zip. Hãy cài đặt 7-Zip (https://7-zip.org) để giải nén file .{ext}.",
                            "Đóng");
                        return;
                    }
                    Directory.CreateDirectory(destDir);
                    var psi = new ProcessStartInfo
                    {
                        FileName = sevenZipPath,
                        Arguments = $"x \"{archive.FullPath}\" -o\"{destDir}\" -y",
                        UseShellExecute = false,
                        CreateNoWindow = true,
                        RedirectStandardOutput = true,
                        RedirectStandardError = true,
                    };
                    using var proc = Process.Start(psi);
                    if (proc != null)
                    {
                        await proc.WaitForExitAsync();
                        if (proc.ExitCode != 0)
                        {
                            string err = await proc.StandardError.ReadToEndAsync();
                            throw new Exception($"7-Zip lỗi (mã {proc.ExitCode}): {err}");
                        }
                    }
                }

                await ShowDialog("Giải nén", $"Giải nén {archive.Name} thành công!", "OK");
                await RefreshCurrentFolderAsync();
            }
            catch (Exception ex)
            {
                await ShowDialog("Lỗi giải nén", $"{ex.Message}", "Đóng");
            }
            finally
            {
                // StatusItemCount already updated by RefreshCurrentFolderAsync
            }
        }

        private static string? FindSevenZip()
        {
            string[] candidates =
            {
                Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "7-Zip", "7z.exe"),
                Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86), "7-Zip", "7z.exe"),
            };
            foreach (var path in candidates)
                if (File.Exists(path)) return path;
            return null;
        }

        private static void TryDeleteFile(string path)
        {
            try { if (File.Exists(path)) File.Delete(path); } catch { }
        }

        private async Task ShowDialog(string title, string content, string closeButton)
        {
            var dialog = new ContentDialog
            {
                Title = title,
                Content = content,
                CloseButtonText = closeButton,
                XamlRoot = this.XamlRoot,
            };
            await dialog.ShowAsync();
        }

        private async Task RefreshCurrentFolderAsync()
        {
            if (string.IsNullOrEmpty(_currentPath) || !Directory.Exists(_currentPath)) return;

            var items = await Task.Run(() => ScanFolder(_currentPath));
            FileListView.ItemsSource = items;
            EmptyFolderText.Visibility = items.Count == 0 ? Visibility.Visible : Visibility.Collapsed;

            // Update TreeView node for the current folder (reflect new subfolders after extract)
            var node = FindTreeNode(FolderTree.RootNodes, _currentPath);
            if (node != null)
            {
                node.Children.Clear();
                foreach (var child in items)
                {
                    node.Children.Add(new TreeViewNode
                    {
                        Content = child,
                        HasUnrealizedChildren = child.IsFolder && !child.IsLeaf,
                    });
                }
                bool hasSubFolder = items.Any(c => c.IsFolder);
                node.HasUnrealizedChildren = hasSubFolder;
            }
        }

        private TreeViewNode? FindTreeNode(System.Collections.Generic.IList<TreeViewNode> nodes, string fullPath)
        {
            foreach (var node in nodes)
            {
                if (node.Content is FileTreeNode data && data.FullPath == fullPath)
                    return node;
                if (node.Children.Count > 0)
                {
                    var found = FindTreeNode(node.Children, fullPath);
                    if (found != null) return found;
                }
            }
            return null;
        }

        private static void OpenFile(FileTreeNode file)
        {
            try
            {
                if (File.Exists(file.FullPath))
                {
                    Process.Start(new ProcessStartInfo
                    {
                        FileName = file.FullPath,
                        UseShellExecute = true,
                    });
                }
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"[FileExplorer] Lỗi mở file: {ex.Message}");
            }
        }

        private void FileListView_DragOver(object sender, DragEventArgs e)
        {
            if (e.DataView.Contains(Windows.ApplicationModel.DataTransfer.StandardDataFormats.StorageItems))
            {
                e.AcceptedOperation = Windows.ApplicationModel.DataTransfer.DataPackageOperation.Copy;
                e.DragUIOverride.Caption = "Sao chép vào thư mục hồ sơ";
                e.DragUIOverride.IsCaptionVisible = true;
                e.DragUIOverride.IsContentVisible = true;
                e.DragUIOverride.IsGlyphVisible = true;
            }
        }

        private async void FileListView_Drop(object sender, DragEventArgs e)
        {
            if (e.DataView.Contains(Windows.ApplicationModel.DataTransfer.StandardDataFormats.StorageItems))
            {
                var deferral = e.GetDeferral();
                try
                {
                    var items = await e.DataView.GetStorageItemsAsync();
                    if (items != null && items.Count > 0 && !string.IsNullOrEmpty(_currentPath) && Directory.Exists(_currentPath))
                    {
                        foreach (var item in items)
                        {
                            string sourcePath = item.Path;
                            if (string.IsNullOrEmpty(sourcePath)) continue;

                            string destPath = Path.Combine(_currentPath, item.Name);

                            if (File.Exists(sourcePath))
                            {
                                File.Copy(sourcePath, destPath, true);
                                Debug.WriteLine($"[FileExplorer] Drag & Drop: Copied file {sourcePath} to {destPath}");
                            }
                            else if (Directory.Exists(sourcePath))
                            {
                                CopyDirectoryRecursively(sourcePath, destPath);
                                Debug.WriteLine($"[FileExplorer] Drag & Drop: Copied folder {sourcePath} to {destPath}");
                            }
                        }

                        await RefreshCurrentFolderAsync();
                    }
                }
                catch (Exception ex)
                {
                    Debug.WriteLine($"[FileExplorer] Lỗi xử lý kéo thả file: {ex.Message}");
                }
                finally
                {
                    deferral.Complete();
                }
            }
        }

        private void CopyDirectoryRecursively(string sourceDir, string destDir)
        {
            Directory.CreateDirectory(destDir);
            foreach (string file in Directory.GetFiles(sourceDir))
            {
                string destFile = Path.Combine(destDir, Path.GetFileName(file));
                File.Copy(file, destFile, true);
            }
            foreach (string subDir in Directory.GetDirectories(sourceDir))
            {
                string destSubDir = Path.Combine(destDir, Path.GetFileName(subDir));
                CopyDirectoryRecursively(subDir, destSubDir);
            }
        }

        private void OnHomeClick(object sender, RoutedEventArgs e)
        {
            if (Frame.CanGoBack)
                Frame.GoBack();
            else
                Frame.Navigate(typeof(TaskListPage));
        }

        private async void OnOpenFolderClick(object sender, RoutedEventArgs e)
        {
            if (string.IsNullOrEmpty(_rootPath))
                return;

            if (Directory.Exists(_rootPath))
            {
                try
                {
                    Process.Start(new ProcessStartInfo
                    {
                        FileName = "explorer.exe",
                        Arguments = $"\"{_rootPath}\"",
                        UseShellExecute = true,
                    });
                }
                catch (Exception ex)
                {
                    Debug.WriteLine($"[FileExplorer] Lỗi mở Explorer: {ex.Message}");
                }
            }
            else
            {
                var dialog = new ContentDialog
                {
                    Title = "Thư mục không tồn tại",
                    Content = $"Thư mục không tìm thấy tại:\n{_rootPath}\n\nNguyên nhân: thư mục có thể đã bị xóa hoặc di chuyển.",
                    PrimaryButtonText = "Tạo lại thư mục",
                    CloseButtonText = "OK",
                    XamlRoot = this.XamlRoot
                };
                if (await dialog.ShowAsync() == ContentDialogResult.Primary)
                {
                    try
                    {
                        Directory.CreateDirectory(_rootPath);
                        Process.Start(new ProcessStartInfo
                        {
                            FileName = "explorer.exe",
                            Arguments = $"\"{_rootPath}\"",
                            UseShellExecute = true,
                        });
                    }
                    catch (Exception ex)
                    {
                        Debug.WriteLine($"[FileExplorer] Lỗi tạo thư mục: {ex.Message}");
                    }
                }
            }
        }
    }

    public class DateFormatConverter : Microsoft.UI.Xaml.Data.IValueConverter
    {
        public object Convert(object value, Type targetType, object parameter, string language)
        {
            if (value is DateTime dt)
            {
                if (dt.Date == DateTime.Today)
                    return $"Hôm nay, {dt:HH:mm}";
                if (dt.Year == DateTime.Today.Year)
                    return dt.ToString("dd/MM, HH:mm");
                return dt.ToString("dd/MM/yyyy, HH:mm");
            }
            return "";
        }

        public object ConvertBack(object value, Type targetType, object parameter, string language)
        {
            throw new NotImplementedException();
        }
    }
}
