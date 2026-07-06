using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using CommunityToolkit.Mvvm.Messaging;
using Microsoft.UI.Dispatching;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Media;
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using System.Threading.Tasks;
using System.Threading;
using System.Windows.Input;
using TaskApp_WinUI3.Models;
using TaskApp_WinUI3.Services;
using TaskApp_WinUI3.Messages;
using TaskApp_WinUI3.Helpers;
using Windows.UI;
using Windows.UI.Text;

namespace TaskApp_WinUI3.ViewModels
{
    public class TaskListViewModel : ObservableObject
    {
        private readonly ApiService _apiService;
        private readonly IEmailAssignmentService _emailService;
        private TaskService? _taskService;
        private DispatcherQueue? _dispatcherQueue;
        private Microsoft.UI.Xaml.Controls.Frame? _frame;

        public ApiService ApiService => _apiService;

        public void SetLeaderElectionService(LeaderElectionService service)
        {
            _apiService.SetLeaderElectionService(service);
        }
        public TaskService? TaskService => _taskService;

        public List<TaskItem> AllTasks { get; private set; } = new();
        private List<TaskItem> _scopeTasks = new();

        public ObservableCollection<TaskItem> Tasks { get; } = new();

        public int TotalCount => _scopeTasks.Count;
        public int DoingCount => _scopeTasks.Count(t => t.Status == "doing");
        public int SentCount => _scopeTasks.Count(t => t.Status == "sent");
        public int DoneCount => _scopeTasks.Count(t => t.Status == "done");
        public int OverdueCount
        {
            get
            {
                if (_taskService == null) return 0;
                return _taskService.FilterTasks(_scopeTasks, status: "overdue").Count;
            }
        }
        public int FilteredCount => _filteredTasks.Count;

        public bool HasOverdue => OverdueCount > 0;

        public SolidColorBrush OverdueFgBrush => HasOverdue
            ? new SolidColorBrush(Color.FromArgb(255, 220, 38, 38))
            : new SolidColorBrush(Color.FromArgb(255, 102, 102, 102));

        public SolidColorBrush OverdueBadgeBg => HasOverdue
            ? new SolidColorBrush(Color.FromArgb(255, 239, 68, 68))
            : new SolidColorBrush(Color.FromArgb(255, 229, 231, 235));

        public SolidColorBrush OverdueBadgeBorderBrush => HasOverdue
            ? new SolidColorBrush(Color.FromArgb(255, 254, 202, 202))
            : new SolidColorBrush(Color.FromArgb(0, 0, 0, 0));

        public FontWeight OverdueFontWeight => HasOverdue ? Microsoft.UI.Text.FontWeights.Bold : Microsoft.UI.Text.FontWeights.Normal;

        public Thickness OverdueBadgeBorderThickness => HasOverdue ? new Thickness(1) : new Thickness(0);

        // ─── Pagination ───────────────────────────────────────
        private List<TaskItem> _filteredTasks = new();
        public int PageSize { get; set; } = 8;
        private int _currentPage = 1;
        public int CurrentPage
        {
            get => _currentPage;
            private set
            {
                if (SetProperty(ref _currentPage, value))
                {
                    OnPropertyChanged(nameof(HasPrevPage));
                    OnPropertyChanged(nameof(HasNextPage));
                    OnPropertyChanged(nameof(PageInfo));
                }
            }
        }
        public int TotalPages => Math.Max(1, (int)Math.Ceiling((double)_filteredTasks.Count / PageSize));
        public bool HasPrevPage => CurrentPage > 1;
        public bool HasNextPage => CurrentPage < TotalPages;
        public int TotalFilteredCount => _filteredTasks.Count;
        public string PageInfo => $"Trang {CurrentPage} / {TotalPages}";


        public string CurrentFilter { get; set; } = "doing";
        public string SearchQuery { get; set; } = string.Empty;

        private string _statusText = "";
        public string StatusText
        {
            get => _statusText;
            set => SetProperty(ref _statusText, value);
        }

        private bool _isBusy;
        public bool IsBusy
        {
            get => _isBusy;
            set
            {
                if (SetProperty(ref _isBusy, value))
                    OnPropertyChanged(nameof(BusyVisibility));
            }
        }

        public Visibility BusyVisibility => IsBusy ? Visibility.Visible : Visibility.Collapsed;

