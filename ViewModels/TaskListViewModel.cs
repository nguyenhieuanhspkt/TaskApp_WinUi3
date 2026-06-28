using CommunityToolkit.Mvvm.Input;
using CommunityToolkit.Mvvm.Messaging;
using Microsoft.UI.Dispatching;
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
        private TaskService? _taskService;
        private DispatcherQueue? _dispatcherQueue;
        private Microsoft.UI.Xaml.Controls.Frame? _frame;

        public ApiService ApiService => _apiService;
        public TaskService? TaskService => _taskService;

        public List<TaskItem> AllTasks { get; private set; } = new();

        public ObservableCollection<TaskItem> Tasks { get; } = new();

        public int TotalCount => AllTasks.Count;
        public int DoingCount => AllTasks.Count(t => t.Status == "doing");
        public int DoneCount => AllTasks.Count(t => t.Status == "done");
        public int OverdueCount
        {
            get
            {
                if (_taskService == null) return 0;
                return _taskService.FilterTasks(AllTasks, status: "overdue").Count;
            }
        }
        public int FilteredCount => Tasks.Count;

        public ICommand OpenFolderCommand { get; }

        public string CurrentFilter { get; set; } = "all";
        public string SearchQuery { get; set; } = string.Empty;
        public string SelectedMonth { get; set; } = "Tất cả";
        public string SelectedYear { get; set; } = "Tất cả";

        public TaskListViewModel()
        {
            OpenFolderCommand = new RelayCommand<TaskItem>(task =>
            {
                if (task != null)
                    FolderService.OpenOneDriveFolder(task);
            });

            WeakReferenceMessenger.Default.Register<FoldersUpdatedMessage>(this, (r, m) =>
            {
                UpdateTaskPaths(m.Value);
            });
        }

        public void Initialize(string currentUser, int currentYear,
            DispatcherQueue? dispatcherQueue = null,
            Microsoft.UI.Xaml.Controls.Frame? frame = null)
        {
            _taskService = new TaskService(_apiService, currentUser, currentYear);
            _dispatcherQueue = dispatcherQueue;
            _frame = frame;
        }

        private DispatcherQueueTimer? _autoRefreshTimer;

        public void StartAutoRefresh(int intervalMs = 200000)
        {
            if (_dispatcherQueue == null) return;
            _autoRefreshTimer = _dispatcherQueue.CreateTimer();
            _autoRefreshTimer.Interval = TimeSpan.FromMilliseconds(intervalMs);
            _autoRefreshTimer.Tick += async (s, e) => await LoadTasksAsync();
            _autoRefreshTimer.Start();
        }

        public void StopAutoRefresh()
        {
            _autoRefreshTimer?.Stop();
        }

        public bool IsAdmin => _taskService?.IsAdmin ?? false;

        public bool CanModify(TaskItem task) => _taskService?.CanModify(task) ?? false;

        public bool CanAccessFolder(TaskItem task) => _taskService?.CanAccessFolder(task) ?? false;

        public async Task<(bool Success, string Error)> CreateTaskAsync(TaskItem newTask)
            => await CreateTaskAsync(newTask.Title, newTask.Category, newTask.GroupId,
                newTask.StartDate, newTask.DueDate, newTask.Deadline);

        public async Task<(bool Success, string Error)> CreateTaskAsync(string title, string category, string groupId,
            string startDate, string dueDate, string deadline, string? targetUser = null)
        {
            if (_taskService == null) return (false, "Service chưa được khởi tạo.");

            var (success, _, error) = await _taskService.CreateTaskAsync(
                title, category, groupId, startDate, dueDate, deadline, targetUser);

            if (success)
            {
                await LoadTasksAsync();
            }
            return (success, error);
        }

        public async Task<bool> UpdateTaskAsync(TaskItem task)
        {
            _apiService.InvalidateCache();
            bool success = await _apiService.UpdateTaskAsync(task);
            if (success)
            {
                await LoadTasksAsync();
            }
            return success;
        }

        public async Task<bool> DeleteTaskAsync(TaskItem task)
        {
            if (_taskService == null) return false;

            var (success, _) = await _taskService.DeleteTaskAsync(task);
            if (success)
            {
                _apiService.InvalidateCache();
                await LoadTasksAsync();
            }
            return success;
        }

        public async Task LoadTasksAsync()
        {
            try
            {
                var data = await _apiService.GetTasksAsync();
                AllTasks = new List<TaskItem>(data ?? new List<TaskItem>());
                ApplyFilter(CurrentFilter);
                UpdateTaskPaths(SettingsService.GetScannedFolders());
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"[LỖI API] {ex.Message}");
            }
        }

        public void ApplyFilter(string filterType)
        {
            CurrentFilter = filterType;
            FilterAndSearchTasks();
        }

        public void SearchTasks(string query)
        {
            SearchQuery = query ?? string.Empty;
            FilterAndSearchTasks();
        }

        public void SetMonthFilter(string month)
        {
            SelectedMonth = month;
            FilterAndSearchTasks();
        }

        public void SetYearFilter(string year)
        {
            SelectedYear = year;
            FilterAndSearchTasks();
        }

        private void FilterAndSearchTasks()
        {
            if (_taskService == null) return;

            var filtered = _taskService.FilterTasks(AllTasks, SearchQuery, CurrentFilter == "all" ? "" : CurrentFilter,
                SelectedMonth, SelectedYear);

            var (_, userSettings) = SettingsService.LoadSettings();
            string userEmail = userSettings.UserEmail;
            string currentUser = ConfigLoader.CurrentUser;

            if (!IsAdmin)
            {
                filtered = filtered.Where(task => IsUserOwnerOfTask(task.Author, currentUser, userEmail, false)).ToList();
            }

            Tasks.Clear();
            int index = 0;
            foreach (var item in filtered)
            {
                try
                {
                    Tasks.Add(item);
                }
                catch (Exception ex)
                {
                    System.Diagnostics.Debug.WriteLine($"[LỖI] Không thể thêm task #{item.Id} (index={index}): {ex.Message}");
                }
                index++;
            }
        }

        public void OpenOneDriveFolder(TaskItem task)
        {
            FolderService.OpenOneDriveFolder(task);
        }

        public void UpdateTaskPaths(Dictionary<string, string> folderMappings)
        {
            var (admin, userSettings) = SettingsService.LoadSettings();
            string localRoot = userSettings.LocalRootPath;
            string privateRoot = userSettings.PrivateRootPath;
            string userEmail = userSettings.UserEmail;
            string currentUser = ConfigLoader.CurrentUser;

            foreach (var task in AllTasks)
            {
                bool isOwner = IsUserOwnerOfTask(task.Author, currentUser, userEmail, IsAdmin);

                if (isOwner)
                {
                    if (task.IsPrivate && !string.IsNullOrEmpty(task.TargetUser) && !string.IsNullOrEmpty(privateRoot))
                    {
                        string? privateName = ConfigLoader.GetPrivateNameForUser(task.TargetUser);
                        if (!string.IsNullOrEmpty(privateName))
                        {
                            task.CalculatedLocalPath = System.IO.Path.Combine(
                                privateRoot, "Năm " + task.Year.ToString(), privateName, task.Folder);
                            continue;
                        }
                    }

                    if (folderMappings.TryGetValue(task.Folder, out string? calculatedPath) && !string.IsNullOrEmpty(calculatedPath))
                    {
                        task.CalculatedLocalPath = calculatedPath;
                    }
                    else if (!string.IsNullOrEmpty(localRoot))
                    {
                        task.CalculatedLocalPath = System.IO.Path.Combine(localRoot, "Năm " + task.Year.ToString(), task.Folder);
                    }
                }
                else
                {
                    task.CalculatedLocalPath = string.Empty;
                }
            }

            foreach (var task in Tasks)
            {
                var matchingTask = AllTasks.FirstOrDefault(t => t.Id == task.Id && t.Year == task.Year);
                if (matchingTask != null)
                {
                    task.CalculatedLocalPath = matchingTask.CalculatedLocalPath;
                }
            }
        }

        public static bool IsUserOwnerOfTask(string taskAuthor, string currentUser, string userEmail, bool isAdmin)
        {
            if (isAdmin) return true;
            if (string.IsNullOrEmpty(taskAuthor)) return false;

            if (string.Equals(taskAuthor, currentUser, StringComparison.OrdinalIgnoreCase)) return true;

            if (!string.IsNullOrEmpty(userEmail) && 
                (userEmail.StartsWith(taskAuthor, StringComparison.OrdinalIgnoreCase) || 
                 userEmail.Contains(taskAuthor, StringComparison.OrdinalIgnoreCase)))
            {
                return true;
            }

            if (string.Equals(currentUser, "Chinvn", StringComparison.OrdinalIgnoreCase))
            {
                if (string.Equals(taskAuthor, "Admins", StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(taskAuthor, "admins", StringComparison.OrdinalIgnoreCase))
                    return true;
            }

            if (string.Equals(currentUser, "Kietnht", StringComparison.OrdinalIgnoreCase))
            {
                if (string.Equals(taskAuthor, "tuank", StringComparison.OrdinalIgnoreCase))
                    return true;
            }

            if (string.Equals(currentUser, "hieuna_3", StringComparison.OrdinalIgnoreCase))
            {
                if (string.Equals(taskAuthor, "ADMIN", StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(taskAuthor, "admin", StringComparison.OrdinalIgnoreCase))
                    return true;
            }

            return false;
        }

        public static string GetDatabaseAuthorForUser(string username)
        {
            if (string.IsNullOrEmpty(username)) return string.Empty;

            if (string.Equals(username, "Chinvn", StringComparison.OrdinalIgnoreCase))
                return "admins";
            if (string.Equals(username, "Kietnht", StringComparison.OrdinalIgnoreCase))
                return "tuank";
            if (string.Equals(username, "hieuna_3", StringComparison.OrdinalIgnoreCase))
                return "hieuna_3";
            if (string.Equals(username, "tuank", StringComparison.OrdinalIgnoreCase))
                return "tuank";

            return username;
        }
    }
}