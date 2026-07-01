using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Diagnostics;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Input;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using TaskApp_WinUI3.Helpers;
using TaskApp_WinUI3.Models;
using TaskApp_WinUI3.Services;

namespace TaskApp_WinUI3.ViewModels
{
    public class RecentActivityViewModel : ObservableObject
    {
        private readonly IActivityService _activityService;
        private ApiService? _apiService;
        private GraphApiService? _graphApiService;

        public ObservableCollection<ActivityModel> Activities { get; } = new();

        private bool _isOffline = false;
        public bool IsOffline
        {
            get => _isOffline;
            set
            {
                if (SetProperty(ref _isOffline, value))
                {
                    OnPropertyChanged(nameof(IsOfflineVisibility));
                }
            }
        }

        public Microsoft.UI.Xaml.Visibility IsOfflineVisibility => IsOffline ? Microsoft.UI.Xaml.Visibility.Visible : Microsoft.UI.Xaml.Visibility.Collapsed;

        private bool _isEmptyState = false;
        public bool IsEmptyState
        {
            get => _isEmptyState;
            set
            {
                if (SetProperty(ref _isEmptyState, value))
                {
                    OnPropertyChanged(nameof(IsEmptyStateVisibility));
                }
            }
        }

        public Microsoft.UI.Xaml.Visibility IsEmptyStateVisibility => IsEmptyState ? Microsoft.UI.Xaml.Visibility.Visible : Microsoft.UI.Xaml.Visibility.Collapsed;

        public ICommand RefreshCommand { get; }

        public RecentActivityViewModel() : this(new ActivityService())
        {
        }

        public RecentActivityViewModel(IActivityService activityService)
        {
            _activityService = activityService;
            RefreshCommand = new AsyncRelayCommand(LoadActivitiesAsync);
        }

        public void Initialize(ApiService apiService, GraphApiService graphApiService)
        {
            _apiService = apiService;
            _graphApiService = graphApiService;
            _ = LoadActivitiesAsync();
        }

        private async Task LoadActivitiesAsync()
        {
            Debug.WriteLine("[RecentActivityViewModel] LoadActivitiesAsync bắt đầu...");
            if (_apiService == null)
            {
                Debug.WriteLine("[RecentActivityViewModel] ApiService chưa được khởi tạo. Hiển thị offline.");
                IsOffline = true;
                return;
            }

            string hostUrl = _apiService.HostBaseUrl;
            ApiMode mode = _apiService.CurrentMode;

            // Get all tasks to enforce privacy filtering and local scanning
            var tasks = await _apiService.GetTasksAsync();

            // Fetch activities from cloud/LAN
            var (list, offline) = await _activityService.GetRecentActivitiesAsync(hostUrl, mode, _graphApiService);
            IsOffline = offline;

            // Trong chế độ Standalone, quét thêm thư mục cục bộ (Local disk) để có hoạt động tức thời không trễ
            if (mode == ApiMode.Standalone)
            {
                try
                {
                    var localActivities = await _activityService.GetLocalActivitiesAsync(tasks);
                    
                    var existingKeys = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                    foreach (var act in list)
                    {
                        string key = $"{act.FolderName}_{act.ActionDescription}";
                        existingKeys.Add(key);
                    }
                    
                    foreach (var localAct in localActivities)
                    {
                        string key = $"{localAct.FolderName}_{localAct.ActionDescription}";
                        if (!existingKeys.Contains(key))
                        {
                            list.Add(localAct);
                            existingKeys.Add(key);
                        }
                    }
                    IsOffline = false; // Luôn hiển thị vì đã có hoạt động local
                }
                catch (Exception ex)
                {
                    Debug.WriteLine($"[RecentActivityViewModel] Lỗi gộp hoạt động local: {ex.Message}");
                }
            }

            Activities.Clear();
            if (!IsOffline)
            {
                string currentUser = ConfigLoader.CurrentUser;
                var limitDate = DateTime.Now.AddDays(-7);
                int filteredCount = 0;

                // Sort activities by timestamp descending
                var sortedList = list.OrderByDescending(a => a.Timestamp).ToList();

                foreach (var act in sortedList)
                {
                    Debug.WriteLine($"[RecentActivity] Processing fetched activity: '{act.ActionDescription}', folder: '{act.FolderName}', relativePath: '{act.RelativePath}', time: {act.Timestamp}");
                    GraphApiService.WriteDiagnosticLog($"[ViewModel] Processing fetched activity: '{act.ActionDescription}', folder: '{act.FolderName}', relativePath: '{act.RelativePath}', time: {act.Timestamp}");
                    
                    // Filter: Only keep activities within last 7 days
                    if (act.Timestamp < limitDate)
                    {
                        Debug.WriteLine($"[RecentActivity] SKIPPED: Activity '{act.ActionDescription}' is older than 7 days ({act.Timestamp} < {limitDate})");
                        GraphApiService.WriteDiagnosticLog($"[ViewModel] SKIPPED: Activity '{act.ActionDescription}' is older than 7 days ({act.Timestamp} < {limitDate})");
                        continue;
                    }

                    // Check if this activity belongs to a private/secret task
                    if (!string.IsNullOrEmpty(act.FolderName))
                    {
                        var task = tasks.FirstOrDefault(t => string.Equals(t.Folder, act.FolderName, StringComparison.OrdinalIgnoreCase));
                        if (task != null && task.IsActuallyPrivate)
                        {
                            // Privacy Filtering: Only show to Owner/Author or Hoangbh
                            bool isAuthorized = string.Equals(currentUser, task.Author, StringComparison.OrdinalIgnoreCase) || 
                                                string.Equals(currentUser, "Hoangbh", StringComparison.OrdinalIgnoreCase);
                            if (!isAuthorized)
                            {
                                filteredCount++;
                                continue; // Hide/Redact private activity
                            }
                        }
                    }

                    Activities.Add(act);
                }

                if (filteredCount > 0)
                {
                    Debug.WriteLine($"[RecentActivityViewModel] Privacy Filtering: Redacted {filteredCount} private activities from the feed.");
                }
            }

            IsEmptyState = !IsOffline && Activities.Count == 0;
            Debug.WriteLine($"[RecentActivityViewModel] LoadActivitiesAsync hoàn thành. IsOffline={IsOffline}, IsEmptyState={IsEmptyState}, Count={Activities.Count}");
        }