        public void SetStatus(string text, bool busy = false)
        {
            StatusText = text;
            IsBusy = busy;
        }

        private bool _showAllTasks = false;
        public bool ShowAllTasks
        {
            get => _showAllTasks;
            set
            {
                if (_showAllTasks == value) return;
                _showAllTasks = value;
                RecalcScopeTasks();
            }
        }

        public ObservableCollection<string> MonthList { get; } = new() { "Tất cả", "1", "2", "3", "4", "5", "6", "7", "8", "9", "10", "11", "12" };
        public ObservableCollection<string> YearList { get; } = new() { "Tất cả" };

        private string _selectedMonth = "Tất cả";
        public string SelectedMonth
        {
            get => _selectedMonth;
            set
            {
                if (_selectedMonth != value)
                {
                    _selectedMonth = value;
                    FilterAndSearchTasks();
                }
            }
        }

        private string _selectedYear = "Tất cả";
        public string SelectedYear
        {
            get => _selectedYear;
            set
            {
                if (_selectedYear != value)
                {
                    _selectedYear = value;
                    FilterAndSearchTasks();
                }
            }
        }

        private bool _isActivitySidebarOpen = false;
        public bool IsActivitySidebarOpen
        {
            get => _isActivitySidebarOpen;
            set
            {
                if (_isActivitySidebarOpen != value)
                {
                    _isActivitySidebarOpen = value;
                    OnPropertyChanged(nameof(IsActivitySidebarOpen));
                    System.Diagnostics.Debug.WriteLine($"[Sidebar Status] IsOpen: {value}");
                }
            }
        }

        public ObservableCollection<EmailAssignment> EmailAssignments { get; } = new();

        private int _emailBadgeCount;
        public int EmailBadgeCount
        {
            get => _emailBadgeCount;
            set
            {
                if (SetProperty(ref _emailBadgeCount, value))
                    OnPropertyChanged(nameof(HasEmailAssignments));
            }
        }
        public bool HasEmailAssignments => EmailBadgeCount > 0;

        public ICommand MarkEmailNoticedCommand { get; }
        public ICommand PrevPageCommand { get; }
        public ICommand NextPageCommand { get; }
        public ICommand CloseSidebarCommand { get; }
        public ICommand ToggleShowAllCommand { get; }

        public ICommand OpenFolderCommand { get; set; }
        public ICommand RefreshCommand { get; set; }
        public ICommand SendCommand { get; set; }
        public ICommand ReceiveBackCommand { get; set; }
        public ICommand EditCommand { get; set; }
        public ICommand DeleteCommand { get; set; }
        public ICommand FinalizeCommand { get; set; }
        public ICommand ShowHistoryCommand { get; set; }
        public ICommand ManagePermissionsCommand { get; set; }
        public ICommand RequestAccessCommand { get; set; }
        public ICommand TransferLinkCommand { get; set; }
        public ICommand ExportWordCommand { get; set; }
        public ICommand SavePdfCommand { get; set; }
        public ICommand NavigateSettingsCommand { get; set; }
        public ICommand CreateTaskFromEmailCommand { get; set; }

