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
            }
        }

        public async Task OpenActivityFolderAsync(ActivityModel activity)
        {
            try
            {
                string folderPath = "";

                if (!string.IsNullOrEmpty(activity.RelativePath))
                {
                    var (_, userSettings) = SettingsService.LoadSettings();
                    string localRoot = userSettings.LocalRootPath;
                    string privateRoot = userSettings.PrivateRootPath;

                    bool isPrivate = false;
                    string normalizedPath = activity.RelativePath.Replace('\\', '/');
                    string[] segments = normalizedPath.Split('/', StringSplitOptions.RemoveEmptyEntries);

                    foreach (var segment in segments)
                    {
                        foreach (var pName in ConfigLoader.AllPrivateNames)
                        {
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
                            folderPath = System.IO.Path.Combine(privateRoot, activity.RelativePath);
                    }
                    else
                    {
                        if (!string.IsNullOrEmpty(localRoot))
                            folderPath = System.IO.Path.Combine(localRoot, activity.RelativePath);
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
                            string? parentDir = System.IO.Path.GetDirectoryName(folderPath);
                            if (!string.IsNullOrEmpty(parentDir) && System.IO.Directory.Exists(parentDir))
                                folderToOpen = parentDir;
                        }
                        catch { }
                    }

                    if (string.IsNullOrEmpty(folderToOpen))
                    {
                        try
                        {
                            folderToOpen = System.IO.Path.GetDirectoryName(folderPath) ?? "";
                        }
                        catch { }
                    }
                }

                if (!string.IsNullOrEmpty(folderToOpen) && System.IO.Directory.Exists(folderToOpen))
                {
                    System.Diagnostics.Process.Start("explorer.exe", $"\"{folderToOpen}\"");
                    Debug.WriteLine($"[RecentActivity] Opened folder directly in Explorer: {folderToOpen}");
                    return;
                }

                // Fallback: tìm task từ ApiService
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
                        return;
                    }
                    Debug.WriteLine($"[RecentActivity] Fallback path does not exist: {fallbackPath}");
                }
                else
                {
                    Debug.WriteLine($"[RecentActivity] Fallback task or path not found for folder: {activity.FolderName}");
                }
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"[RecentActivity] Error opening activity folder: {ex.Message}");
            }
        }
    }
}
