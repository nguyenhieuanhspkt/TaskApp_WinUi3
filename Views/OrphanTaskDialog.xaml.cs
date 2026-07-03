using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using TaskApp_WinUI3.Models;

namespace TaskApp_WinUI3.Views
{
    public sealed partial class OrphanTaskDialog : ContentDialog
    {
        private readonly Action<OrphanTaskInfo>? _onRecycle;
        private readonly Action<OrphanTaskInfo>? _onRecreate;
        private readonly Func<OrphanTaskInfo, Task<bool>>? _onDelete;
        private readonly Func<OrphanTaskInfo, Task<bool>>? _onRecreateTask;

        private readonly ObservableCollection<OrphanTaskInfo> _taskErrorsCollection;
        private readonly ObservableCollection<OrphanTaskInfo> _folderErrorsCollection;

        public OrphanTaskDialog(
            List<OrphanTaskInfo> orphans,
            Action<OrphanTaskInfo>? onRecycle = null,
            Action<OrphanTaskInfo>? onRecreate = null,
            Func<OrphanTaskInfo, Task<bool>>? onDelete = null,
            Func<OrphanTaskInfo, Task<bool>>? onRecreateTask = null)
        {
            InitializeComponent();
            _onRecycle = onRecycle;
            _onRecreate = onRecreate;
            _onDelete = onDelete;
            _onRecreateTask = onRecreateTask;

            var taskErrors = orphans.Where(o => o.IssueType == "missing_folder" || o.IssueType == "no_access").ToList();
            var folderErrors = orphans.Where(o => o.IssueType == "orphan_folder").ToList();

            _taskErrorsCollection = new ObservableCollection<OrphanTaskInfo>(taskErrors);
            _folderErrorsCollection = new ObservableCollection<OrphanTaskInfo>(folderErrors);

            UpdateHeaders();

            TaskErrorsList.ItemsSource = _taskErrorsCollection;
            FolderErrorsList.ItemsSource = _folderErrorsCollection;
        }

        private void UpdateHeaders()
        {
            int total = _taskErrorsCollection.Count + _folderErrorsCollection.Count;
            TitleText.Text = $"Quản lý dữ liệu lỗi (Tổng cộng: {total})";
            TaskErrorsTab.Header = $"Task lỗi ({_taskErrorsCollection.Count})";
            FolderErrorsTab.Header = $"Folder lỗi ({_folderErrorsCollection.Count})";
        }

        private void OnRecycleClick(object sender, RoutedEventArgs e)
        {
            if (sender is Button btn && btn.Tag is OrphanTaskInfo orphan)
            {
                _onRecycle?.Invoke(orphan);
            }
        }

        private void OnRecreateClick(object sender, RoutedEventArgs e)
        {
            if (sender is Button btn && btn.Tag is OrphanTaskInfo orphan)
            {
                _onRecreate?.Invoke(orphan);
                
                // Khi tạo lại thư mục thành công, xóa nó ra khỏi danh sách lỗi
                if (_taskErrorsCollection.Contains(orphan))
                {
                    _taskErrorsCollection.Remove(orphan);
                    UpdateHeaders();
                }
            }
        }

        private async void OnDeleteClick(object sender, RoutedEventArgs e)
        {
            if (sender is Button btn && btn.Tag is OrphanTaskInfo orphan)
            {
                btn.IsEnabled = false;
                try
                {
                    if (_onDelete != null)
                    {
                        bool success = await _onDelete(orphan);
                        if (success)
                        {
                            if (_taskErrorsCollection.Contains(orphan))
                            {
                                _taskErrorsCollection.Remove(orphan);
                            }
                            else if (_folderErrorsCollection.Contains(orphan))
                            {
                                _folderErrorsCollection.Remove(orphan);
                            }
                            UpdateHeaders();
                        }
                    }
                }
                finally
                {
                    btn.IsEnabled = true;
                }
            }
        }

        private async void OnRecreateTaskClick(object sender, RoutedEventArgs e)
        {
            if (sender is Button btn && btn.Tag is OrphanTaskInfo orphan)
            {
                btn.IsEnabled = false;
                try
                {
                    if (_onRecreateTask != null)
                    {
                        bool success = await _onRecreateTask(orphan);
                        if (success)
                        {
                            if (_folderErrorsCollection.Contains(orphan))
                            {
                                _folderErrorsCollection.Remove(orphan);
                                UpdateHeaders();
                            }
                        }
                    }
                }
                finally
                {
                    btn.IsEnabled = true;
                }
            }
        }

        private async void OnOpenFolderClick(object sender, RoutedEventArgs e)
        {
            if (sender is Button btn && btn.Tag is OrphanTaskInfo orphan)
            {
                string path = orphan.FolderPath;
                if (string.IsNullOrEmpty(path)) return;

                if (Directory.Exists(path))
                {
                    try
                    {
                        Process.Start(new ProcessStartInfo { FileName = path, UseShellExecute = true });
                    }
                    catch (Exception ex)
                    {
                        Debug.WriteLine($"[OrphanTaskDialog] Không thể mở thư mục: {ex.Message}");
                    }
                }
                else
                {
                    var dialog = new ContentDialog
                    {
                        Title = "Thư mục không tồn tại",
                        Content = $"Thư mục không tìm thấy tại:\n{path}",
                        PrimaryButtonText = "Tạo lại thư mục",
                        CloseButtonText = "OK",
                        XamlRoot = this.XamlRoot
                    };
                    if (await dialog.ShowAsync() == ContentDialogResult.Primary)
                    {
                        try
                        {
                            Directory.CreateDirectory(path);
                            Process.Start(new ProcessStartInfo { FileName = path, UseShellExecute = true });
                        }
                        catch (Exception ex)
                        {
                            Debug.WriteLine($"[OrphanTaskDialog] Lỗi tạo thư mục: {ex.Message}");
                        }
                    }
                }
            }
        }
    }
}