        public TaskListViewModel(ApiService apiService, IEmailAssignmentService emailService)
        {
            _apiService = apiService;
            _emailService = emailService;

            // Khởi tạo các Command rỗng, Coordinator sẽ gán delegate thực tế sau
            OpenFolderCommand = new RelayCommand<TaskItem>(task => {});
            RefreshCommand = new RelayCommand(() => {});
            SendCommand = new RelayCommand<TaskItem>(task => {});
            ReceiveBackCommand = new RelayCommand<TaskItem>(task => {});
            EditCommand = new RelayCommand<TaskItem>(task => {});
            DeleteCommand = new RelayCommand<TaskItem>(task => {});
            FinalizeCommand = new RelayCommand<TaskItem>(task => {});
            ShowHistoryCommand = new RelayCommand<TaskItem>(task => {});
            ManagePermissionsCommand = new RelayCommand<TaskItem>(task => {});
            RequestAccessCommand = new RelayCommand<TaskItem>(task => {});
            TransferLinkCommand = new RelayCommand<TaskItem>(task => {});
            ExportWordCommand = new RelayCommand<TaskItem>(task => {});
            SavePdfCommand = new RelayCommand<TaskItem>(task => {});
            NavigateSettingsCommand = new RelayCommand(() => {});
            CreateTaskFromEmailCommand = new RelayCommand<EmailAssignment>(email => {});

            PrevPageCommand = new RelayCommand(() => PrevPage());
            NextPageCommand = new RelayCommand(() => NextPage());
            CloseSidebarCommand = new RelayCommand(() => IsActivitySidebarOpen = false);
            ToggleShowAllCommand = new RelayCommand(() => ShowAllTasks = !ShowAllTasks);

            MarkEmailNoticedCommand = new RelayCommand<EmailAssignment>(assignment =>
            {
                if (assignment != null)
                {
                    _emailService.MarkNoticed(assignment.MessageId);
                    assignment.IsNoticed = true;
                    RefreshEmailBadge();
                }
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

            if (string.Equals(currentUser, "hoangbh", StringComparison.OrdinalIgnoreCase))
                ShowAllTasks = true;
        }

        private DispatcherQueueTimer? _autoRefreshTimer;

        public void StartAutoRefresh(int intervalMs = 15000)
        {
            if (_dispatcherQueue == null) return;
            _autoRefreshTimer = _dispatcherQueue.CreateTimer();
            _autoRefreshTimer.Interval = TimeSpan.FromMilliseconds(intervalMs);
            _autoRefreshTimer.Tick += async (s, e) => await LoadTasksAsync(true);
            _autoRefreshTimer.Start();
        }

        public void StopAutoRefresh()
        {
            _autoRefreshTimer?.Stop();
        }

        private CancellationTokenSource? _longPollCts;
        private System.IO.FileSystemWatcher? _fileWatcher;
        private long _lastFileWatcherReloadTick = 0; // Interlocked-safe debounce

        public void Deactivate()
        {
            StopAutoRefresh();
            StopLongPolling();
            StopFileWatcher();
        }

        public void UpdateLongPollingState(ApiMode mode)
        {
            if (mode == ApiMode.Client)
            {
                StartLongPolling();
                StopFileWatcher();
            }
            else
            {
                StopLongPolling();
                StartFileWatcher();
            }
        }

        private void StartFileWatcher()
        {
            try
            {
                StopFileWatcher();

                string? oneDriveRoot = _apiService.GetRootPath();
                if (string.IsNullOrEmpty(oneDriveRoot) || !System.IO.Directory.Exists(oneDriveRoot))
                {
                    System.Diagnostics.Debug.WriteLine("[FileWatcher] OneDrive root path does not exist, skipping.");
                    return;
                }

                _fileWatcher = new System.IO.FileSystemWatcher(oneDriveRoot, "tasks.json")
                {
                    IncludeSubdirectories = true,
                    NotifyFilter = System.IO.NotifyFilters.LastWrite | System.IO.NotifyFilters.FileName | System.IO.NotifyFilters.Size
                };

                _fileWatcher.Changed += OnTasksFileChanged;
                _fileWatcher.Created += OnTasksFileChanged;
                _fileWatcher.EnableRaisingEvents = true;
                System.Diagnostics.Debug.WriteLine($"[FileWatcher] Started monitoring root path: {oneDriveRoot}");
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"[FileWatcher] Start error: {ex.Message}");
            }
        }

        private void StopFileWatcher()
        {
            try
            {
                if (_fileWatcher != null)
                {
                    _fileWatcher.EnableRaisingEvents = false;
                    _fileWatcher.Changed -= OnTasksFileChanged;
                    _fileWatcher.Created -= OnTasksFileChanged;
                    _fileWatcher.Dispose();
                    _fileWatcher = null;
                    System.Diagnostics.Debug.WriteLine("[FileWatcher] Stopped monitoring.");
                }
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"[FileWatcher] Stop error: {ex.Message}");
            }
        }

        private void OnTasksFileChanged(object sender, System.IO.FileSystemEventArgs e)
        {
            // Thread-safe debounce: dùng Interlocked để tránh race condition khi
            // OneDrive ghi file nhiều lần liên tiếp (scan, upload, verify hash)
            long now = DateTime.UtcNow.Ticks;
            long last = System.Threading.Interlocked.Read(ref _lastFileWatcherReloadTick);
            if (now - last < TimeSpan.FromSeconds(2).Ticks)
                return;

            // Chỉ 1 thread thắng CAS mới được tiếp tục
            if (System.Threading.Interlocked.CompareExchange(ref _lastFileWatcherReloadTick, now, last) != last)
                return;

            if (_dispatcherQueue != null)
            {
                _dispatcherQueue.TryEnqueue(async () =>
                {
                    System.Diagnostics.Debug.WriteLine($"[FileWatcher] File {e.Name} changed, reloading tasks.");
                    // Không gọi InvalidateCache() ở đây — GetTasksAsync() tự phát hiện
                    // qua mtime dict và chỉ đọc lại file khi thực sự cần
                    await LoadTasksAsync(true);
                });
            }
        }