        public void OpenActivityFolder(ActivityModel activity)
        {
            try
            {
                string folderPath = "";

                if (!string.IsNullOrEmpty(activity.RelativePath))
                {
                    var (_, userSettings) = SettingsService.LoadSettings();
                    string localRoot = userSettings.LocalRootPath;
                    string privateRoot = userSettings.PrivateRootPath;

                    // Phân biệt thư mục mật (private) hay thường (public)
                    bool isPrivate = false;
                    string normalizedPath = activity.RelativePath.Replace('\\', '/');
                    string[] segments = normalizedPath.Split('/', StringSplitOptions.RemoveEmptyEntries);
                    
                    foreach (var segment in segments)
                    {
                        foreach (var item in ConfigLoader.AllPrivateNames.Select(x => (object)x))
                        {
                            string pName = item.ToString() ?? "";
                            Debug.WriteLine($"[RecentActivity] Checking segment '{segment}' against private name '{pName}'");
                            if (string.Equals(segment, pName, StringComparison.OrdinalIgnoreCase))
                            {
                                isPrivate = true;
                                break;
                            }
                        }
                        if (isPrivate) break;
                    }

                    if (isPrivate)
                    {
                        if (!string.IsNullOrEmpty(privateRoot))
                        {
                            folderPath = System.IO.Path.Combine(privateRoot, activity.RelativePath);
                        }
                    }
                    else
                    {
                        if (!string.IsNullOrEmpty(localRoot))
                        {
                            folderPath = System.IO.Path.Combine(localRoot, activity.RelativePath);
                        }
                    }
                }

                string folderToOpen = "";
                if (!string.IsNullOrEmpty(folderPath))
                {
                    if (System.IO.Directory.Exists(folderPath))
                    {
                        folderToOpen = folderPath;
                    }
                    else
                    {
                        try
                        {
                            folderToOpen = System.IO.Path.GetDirectoryName(folderPath) ?? "";
                        }
                        catch {}
                    }
                }

                if (!string.IsNullOrEmpty(folderToOpen) && System.IO.Directory.Exists(folderToOpen))
                {
                    System.Diagnostics.Process.Start("explorer.exe", $"\"{folderToOpen}\"");
                    Debug.WriteLine($"[RecentActivity] Opened folder directly in Explorer: {folderToOpen}");
                }
                else
                {
                    // Fallback: Tìm theo danh sách task nếu ghép đường dẫn trực tiếp thất bại hoặc chưa có RelativePath
                    _ = Task.Run(async () =>
                    {
                        if (_apiService == null || string.IsNullOrEmpty(activity.FolderName)) return;
                        
                        var tasks = await _apiService.GetTasksAsync();
                        var task = tasks.FirstOrDefault(t => string.Equals(t.Folder, activity.FolderName, StringComparison.OrdinalIgnoreCase));
                        if (task != null && !string.IsNullOrEmpty(task.CalculatedLocalPath))
                        {
                            string fallbackPath = task.CalculatedLocalPath;
                            if (System.IO.Directory.Exists(fallbackPath))
                            {
                                System.Diagnostics.Process.Start("explorer.exe", $"\"{fallbackPath}\"");
                                Debug.WriteLine($"[RecentActivity] Opened folder via fallback: {fallbackPath}");
                            }
                            else
                            {
                                Debug.WriteLine($"[RecentActivity] Fallback path does not exist: {fallbackPath}");
                            }
                        }
                        else
                        {
                            Debug.WriteLine($"[RecentActivity] Fallback task or path not found for folder: {activity.FolderName}");
                        }
                    });
                }
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"[RecentActivity] Error opening activity folder: {ex.Message}");
            }
        }
    }
}
