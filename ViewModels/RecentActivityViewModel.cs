using System;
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

            // Fetch activities
            var (list, offline) = await _activityService.GetRecentActivitiesAsync(hostUrl, mode, _graphApiService);
            IsOffline = offline;

            Activities.Clear();
            if (!IsOffline)
            {
                string currentUser = ConfigLoader.CurrentUser;
                var limitDate = DateTime.Now.AddDays(-7);
                
                // Get all tasks to enforce privacy filtering
                var tasks = await _apiService.GetTasksAsync();
                int filteredCount = 0;

                // Sort activities by timestamp descending
                var sortedList = list.OrderByDescending(a => a.Timestamp).ToList();

                foreach (var act in sortedList)
                {
                    // Filter: Only keep activities within last 7 days
                    if (act.Timestamp < limitDate)
                    {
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
                if (_apiService == null || string.IsNullOrEmpty(activity.FolderName)) return;

                _ = Task.Run(async () =>
                {
                    var tasks = await _apiService.GetTasksAsync();
                    var task = tasks.FirstOrDefault(t => string.Equals(t.Folder, activity.FolderName, StringComparison.OrdinalIgnoreCase));
                    if (task != null && !string.IsNullOrEmpty(task.CalculatedLocalPath))
                    {
                        string folderPath = task.CalculatedLocalPath;
                        if (System.IO.Directory.Exists(folderPath))
                        {
                            System.Diagnostics.Process.Start("explorer.exe", $"\"{folderPath}\"");
                            Debug.WriteLine($"[RecentActivity] Opened folder in Explorer: {folderPath}");
                        }
                        else
                        {
                            Debug.WriteLine($"[RecentActivity] Local folder does not exist: {folderPath}");
                        }
                    }
                    else
                    {
                        Debug.WriteLine($"[RecentActivity] Task or CalculatedLocalPath not found for folder: {activity.FolderName}");
                    }
                });
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"[RecentActivity] Error opening activity folder: {ex.Message}");
            }
        }
    }
}