        private void StartLongPolling()
        {
            _longPollCts?.Cancel();
            _longPollCts = new CancellationTokenSource();
            var token = _longPollCts.Token;

            _ = Task.Run(async () =>
            {
                double lastMtime = 0;
                try
                {
                    var initial = await _apiService.CheckTaskChangeAsync(0);
                    lastMtime = initial.Mtime;
                }
                catch { }

                while (!token.IsCancellationRequested)
                {
                    if (_apiService.CurrentMode != ApiMode.Client)
                        break;

                    try
                    {
                        var result = await _apiService.CheckTaskChangeAsync(lastMtime);
                        if (token.IsCancellationRequested) break;

                        if (result.Changed)
                        {
                            lastMtime = result.Mtime;
                            if (_dispatcherQueue != null)
                            {
                                _dispatcherQueue.TryEnqueue(async () =>
                                {
                                    await LoadTasksAsync(true);
                                });
                            }
                        }
                        else
                        {
                            lastMtime = result.Mtime;
                        }
                    }
                    catch (Exception ex)
                    {
                        System.Diagnostics.Debug.WriteLine($"[LongPoll] Error: {ex.Message}");
                        try
                        {
                            await Task.Delay(5000, token);
                        }
                        catch (OperationCanceledException)
                        {
                            break;
                        }
                    }
                }
            }, token);
        }

        private void StopLongPolling()
        {
            _longPollCts?.Cancel();
            _longPollCts = null;
        }

        public async Task CheckEmailAssignmentsAsync()
        {
            SetStatus("Đang kiểm tra email...", true);
            try
            {
                string displayName = ConfigLoader.GetDisplayNameForUser(ConfigLoader.CurrentUser) ?? ConfigLoader.CurrentUser;
                var detected = await _emailService.CheckNewAssignmentsAsync(
                    ConfigLoader.CurrentUser, displayName);

                // Merge persisted state (IsTaskCreated, IsDismissed, IsNoticed) vào detected objects
                foreach (var d in detected)
                {
                    var existing = _emailService.GetAssignment(d.MessageId);
                    if (existing != null)
                    {
                        d.IsNoticed = existing.IsNoticed;
                        d.IsTaskCreated = existing.IsTaskCreated;
                        d.IsDismissed = existing.IsDismissed;
                        d.TaskFolder = existing.TaskFolder;
                    }
                }

                if (detected.Count > 0)
                {
                    _dispatcherQueue?.TryEnqueue(() =>
                    {
                        foreach (var assignment in detected)
                        {
                            if (!EmailAssignments.Any(a => a.MessageId == assignment.MessageId))
                                EmailAssignments.Add(assignment);
                        }
                        RefreshEmailBadge();
                    });
                }
                else
                {
                    _dispatcherQueue?.TryEnqueue(() => RefreshEmailBadge());
                }

                SetStatus("Đã kiểm tra email");
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"[LỖI Email] {ex.Message}");
                SetStatus("Lỗi kiểm tra email");
            }
        }

        private void RefreshEmailBadge()
        {
            EmailBadgeCount = EmailAssignments.Count(a => !a.IsNoticed && !a.IsTaskCreated);
        }

        public void MarkEmailNoticed(EmailAssignment assignment)
        {
            if (assignment == null) return;
            _emailService.MarkNoticed(assignment.MessageId);
            assignment.IsNoticed = true;
            RefreshEmailBadge();
        }

        public void MarkManualTaskCreated(EmailAssignment assignment)
        {
            if (assignment == null) return;
            _emailService.MarkTaskCreated(assignment.MessageId, string.Empty);
            assignment.IsNoticed = true;
            assignment.IsTaskCreated = true;
            _dispatcherQueue?.TryEnqueue(() => RefreshEmailBadge());
        }

