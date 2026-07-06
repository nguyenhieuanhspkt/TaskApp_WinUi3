using System;
using System.IO;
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

        /// <summary>
        /// Callback để hiển thị ContentDialog lỗi từ code-behind.
        /// ViewModel set, code-behind gán.
        /// </summary>
        public Func<string, string, Task>? ShowErrorAsync { get; set; }

        /// <summary>
        /// Callback báo trạng thái lên status bar của page chính.
        /// </summary>
        public Action<string, bool>? ReportStatus { get; set; }

        public ObservableCollection<UserActivityGroup> GroupedActivities { get; } = new();

        private bool _isLoading = false;
        public bool IsLoading
        {
            get => _isLoading;
            set
            {
                if (SetProperty(ref _isLoading, value))
                {
                    OnPropertyChanged(nameof(IsLoadingVisibility));
                }
            }
        }

        public Microsoft.UI.Xaml.Visibility IsLoadingVisibility => IsLoading ? Microsoft.UI.Xaml.Visibility.Visible : Microsoft.UI.Xaml.Visibility.Collapsed;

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

        private int _totalActivities = 0;
        public int TotalActivities
        {
            get => _totalActivities;
            set
            {
                if (SetProperty(ref _totalActivities, value))
                    OnPropertyChanged(nameof(SummaryText));
            }
        }

        public string SummaryText => TotalActivities > 0
            ? $"Tổng số: {TotalActivities} hoạt động"
            : "";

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
            IsLoading = true;
            ReportStatus?.Invoke("Đang tải hoạt động...", true);
            try
            {
            if (_apiService == null)
            {
                Debug.WriteLine("[RecentActivityViewModel] ApiService chưa được khởi tạo. Hiển thị offline.");
                IsOffline = true;
                return;
            }

            string hostUrl = _apiService.HostBaseUrl;
            ApiMode mode = _apiService.CurrentMode;

            var tasks = await _apiService.GetTasksAsync();

            // Bước 1: Xác định folder cần quét — doing/sent, không done, không _đã xóa
            // Group by author, mỗi user lấy 10 folder có CreatedAt gần nhất
            var foldersToScan = tasks
                .Where(t => (t.Status == "doing" || t.Status == "sent")
                            && !string.IsNullOrEmpty(t.Folder)
                            && !t.Folder.EndsWith("_đã xóa", StringComparison.OrdinalIgnoreCase))
                .GroupBy(t => t.Author)
                .SelectMany(g => g
                    .OrderByDescending(t =>
                    {
                        if (DateTime.TryParse(t.CreatedAt, out var dt)) return dt;
                        return DateTime.MinValue;
                    })
                    .Take(10))
                .Select(t => (t.Folder, t.Year, t.Author, t.IsPrivate, t.TargetUser))
                .ToList();

            Debug.WriteLine($"[RecentActivityViewModel] Cần quét {foldersToScan.Count} folder (doing/sent, top 10/user)");

            var (list, offline) = await _activityService.GetRecentActivitiesAsync(hostUrl, mode, foldersToScan, _graphApiService);
            IsOffline = offline;

            GroupedActivities.Clear();
            if (!IsOffline)
            {
                // Lọc: chỉ giữ activity thuộc folder doing/sent còn hoạt động
                var activeFolderNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                foreach (var f in foldersToScan)
                    activeFolderNames.Add(f.Folder);

                var filtered = list
                    .Where(a => !string.IsNullOrEmpty(a.FolderName)
                             && activeFolderNames.Contains(a.FolderName))
                    .ToList();

                // Group by user (từ lastModifiedBy thật), mỗi user max 5 items, max 10 groups
                var groups = filtered
                    .OrderByDescending(a => a.Timestamp)
                    .GroupBy(a => a.UserName)
                    .Select(g =>
                    {
                        var group = new UserActivityGroup
                        {
                            Key = g.Key,
                            UserAvatar = g.First().UserAvatar
                        };
                        foreach (var item in g.Take(5).OrderByDescending(a => a.Timestamp))
                        {
                            group.Add(item);
                        }
                        return group;
                    })
                    .Take(10)
                    .ToList();

                int total = 0;
                foreach (var group in groups)
                {
                    GroupedActivities.Add(group);
                    total += group.Count;
                }
                TotalActivities = total;

                IsEmptyState = GroupedActivities.Count == 0;
            }

            IsEmptyState = !IsOffline && GroupedActivities.Count == 0;
            Debug.WriteLine($"[RecentActivityViewModel] LoadActivitiesAsync hoàn thành. IsOffline={IsOffline}, IsEmptyState={IsEmptyState}, Groups={GroupedActivities.Count}, FoldersQuét={foldersToScan.Count}");
            }
            finally
            {
                IsLoading = false;
                ReportStatus?.Invoke("Đã tải hoạt động", false);
            }
        }

        public async Task OpenActivityFolderAsync(ActivityModel activity)
        {
            ReportStatus?.Invoke("Đang mở thư mục...", true);
            Debug.WriteLine($"[RV] OpenActivityFolderAsync START: FolderName={activity?.FolderName}, RelativePath={activity?.RelativePath}, FolderName={activity?.FolderName}");
            if (activity == null)
            {
                Debug.WriteLine("[RV] OpenActivityFolderAsync: activity is NULL, return");
                ReportStatus?.Invoke("", false);
                return;
            }

            try
            {
                string folderPath = "";

                if (!string.IsNullOrEmpty(activity.RelativePath))
                {
                    var (_, userSettings) = SettingsService.LoadSettings();
                    string localRoot = userSettings.LocalRootPath;
                    string privateRoot = userSettings.PrivateRootPath;
                    Debug.WriteLine($"[RV] localRoot={localRoot}, privateRoot={privateRoot}");

                    bool isPrivate = false;
                    string normalizedPath = activity.RelativePath.Replace('\\', '/');
                    string[] segments = normalizedPath.Split('/', StringSplitOptions.RemoveEmptyEntries);

                    foreach (var segment in segments)
                    {
                        if (ConfigLoader.AllPrivateNames.Any(pName => string.Equals(segment, pName, StringComparison.OrdinalIgnoreCase)))
                        {
                            isPrivate = true;
                            break;
                        }
                    }

                    Debug.WriteLine($"[RV] isPrivate={isPrivate}, RelativePath={activity.RelativePath}");

                    if (isPrivate && !string.IsNullOrEmpty(privateRoot))
                    {
                        folderPath = System.IO.Path.Combine(privateRoot, activity.RelativePath);
                    }
                    else if (!string.IsNullOrEmpty(localRoot))
                    {
                        folderPath = System.IO.Path.Combine(localRoot, activity.RelativePath);
                    }
                    Debug.WriteLine($"[RV] folderPath after Combine={folderPath}");
                }
                else
                {
                    Debug.WriteLine("[RV] RelativePath is empty, skip path building");
                }

                string folderToOpen = "";
                if (!string.IsNullOrEmpty(folderPath))
                {
                    string cleanPath = Path.GetFullPath(folderPath);
                    Debug.WriteLine($"[RV] cleanPath={cleanPath}, Directory.Exists={System.IO.Directory.Exists(cleanPath)}");

                    if (System.IO.Directory.Exists(cleanPath))
                    {
                        folderToOpen = cleanPath;
                    }
                    else
                    {
                        try
                        {
                            string? parentDir = System.IO.Path.GetDirectoryName(cleanPath);
                            Debug.WriteLine($"[RV] parentDir={parentDir}, Directory.Exists={!string.IsNullOrEmpty(parentDir) && System.IO.Directory.Exists(parentDir)}");
                            if (!string.IsNullOrEmpty(parentDir) && System.IO.Directory.Exists(parentDir))
                            {
                                folderToOpen = parentDir;
                            }
                        }
                        catch (Exception pathEx)
                        {
                            Debug.WriteLine($"[RecentActivity] Lỗi phân tích thư mục cha: {pathEx.Message}");
                        }
                    }
                }

                if (!string.IsNullOrEmpty(folderToOpen) && System.IO.Directory.Exists(folderToOpen))
                {
                    Debug.WriteLine($"[RV] Opening Explorer: {folderToOpen}");
                    var startInfo = new ProcessStartInfo
                    {
                        FileName = "explorer.exe",
                        Arguments = $"\"{folderToOpen}\"",
                        UseShellExecute = true
                    };
                    System.Diagnostics.Process.Start(startInfo);
                    Debug.WriteLine($"[RV] Explorer started successfully");
                    return;
                }

                // FALLBACK: tìm task từ API
                Debug.WriteLine($"[RV] Fallback: _apiService={_apiService != null}, FolderName={activity?.FolderName}");
                if (_apiService == null || string.IsNullOrEmpty(activity.FolderName))
                {
                    Debug.WriteLine("[RV] Fallback: không thể fallback, gọi ShowErrorAsync");
                    if (ShowErrorAsync != null)
                        await ShowErrorAsync("Không thể mở thư mục", $"Không tìm thấy thư mục '{activity.FolderName}' trên máy này.");
                    return;
                }

                Debug.WriteLine($"[RV] Fallback: calling _apiService.GetTasksAsync()...");
                var tasks = await _apiService.GetTasksAsync();
                Debug.WriteLine($"[RV] Fallback: tasks.Count={tasks?.Count}");
                var task = tasks.FirstOrDefault(t => string.Equals(t.Folder, activity.FolderName, StringComparison.OrdinalIgnoreCase));
                Debug.WriteLine($"[RV] Fallback: task found={task != null}, CalculatedLocalPath={task?.CalculatedLocalPath}");

                if (task != null && !string.IsNullOrEmpty(task.CalculatedLocalPath))
                {
                    string fallbackPath = Path.GetFullPath(task.CalculatedLocalPath);
                    Debug.WriteLine($"[RV] Fallback: fallbackPath={fallbackPath}, Directory.Exists={System.IO.Directory.Exists(fallbackPath)}");
                    if (System.IO.Directory.Exists(fallbackPath))
                    {
                        Debug.WriteLine($"[RV] Fallback: Opening Explorer: {fallbackPath}");
                        var startInfo = new ProcessStartInfo
                        {
                            FileName = "explorer.exe",
                            Arguments = $"\"{fallbackPath}\"",
                            UseShellExecute = true
                        };
                        System.Diagnostics.Process.Start(startInfo);
                        Debug.WriteLine($"[RV] Fallback: Explorer started successfully");
                        return;
                    }
                    Debug.WriteLine("[RV] Fallback: fallbackPath không tồn tại trên đĩa");
                }

                Debug.WriteLine("[RV] Tất cả path đều không mở được, gọi ShowErrorAsync");
                if (ShowErrorAsync != null)
                    await ShowErrorAsync("Không thể mở thư mục", $"Thư mục '{activity.FolderName}' không tồn tại trên máy này.\nVui lòng kiểm tra OneDrive đã đồng bộ chưa.");
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"[EXCEPTION] OpenActivityFolderAsync: {ex.Message}");
                if (ShowErrorAsync != null)
                    await ShowErrorAsync("Lỗi mở thư mục", ex.Message);
            }
            finally
            {
                ReportStatus?.Invoke("", false);
            }
        }
    }
}
