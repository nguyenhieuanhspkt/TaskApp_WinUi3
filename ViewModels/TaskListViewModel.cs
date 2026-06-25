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

        public ApiService ApiService => _apiService;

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

        /// <summary>
        /// Tạo mới một Task và lưu lên Cloud (SharePoint List).
        /// </summary>
        public async Task<bool> CreateTaskAsync(TaskItem newTask)
        {
            // Thiết lập năm mặc định là năm hiện tại nếu chưa gán
            if (newTask.Year == 0)
            {
                newTask.Year = DateTime.Now.Year;
            }

            // Gán Author mặc định từ cấu hình hiện tại (có ánh xạ sang định dạng CSDL cũ nếu cần)
            if (string.IsNullOrEmpty(newTask.Author))
            {
                newTask.Author = GetDatabaseAuthorForUser(ConfigLoader.CurrentUser);
            }

            bool success = await _apiService.CreateTaskAsync(newTask);
            if (success)
            {
                AllTasks.Insert(0, newTask);
                
                // Đồng bộ đường dẫn cho task vừa tạo
                var folders = SettingsService.GetScannedFolders();
                UpdateTaskPaths(folders);
                
                ApplyFilter("all");
            }
            return success;
        }

        /// <summary>
        /// Cập nhật Task trên Cloud (SharePoint List).
        /// </summary>
        public async Task<bool> UpdateTaskAsync(TaskItem task)
        {
            bool success = await _apiService.UpdateTaskAsync(task);
            if (success)
            {
                // Đồng bộ lại đường dẫn local của task đề phòng trường hợp folder thay đổi
                var folders = SettingsService.GetScannedFolders();
                UpdateTaskPaths(folders);
            }
            return success;
        }

        /// <summary>
        /// Xóa Task trên Cloud (SharePoint List).
        /// </summary>
        public async Task<bool> DeleteTaskAsync(TaskItem task)
        {
            bool success = await _apiService.DeleteTaskAsync(task);
            if (success)
            {
                AllTasks.Remove(task);
                Tasks.Remove(task);

                // Rename OneDrive folder on Cloud
                try
                {
                    await _apiService.RenameFolderOnDeleteAsync(task.Folder, task.Year);
                }
                catch (Exception ex)
                {
                    System.Diagnostics.Debug.WriteLine($"[TaskListViewModel] Lỗi đổi tên thư mục khi xóa: {ex.Message}");
                }
            }
            return success;
        }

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

        private string _currentFilter = "all";
        private string _searchQuery = string.Empty;

        public void ApplyFilter(string filterType)
        {
            _currentFilter = filterType;
            FilterAndSearchTasks();
        }

        public void SearchTasks(string query)
        {
            _searchQuery = query ?? string.Empty;
            FilterAndSearchTasks();
        }

        private void FilterAndSearchTasks()
        {
            var (admin, userSettings) = SettingsService.LoadSettings();
            string userEmail = userSettings.UserEmail;
            string currentUser = ConfigLoader.CurrentUser;
            bool isAdmin = string.Equals(currentUser, "hieuna_3", StringComparison.OrdinalIgnoreCase) ||
                           currentUser.StartsWith("hieuna", StringComparison.OrdinalIgnoreCase) ||
                           (!string.IsNullOrEmpty(userEmail) && userEmail.StartsWith("hieuna", StringComparison.OrdinalIgnoreCase));

            // 1. Lọc theo trạng thái
            var filtered = _currentFilter switch
            {
                "doing" => AllTasks.Where(t => t.Status == "doing"),
                "sent" => AllTasks.Where(t => t.Status == "sent"),
                "done" => AllTasks.Where(t => t.Status == "done"),
                _ => AllTasks
            };

            // 2. Lọc theo quyền sở hữu HOẶC theo kết quả tìm kiếm
            if (!isAdmin)
            {
                if (string.IsNullOrWhiteSpace(_searchQuery))
                {
                    // Trạng thái bình thường: Chỉ hiển thị task của chính mình (áp dụng quy tắc ánh xạ cũ/mới)
                    filtered = filtered.Where(task => IsUserOwnerOfTask(task.Author, currentUser, userEmail, false));
                }
                else
                {
                    // Khi tìm kiếm: Cho phép tìm trên toàn bộ cơ sở dữ liệu
                    filtered = filtered.Where(task =>
                        (task.Title != null && task.Title.Contains(_searchQuery, StringComparison.OrdinalIgnoreCase)) ||
                        (task.Folder != null && task.Folder.Contains(_searchQuery, StringComparison.OrdinalIgnoreCase)) ||
                        (task.Category != null && task.Category.Contains(_searchQuery, StringComparison.OrdinalIgnoreCase)) ||
                        (task.Author != null && task.Author.Contains(_searchQuery, StringComparison.OrdinalIgnoreCase))
                    );
                }
            }
            else
            {
                // Đối với Admin: Luôn thấy tất cả, và chỉ lọc theo từ khóa tìm kiếm (nếu có)
                if (!string.IsNullOrWhiteSpace(_searchQuery))
                {
                    filtered = filtered.Where(task =>
                        (task.Title != null && task.Title.Contains(_searchQuery, StringComparison.OrdinalIgnoreCase)) ||
                        (task.Folder != null && task.Folder.Contains(_searchQuery, StringComparison.OrdinalIgnoreCase)) ||
                        (task.Category != null && task.Category.Contains(_searchQuery, StringComparison.OrdinalIgnoreCase)) ||
                        (task.Author != null && task.Author.Contains(_searchQuery, StringComparison.OrdinalIgnoreCase))
                    );
                }
            }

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
            bool isAdmin = string.Equals(currentUser, "hieuna_3", StringComparison.OrdinalIgnoreCase) ||
                           currentUser.StartsWith("hieuna", StringComparison.OrdinalIgnoreCase) ||
                           (!string.IsNullOrEmpty(userEmail) && userEmail.StartsWith("hieuna", StringComparison.OrdinalIgnoreCase));

            // 1. Cập nhật AllTasks
            foreach (var task in AllTasks)
            {
                // Kiểm tra điều kiện sở hữu/hiển thị:
                // Đối chiếu Author của Task với tên User (đăng nhập) hoặc Email hoặc là Admin
                bool isOwner = IsUserOwnerOfTask(task.Author, currentUser, userEmail, isAdmin);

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

        /// <summary>
        /// Kiểm tra quyền sở hữu của người dùng hiện tại đối với một hồ sơ (bao gồm ánh xạ cũ -> mới)
        /// </summary>
        public static bool IsUserOwnerOfTask(string taskAuthor, string currentUser, string userEmail, bool isAdmin)
        {
            if (isAdmin) return true;
            if (string.IsNullOrEmpty(taskAuthor)) return false;

            // 1. So khớp trực tiếp (không phân biệt hoa thường)
            if (string.Equals(taskAuthor, currentUser, StringComparison.OrdinalIgnoreCase)) return true;

            // 2. So khớp qua email
            if (!string.IsNullOrEmpty(userEmail) && 
                (userEmail.StartsWith(taskAuthor, StringComparison.OrdinalIgnoreCase) || 
                 userEmail.Contains(taskAuthor, StringComparison.OrdinalIgnoreCase)))
            {
                return true;
            }

            // 3. Ánh xạ đặc biệt (CSDL cũ -> CSDL mới)
            // - Chuyên viên Chinvn sở hữu các task của Admins / admins
            if (string.Equals(currentUser, "Chinvn", StringComparison.OrdinalIgnoreCase))
            {
                if (string.Equals(taskAuthor, "Admins", StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(taskAuthor, "admins", StringComparison.OrdinalIgnoreCase))
                {
                    return true;
                }
            }

            // - Chuyên viên Kietnht sở hữu các task của tuank
            if (string.Equals(currentUser, "Kietnht", StringComparison.OrdinalIgnoreCase))
            {
                if (string.Equals(taskAuthor, "tuank", StringComparison.OrdinalIgnoreCase))
                {
                    return true;
                }
            }

            // - Trưởng phòng hieuna_3 sở hữu các task của ADMIN / admin
            if (string.Equals(currentUser, "hieuna_3", StringComparison.OrdinalIgnoreCase))
            {
                if (string.Equals(taskAuthor, "ADMIN", StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(taskAuthor, "admin", StringComparison.OrdinalIgnoreCase))
                {
                    return true;
                }
            }

            return false;
        }

        /// <summary>
        /// Chuyển đổi tên tài khoản mới đăng nhập sang tên tác giả cũ để lưu vào database (giữ nguyên tính tương thích cũ)
        /// </summary>
        public static string GetDatabaseAuthorForUser(string username)
        {
            if (string.IsNullOrEmpty(username)) return string.Empty;

            // Chinvn sẽ lưu task với author là admins để kế thừa định dạng cũ
            if (string.Equals(username, "Chinvn", StringComparison.OrdinalIgnoreCase))
            {
                return "admins"; 
            }
            if (string.Equals(username, "Kietnht", StringComparison.OrdinalIgnoreCase))
            {
                return "tuank";
            }
            if (string.Equals(username, "hieuna_3", StringComparison.OrdinalIgnoreCase))
            {
                return "hieuna_3";
            }
            if (string.Equals(username, "tuank", StringComparison.OrdinalIgnoreCase))
            {
                return "tuank";
            }

            return username;
        }
    }
}