        public void DismissEmailAssignment(EmailAssignment assignment)
        {
            if (assignment == null) return;
            _emailService.MarkDismissed(assignment.MessageId);
            assignment.IsDismissed = true;
            _dispatcherQueue?.TryEnqueue(() => RefreshEmailBadge());
        }

        public void MarkTaskCreatedFromEmail(EmailAssignment assignment, string taskFolder)
        {
            if (assignment == null) return;
            _emailService.MarkTaskCreated(assignment.MessageId, taskFolder);
            assignment.IsNoticed = true;
            assignment.IsTaskCreated = true;
            assignment.TaskFolder = taskFolder;
            RefreshEmailBadge();
        }

        public bool IsAdmin => _taskService?.IsAdmin ?? false;

        public bool CanModify(TaskItem task) => _taskService?.CanModify(task) ?? false;

        public bool CanAccessFolder(TaskItem task) => _taskService?.CanAccessFolder(task) ?? false;

        public bool CanManagePermissions(TaskItem task) => _taskService?.CanManagePermissions(task) ?? false;

        public async Task<(bool Success, string Error)> CreateTaskAsync(TaskItem newTask)
            => await CreateTaskAsync(newTask.Title, newTask.Category, newTask.GroupId,
                newTask.StartDate, newTask.DueDate, newTask.Deadline);

        public async Task<(bool Success, string Error)> CreateTaskAsync(string title, string category, string groupId,
            string startDate, string dueDate, string deadline, string? targetUser = null)
        {
            if (_taskService == null) return (false, "Service chưa được khởi tạo.");

            SetStatus("Đang tạo hồ sơ...", true);
            var (success, _, error) = await _taskService.CreateTaskAsync(
                title, category, groupId, startDate, dueDate, deadline, targetUser);

            if (success)
            {
                SetStatus("Đang tải lại dữ liệu...", true);
                await LoadTasksAsync();
                SetStatus("Đã tạo hồ sơ");
            }
            else
            {
                SetStatus("Lỗi tạo hồ sơ");
            }
            return (success, error);
        }

        public async Task<bool> UpdateTaskAsync(TaskItem task)
        {
            SetStatus("Đang lưu...", true);
            _apiService.InvalidateCache();
            bool success = await _apiService.UpdateTaskAsync(task);
            if (success)
            {
                SetStatus("Đang tải lại dữ liệu...", true);
                await LoadTasksAsync();
                SetStatus("Đã lưu");
            }
            else
            {
                SetStatus("Lỗi lưu");
            }
            return success;
        }

        public async Task<(bool Success, string Message)> DeleteTaskAsync(TaskItem task, bool deleteFolderPermanently = false)
        {
            if (_taskService == null) return (false, "Dịch vụ TaskService chưa được khởi tạo.");

            SetStatus("Đang xóa...", true);
            var (success, msg) = await _taskService.DeleteTaskAsync(task, deleteFolderPermanently);
            if (success)
            {
                _apiService.InvalidateCache();
                SetStatus("Đang tải lại dữ liệu...", true);
                await LoadTasksAsync();
                SetStatus("Đã xóa");
            }
            else
            {
                SetStatus("Lỗi xóa");
            }
            return (success, msg);
        }

        public void InvalidateCache() => _apiService.InvalidateCache();

