using CommunityToolkit.Mvvm.Input;
using CommunityToolkit.Mvvm.Messaging;
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Input;
using TaskApp_WinUI3.Models;
using TaskApp_WinUI3.Services;
using TaskApp_WinUI3.Messages;
using TaskApp_WinUI3.Helpers;

namespace TaskApp_WinUI3.ViewModels
{
    public class TaskListViewModel
    {
        private readonly ApiService _apiService = new();

        public List<TaskItem> AllTasks { get; private set; } = new();

        // Dùng { get; } để đảm bảo UI không thể thay thế cả list bằng list mới
        public ObservableCollection<TaskItem> Tasks { get; } = new();

        // Command an toàn hơn với biểu thức Lambda
        public ICommand OpenFolderCommand { get; }

        public TaskListViewModel()
        {
            // Khởi tạo Command với lambda để đảm bảo luôn nhận tham số TaskItem
            OpenFolderCommand = new RelayCommand<TaskItem>(task =>
            {
                if (task != null)
                    FolderService.OpenOneDriveFolder(task);
            });

            // Đăng ký nhận tin nhắn cập nhật thư mục từ SettingsPage
            WeakReferenceMessenger.Default.Register<FoldersUpdatedMessage>(this, (r, m) =>
            {
                UpdateTaskPaths(m.Value);
            });
        }

        public bool IsOffline { get; private set; }

        public async Task LoadTasksAsync()
        {
            try
            {
                var data = await _apiService.GetTasksAsync();
                IsOffline = _apiService.IsOffline;
                AllTasks = new List<TaskItem>(data ?? new List<TaskItem>());
                ApplyFilter("all");

                // Tự động gán đường dẫn pre-calculated khi load xong
                UpdateTaskPaths(SettingsService.GetScannedFolders());
            }
            catch (Exception ex)
            {
                IsOffline = true;
                System.Diagnostics.Debug.WriteLine($"[LỖI API] {ex.Message}");
            }
        }

        public void ApplyFilter(string filterType)
        {
            var filtered = filterType switch
            {
                "doing" => AllTasks.Where(t => t.Status == "doing"),
                "sent" => AllTasks.Where(t => t.Status == "sent"),
                "done" => AllTasks.Where(t => t.Status == "done"),
                _ => AllTasks
            };

            Tasks.Clear();
            foreach (var item in filtered)
            {
                Tasks.Add(item);
            }
        }

        // Logic cũ bạn vẫn dùng để gọi nhanh từ code-behind
        public void OpenOneDriveFolder(TaskItem task)
        {
            FolderService.OpenOneDriveFolder(task);
        }

        /// <summary>
        /// Thực hiện lọc và cập nhật đường dẫn cục bộ CalculatedLocalPath cho từng TaskItem
        /// </summary>
        public void UpdateTaskPaths(Dictionary<string, string> folderMappings)
        {
            var (admin, userSettings) = SettingsService.LoadSettings();
            string localRoot = userSettings.LocalRootPath;
            string userEmail = userSettings.UserEmail;
            string currentUser = ConfigLoader.CurrentUser;

            // 1. Cập nhật AllTasks
            foreach (var task in AllTasks)
            {
                // Kiểm tra điều kiện sở hữu/hiển thị:
                // Đối chiếu Author của Task với tên User (đăng nhập) hoặc Email
                bool isOwner = string.Equals(task.Author, currentUser, StringComparison.OrdinalIgnoreCase) ||
                               (!string.IsNullOrEmpty(userEmail) && userEmail.StartsWith(task.Author, StringComparison.OrdinalIgnoreCase)) ||
                               (!string.IsNullOrEmpty(userEmail) && userEmail.Contains(task.Author, StringComparison.OrdinalIgnoreCase));

                if (isOwner)
                {
                    if (folderMappings.TryGetValue(task.Folder, out string? calculatedPath) && !string.IsNullOrEmpty(calculatedPath))
                    {
                        task.CalculatedLocalPath = calculatedPath;
                    }
                    else if (!string.IsNullOrEmpty(localRoot))
                    {
                        // Dự phòng ghép thủ công chèn thêm subfolder Năm [Year] ở giữa
                        task.CalculatedLocalPath = System.IO.Path.Combine(localRoot, "Năm " + task.Year.ToString(), task.Folder);
                    }
                }
                else
                {
                    task.CalculatedLocalPath = string.Empty; // Reset nếu không thuộc quyền
                }
            }

            // 2. Đồng bộ các Task đang hiển thị trên UI (ObservableCollection)
            foreach (var task in Tasks)
            {
                var matchingTask = AllTasks.FirstOrDefault(t => t.Id == task.Id && t.Year == task.Year);
                if (matchingTask != null)
                {
                    task.CalculatedLocalPath = matchingTask.CalculatedLocalPath;
                }
            }
        }
    }
}