        public async Task LoadTasksAsync(bool silent = false)
        {
            if (!silent)
                SetStatus("Đang tải dữ liệu...", true);
            try
            {
                var data = await _apiService.GetTasksAsync();
                if (!silent)
                    SetStatus("Đang xử lý dữ liệu...", true);
                AllTasks = new List<TaskItem>(data ?? new List<TaskItem>());
                foreach (var task in AllTasks)
                    task.Title = SanitizeTitle(task.Title);

                if (YearList.Count <= 1)
                {
                    var years = _apiService.GetAvailableYears();
                    YearList.Clear();
                    YearList.Add("Tất cả");
                    foreach (var y in years)
                    {
                        YearList.Add(y.ToString());
                    }

                    string currentYear = DateTime.Now.Year.ToString();
                    if (years.Contains(DateTime.Now.Year))
                        _selectedYear = currentYear;
                }

                RecalcScopeTasks();
                ApplyFilter(CurrentFilter);
                UpdateTaskPaths(SettingsService.GetScannedFolders());
                SetStatus($"Đã tải {AllTasks.Count} hồ sơ", false);
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"[LỖI API] {ex.Message}");
                SetStatus("Lỗi tải dữ liệu", false);
            }
        }

        private void RecalcScopeTasks()
        {
            if (_taskService == null) return;

            string currentUser = ConfigLoader.CurrentUser;
            var (_, userSettings) = SettingsService.LoadSettings();
            string userEmail = userSettings.UserEmail;

            if (!IsAdmin && !ShowAllTasks)
            {
                _scopeTasks = AllTasks.Where(task =>
                    IsUserOwnerOfTask(task.Author, currentUser, userEmail, false)).ToList();
            }
            else
            {
                _scopeTasks = new List<TaskItem>(AllTasks);
            }

            NotifyCountsChanged();
        }

        private void NotifyCountsChanged()
        {
            OnPropertyChanged(nameof(TotalCount));
            OnPropertyChanged(nameof(DoingCount));
            OnPropertyChanged(nameof(SentCount));
            OnPropertyChanged(nameof(DoneCount));
            OnPropertyChanged(nameof(OverdueCount));
            OnPropertyChanged(nameof(HasOverdue));
            OnPropertyChanged(nameof(OverdueFgBrush));
            OnPropertyChanged(nameof(OverdueBadgeBg));
            OnPropertyChanged(nameof(OverdueBadgeBorderBrush));
            OnPropertyChanged(nameof(OverdueBadgeBorderThickness));
            OnPropertyChanged(nameof(OverdueFontWeight));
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

        private void FilterAndSearchTasks()
        {
            if (_taskService == null) return;

            var filtered = _taskService.FilterTasks(AllTasks, SearchQuery, CurrentFilter == "all" ? "" : CurrentFilter, SelectedMonth, SelectedYear);

            var (_, userSettings) = SettingsService.LoadSettings();
            string userEmail = userSettings.UserEmail;
            string currentUser = ConfigLoader.CurrentUser;

            if (!IsAdmin && !ShowAllTasks)
            {
                filtered = filtered.Where(task => IsUserOwnerOfTask(task.Author, currentUser, userEmail, false)).ToList();
            }

            _filteredTasks = filtered;
            CurrentPage = 1;
            ApplyPagination();
        }

        private void ApplyPagination()
        {
            if (_dispatcherQueue != null && !_dispatcherQueue.HasThreadAccess)
            {
                _dispatcherQueue.TryEnqueue(() => ApplyPaginationInternal());
            }
            else
            {
                ApplyPaginationInternal();
            }
        }

        private void ApplyPaginationInternal()
        {
            Tasks.Clear();
            var page = _filteredTasks
                .Skip((CurrentPage - 1) * PageSize)
                .Take(PageSize)
                .ToList();
            foreach (var item in page)
            {
                item.CanUserModify = CanModify(item);
                Tasks.Add(item);
            }
        }

        public void GoToPage(int page)
        {
            if (page < 1) page = 1;
            if (page > TotalPages) page = TotalPages;
            if (page == CurrentPage) return;
            CurrentPage = page;
            ApplyPagination();
        }

        public void NextPage() => GoToPage(CurrentPage + 1);
        public void PrevPage() => GoToPage(CurrentPage - 1);

        public (string? Error, string? FullPath) OpenOneDriveFolder(TaskItem task)
        {
            return FolderService.OpenOneDriveFolder(task);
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
                        string? path = ConfigLoader.BuildPrivateTaskPath(privateRoot, task.Year, task.Folder, task.TargetUser);
                        if (path != null)
                        {
                            task.CalculatedLocalPath = path;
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

            string suffix = ConfigLoader.GetFolderSuffix(currentUser);
            if (!string.IsNullOrEmpty(suffix) && string.Equals(taskAuthor, suffix, StringComparison.OrdinalIgnoreCase))
                return true;

            if (!string.IsNullOrEmpty(userEmail) &&
                (userEmail.StartsWith(taskAuthor, StringComparison.OrdinalIgnoreCase) ||
                 userEmail.Contains(taskAuthor, StringComparison.OrdinalIgnoreCase)))
                return true;

            return false;
        }

        private static string SanitizeTitle(string title)
        {
            if (string.IsNullOrEmpty(title)) return title;
            return title.Replace('\n', ' ').Replace('\r', ' ').Trim();
        }


    }
}