using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Navigation;
using Windows.UI.Text;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using TaskApp_WinUI3.Models;
using TaskApp_WinUI3.ViewModels;
using TaskApp_WinUI3.Helpers;
using TaskApp_WinUI3.Services;
using MiniSoftware;

namespace TaskApp_WinUI3.Views
{
    public sealed partial class TaskListPage : Page
    {
        private LeaderElectionService? _leaderService;
        public TaskListViewModel ViewModel { get; } = new();
        private LanTransferService? _lanService;
        private bool _isInitialized;
        private bool _quickIsPrivate = true;
        private bool _isUpdatingToggle = false;
        private DispatcherTimer? _searchTimer;
        private DispatcherTimer? _nodeStatusTimer;

        public TaskListPage()
        {
            this.InitializeComponent();
            _searchTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(300) };
            _searchTimer.Tick += (s, e) =>
            {
                _searchTimer.Stop();
                ViewModel.SearchTasks(QuickTitleInput.Text);
            };
        }

        protected override async void OnNavigatedTo(NavigationEventArgs e)
        {
            base.OnNavigatedTo(e);

            var (_, settings) = SettingsService.LoadSettings();
            var missingSettings = new System.Collections.Generic.List<string>();
            if (string.IsNullOrEmpty(settings.LocalRootPath))
                missingSettings.Add("Đường dẫn OneDrive local (task thường)");
            if (string.IsNullOrEmpty(settings.PrivateRootPath))
                missingSettings.Add("Đường dẫn thư mục mật (task private)");

            if (missingSettings.Count > 0)
            {
                var configDialog = new ContentDialog
                {
                    Title = "Thiếu cấu hình",
                    Content = $"Các mục sau chưa được cấu hình:\n\n{string.Join("\n", missingSettings)}\n\nVui lòng cấu hình trước khi sử dụng.",
                    PrimaryButtonText = "Đi đến Cài đặt",
                    CloseButtonText = "Thoát",
                    XamlRoot = this.XamlRoot
                };
                if (await configDialog.ShowAsync() == ContentDialogResult.Primary)
                    Frame?.Navigate(typeof(SettingsPage));
                return;
            }

            try
            {
                if (!_isInitialized)
                {
                    _leaderService = new LeaderElectionService();

                    // Khởi tạo ViewModel/ApiService trước (chưa cần mode cuối cùng)
                    ViewModel.Initialize(
                        ConfigLoader.CurrentUser,
                        DateTime.Now.Year,
                        Microsoft.UI.Dispatching.DispatcherQueue.GetForCurrentThread(),
                        this.Frame
                    );

                    // Chạy song song: load task từ JSON local + Leader Election
                    ViewModel.ApiService.SetMode(ApiMode.Standalone);
                    var electionTask = _leaderService.InitializeAsync();
                    var loadTask = ViewModel.LoadTasksAsync();

                    // Đợi election xong
                    await electionTask;
                    ViewModel.SetLeaderElectionService(_leaderService);

                    // Set mode thật dựa trên kết quả election
                    if (_leaderService.Mode == "host")
                    {
                        ViewModel.ApiService.SetMode(ApiMode.Host);
                    }
                    else if (_leaderService.Mode == "client" && _leaderService.HostBaseUrl != null)
                    {
                        ViewModel.ApiService.SetMode(ApiMode.Client, _leaderService.HostBaseUrl);
                    }
                    else
                    {
                        ViewModel.ApiService.SetMode(ApiMode.Standalone);
                    }

                    // Nếu là Client, reload task từ host HTTP; nếu không, đợi load local xong
                    if (ViewModel.ApiService.CurrentMode == ApiMode.Client)
                    {
                        await ViewModel.LoadTasksAsync();
                    }
                    else
                    {
                        await loadTask;
                    }

                    ViewModel.StartAutoRefresh();

                    _lanService = new LanTransferService();
                    _lanService.ServerReady += () => DispatcherQueue.TryEnqueue(() => UpdateSystemStatusUI());

                    string? rootPath = ConfigLoader.GetPathForCurrentUser();
                    if (!string.IsNullOrEmpty(rootPath) && _leaderService.IsLanConnected)
                    {
                        _ = _lanService.StartAsync(rootPath);
                    }

                    // Theo dõi mode changes từ reconciliation loop
                    _leaderService.ModeChanged += OnLeaderModeChanged;

                    UpdateSystemStatusUI();

                    _nodeStatusTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(5) };
                    _nodeStatusTimer.Tick += (_, _) => UpdateNodeStatusUI();
                    _nodeStatusTimer.Start();

                    _isInitialized = true;
                }

                await InitializeDataAsync();
                UpdateRequestsBadge();
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"[TaskListPage] LỖI OnNavigatedTo: {ex}");
            }
        }

        private async Task InitializeDataAsync()
        {
            try
            {
                string currentUser = ConfigLoader.CurrentUser;
                var (_, userSettings) = SettingsService.LoadSettings();

                LoggedInUserText.Text = string.IsNullOrEmpty(currentUser) ? "Chưa đăng nhập" : currentUser;
                UserRoleText.Text = ViewModel.IsAdmin ? "Trưởng phòng (Admin)" : "Chuyên viên";
                UserInitialText.Text = !string.IsNullOrEmpty(currentUser) ? currentUser.Substring(0, 1).ToUpper() : "U";

                // Ẩn nút tạo mới nếu là Hoangbh
                if (string.Equals(currentUser, "hoangbh", StringComparison.OrdinalIgnoreCase))
                {
                    NewTaskButton.Visibility = Visibility.Collapsed;
                }

                await ViewModel.LoadTasksAsync();
                RefreshKpiAndFooter();
                UpdateSystemStatusUI();
                RecentActivityFrame.Navigate(typeof(RecentActivityView), ViewModel);

                // Kiểm tra email giao việc
                await ViewModel.CheckEmailAssignmentsAsync();
                ViewModel.CreateTaskRequested += OnCreateTaskFromEmail;
                UpdateEmailBellTooltip();
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"[LỖI] Lỗi nạp data: {ex.Message}");
            }
        }

        protected override async void OnNavigatedFrom(NavigationEventArgs e)
        {
            base.OnNavigatedFrom(e);
            ViewModel.StopAutoRefresh();
            _nodeStatusTimer?.Stop();
            if (_leaderService != null)
                await _leaderService.PrepareShutdownAsync();
            _lanService?.Stop();
            _isInitialized = false;
        }

        private void RefreshKpiAndFooter()
        {
            UpdatePaginationUI();
            TotalBadge.Value = ViewModel.TotalCount;
            DoingBadge.Value = ViewModel.DoingCount;
            SentBadge.Value = ViewModel.SentCount;
            OverdueBadge.Value = ViewModel.OverdueCount;
            DoneBadge.Value = ViewModel.DoneCount;
        }

        private void OnDisplayModeChanged(NavigationView sender, NavigationViewDisplayModeChangedEventArgs args)
        {
            bool isCompact = args.DisplayMode == NavigationViewDisplayMode.Compact;

            UserTextPanel.Visibility = isCompact ? Visibility.Collapsed : Visibility.Visible;
            UserBorder.Background = isCompact
                ? new SolidColorBrush(Microsoft.UI.Colors.Transparent)
                : (Brush)Application.Current.Resources["LayerFillColorDefaultBrush"];
            UserBorder.BorderThickness = isCompact ? new Thickness(0) : new Thickness(1);
            UserBorder.Padding = isCompact ? new Thickness(0) : new Thickness(10, 6, 10, 6);
            FooterButtonPanel.Orientation = isCompact ? Orientation.Vertical : Orientation.Horizontal;
        }

        private void UpdatePaginationUI()
        {
            PageInfoText.Text = $"Trang {ViewModel.CurrentPage} / {ViewModel.TotalPages}";
            TotalInfoText.Text = $"({ViewModel.TotalFilteredCount} hồ sơ)";
            PrevPageButton.IsEnabled = ViewModel.HasPrevPage;
            NextPageButton.IsEnabled = ViewModel.HasNextPage;
        }

        private void UpdateSystemStatusUI()
        {
            string mode = _leaderService?.Mode ?? "standalone";
            string ip = LanTransferService.GetLanIp();

            (string label, string color) = mode switch
            {
                "host" => ($"🔵 Host · {ip}:{ConfigLoader.ApiPort}", "#22C55E"),
                "client" => ($"🟢 Client · {ip}:{ConfigLoader.ApiPort}", "#3B82F6"),
                _ => ($"🟡 Standalone · {ip}", "#F59E0B")
            };

            if (mode != "standalone" && _lanService != null && !_lanService.IsTcpListening())
            {
                color = "#EF4444";
                label = mode switch
                {
                    "host" => $"🔴 Host · {ip}:{ConfigLoader.ApiPort} | DOWN",
                    "client" => $"🔴 Client · {ip}:{ConfigLoader.ApiPort} | DOWN",
                    _ => label
                };
            }

            var c = Windows.UI.Color.FromArgb(255,
                byte.Parse(color[1..3], System.Globalization.NumberStyles.HexNumber),
                byte.Parse(color[3..5], System.Globalization.NumberStyles.HexNumber),
                byte.Parse(color[5..7], System.Globalization.NumberStyles.HexNumber));

            StatusDot.Fill = new Microsoft.UI.Xaml.Media.SolidColorBrush(c);
            SystemStatusCompact.Text = label;
        }

        private void UpdateNodeStatusUI()
        {
            var snapshot = _leaderService?.LastNodeSnapshot;
            if (snapshot == null || snapshot.Count == 0)
            {
                NodeStatusList.Text = "(không có node nào)";
                NodeStatusTitle.Text = _leaderService?.Mode switch
                {
                    "host" => "🟢 HOST",
                    "client" => "🟢 CLIENT",
                    _ => "🟡 STANDALONE"
                };
                return;
            }

            var mode = _leaderService?.Mode ?? "standalone";
            string myNodeId = LeaderElectionService.CurrentNodeId;
            var now = DateTime.UtcNow;

            var ordered = snapshot
                .OrderBy(n => n.NodeId == myNodeId ? 0 : 1)
                .ThenBy(n => LeaderElectionService.GetUserPriority(n.UserName))
                .ToList();

            var lines = new System.Text.StringBuilder();
            foreach (var node in ordered)
            {
                bool isSelf = node.NodeId == myNodeId;
                bool alive = false;
                int leaseSec = 0;
                if (node.Status == "active" &&
                    DateTime.TryParse(node.LeaseExpire, null, System.Globalization.DateTimeStyles.RoundtripKind, out var expire) &&
                    expire > now)
                {
                    alive = true;
                    leaseSec = (int)(expire - now).TotalSeconds;
                }

                string icon = isSelf ? "🟢" : alive ? "🔵" : "⚫";
                string lease = alive ? $"lease {leaseSec}s" : "expired";
                string label = isSelf ? $"▶ {node.UserName}_{node.MachineName}" : $"  {node.UserName}_{node.MachineName}";
                lines.AppendLine($"{icon} {label}  ({lease})");
            }

            NodeStatusTitle.Text = mode.ToUpperInvariant() switch
            {
                "HOST" => $"🟢 HOST  ({myNodeId})",
                "CLIENT" => $"🔵 CLIENT  ({myNodeId})",
                _ => "🟡 STANDALONE"
            };
            NodeStatusList.Text = lines.ToString();
        }

        private void OnLeaderModeChanged(string mode)
        {
            DispatcherQueue.TryEnqueue(async () =>
            {
                try
                {
                    if (mode == "host")
                    {
                        if (_lanService?.IsRunning != true)
                        {
                            string? root = ConfigLoader.GetPathForCurrentUser();
                            if (!string.IsNullOrEmpty(root))
                                _ = _lanService?.StartAsync(root);
                        }
                        ViewModel.ApiService.SetMode(ApiMode.Host);
                    }
                    else if (mode == "client")
                    {
                        _lanService?.Stop();
                        if (_leaderService?.HostBaseUrl != null)
                            ViewModel.ApiService.SetMode(ApiMode.Client, _leaderService.HostBaseUrl);
                    }
                    else
                    {
                        _lanService?.Stop();
                        ViewModel.ApiService.SetMode(ApiMode.Standalone);
                    }
                    UpdateSystemStatusUI();
                }
                catch (Exception ex)
                {
                    System.Diagnostics.Debug.WriteLine($"[TaskListPage] ModeChanged handler error: {ex.Message}");
                }
            });
        }

        private void UpdateRequestsBadge()
        {
            string currentUser = ConfigLoader.CurrentUser;
            bool isOwner = string.Equals(currentUser, "hieuna", StringComparison.OrdinalIgnoreCase) ||
                           string.Equals(currentUser, "hoangbh", StringComparison.OrdinalIgnoreCase);
            if (!isOwner)
            {
                RequestsBadge.Visibility = Visibility.Collapsed;
                return;
            }

            var service = new TaskApp_WinUI3.Services.PermissionRequestService(currentUser);
            int count = service.GetPendingCount();
            RequestsBadge.Visibility = count > 0 ? Visibility.Visible : Visibility.Collapsed;
            RequestsCountText.Text = count.ToString();
        }

        private static string MapCategoryFromUI(ComboBox comboBox)
        {
            string display = (comboBox.SelectedItem as ComboBoxItem)?.Content?.ToString() ?? "khac";
            return display switch
            {
                "Dự toán" => "du_toan",
                "Đấu thầu" => "dau_thau",
                "Thẩm tra" => "tham_tra",
                _ => "khac"
            };
        }

        // Đảm bảo tên hàm khớp với XAML: Click="OnCreateNewTaskClick"
        private async void OnCreateNewTaskClick(object sender, RoutedEventArgs e)
        {
            string currentUser = ConfigLoader.CurrentUser;

            // 1. Kiểm tra PrivateRootPath (đã được auto-derive ở LoginPage)
            var (_, userSettings) = SettingsService.LoadSettings();
            bool hasPrivatePath = !string.IsNullOrEmpty(userSettings.PrivateRootPath) 
                && Directory.Exists(userSettings.PrivateRootPath);

            if (!hasPrivatePath)
            {
                await ShowErrorDialog("Chưa cấu hình hồ sơ mật",
                    "Không tìm thấy thư mục hồ sơ mật.\nVui lòng vào Cài đặt để kiểm tra đường dẫn.");
                return;
            }

            // 2. Tạo form nhập task
            var form = new NewTaskForm();
            form.ReceiveDateInput.Date = DateTimeOffset.Now;
            string defaultCat = MapCategoryFromUI(form.CategoryInput);
            form.DeadlineInput.Date = DateTimeOffset.Now.AddDays(SettingsService.GetDefaultDeadlineDays(defaultCat));

            form.PrivateCheck.IsEnabled = hasPrivatePath;
            form.PrivateCheck.IsChecked = hasPrivatePath;

            form.CategoryInput.SelectionChanged += (_, _) =>
            {
                string cat = MapCategoryFromUI(form.CategoryInput);
                form.DeadlineInput.Date = DateTimeOffset.Now.AddDays(SettingsService.GetDefaultDeadlineDays(cat));
            };

            ContentDialog dialog = new()
            {
                Title = "Thêm hồ sơ thẩm định mới",
                PrimaryButtonText = "Lưu hồ sơ",
                CloseButtonText = "Hủy",
                DefaultButton = ContentDialogButton.Primary,
                Content = form,
                XamlRoot = this.XamlRoot
            };

            // 3. Xử lý lưu — giữ dialog mở khi có lỗi, hiển thị lỗi inline
            dialog.PrimaryButtonClick += async (s, args) =>
            {
                args.Cancel = true;
                form.ErrorText.Visibility = Visibility.Collapsed;

                if (string.IsNullOrWhiteSpace(form.TitleInput.Text))
                {
                    form.ErrorText.Text = "Tên hồ sơ không được để trống.";
                    form.ErrorText.Visibility = Visibility.Visible;
                    return;
                }

                string category = MapCategoryFromUI(form.CategoryInput);
                string groupId = form.GroupCodeInput.Text?.Trim() ?? string.Empty;

                if ((category == "dau_thau" || category == "tham_tra") && string.IsNullOrEmpty(groupId))
                {
                    form.ErrorText.Text = "Loại hồ sơ này bắt buộc nhập Mã nhóm.";
                    form.ErrorText.Visibility = Visibility.Visible;
                    return;
                }

                DateTime receiveDate = form.ReceiveDateInput.Date?.DateTime ?? DateTime.Today;
                DateTime dueDate = receiveDate.AddDays(1);
                string cat = MapCategoryFromUI(form.CategoryInput);
                DateTime deadline = form.DeadlineInput.Date?.DateTime ?? receiveDate.AddDays(SettingsService.GetDefaultDeadlineDays(cat));

                bool isPrivate = form.PrivateCheck.IsChecked == true && form.PrivateCheck.IsEnabled;
                string? targetUser = isPrivate ? currentUser : null;

                dialog.IsPrimaryButtonEnabled = false;

                try
                {
                    var (success, error) = await ViewModel.CreateTaskAsync(
                        form.TitleInput.Text.Trim(), category, groupId,
                        receiveDate.ToString("dd/MM/yyyy"),
                        dueDate.ToString("dd/MM/yyyy"),
                        deadline.ToString("dd/MM/yyyy"),
                        targetUser);

                    if (success)
                    {
                        dialog.Hide();
                        RefreshKpiAndFooter();
                        ShowNotification("Thành công", $"Đã tạo hồ sơ \"{form.TitleInput.Text.Trim()}\".");
                    }
                    else
                    {
                        form.ErrorText.Text = error ?? "Không thể lưu hồ sơ mới.";
                        form.ErrorText.Visibility = Visibility.Visible;
                        dialog.IsPrimaryButtonEnabled = true;
                    }
                }
                catch (Exception ex)
                {
                    form.ErrorText.Text = $"Lỗi: {ex.Message}";
                    form.ErrorText.Visibility = Visibility.Visible;
                    dialog.IsPrimaryButtonEnabled = true;
                }
            };

            try
            {
                await dialog.ShowAsync();
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"[LỖI] Không thể hiển thị dialog: {ex.Message}");
            }
        }

        private async void OnQuickCreateClick(object sender, RoutedEventArgs e)
        {
            string currentUser = ConfigLoader.CurrentUser;
            string title = QuickTitleInput.Text?.Trim() ?? string.Empty;
            if (string.IsNullOrEmpty(title))
            {
                QuickTitleInput.Focus(FocusState.Programmatic);
                return;
            }

            // Kiểm tra PrivateRootPath (đã được auto-derive ở LoginPage)
            if (_quickIsPrivate)
            {
                var (_, userSettings) = SettingsService.LoadSettings();
                if (string.IsNullOrEmpty(userSettings.PrivateRootPath) 
                    || !Directory.Exists(userSettings.PrivateRootPath))
                {
                    await ShowErrorDialog("Chưa cấu hình hồ sơ mật",
                        "Không tìm thấy thư mục hồ sơ mật.\nVui lòng vào Cài đặt để kiểm tra đường dẫn.");
                    return;
                }
            }

            string category = MapCategoryFromUI(QuickCategoryInput);
            string groupId = QuickGroupInput.Text?.Trim() ?? string.Empty;

            if (QuickDeadlineDate.Date == null)
                QuickDeadlineDate.Date = DateTimeOffset.Now.AddDays(SettingsService.GetDefaultDeadlineDays(category));

            if ((category == "dau_thau" || category == "tham_tra") && string.IsNullOrEmpty(groupId))
            {
                await ShowErrorDialog("Lỗi", "Loại hồ sơ này bắt buộc nhập Mã nhóm.");
                return;
            }

            DateTime receiveDate = QuickReceiveDate.Date?.DateTime ?? DateTime.Today;
            string cat = MapCategoryFromUI(QuickCategoryInput);
            DateTime deadline = QuickDeadlineDate.Date?.DateTime ?? receiveDate.AddDays(SettingsService.GetDefaultDeadlineDays(cat));
            DateTime dueDate = receiveDate.AddDays(1);

            var (success, error) = await ViewModel.CreateTaskAsync(
                title, category, groupId,
                receiveDate.ToString("dd/MM/yyyy"),
                dueDate.ToString("dd/MM/yyyy"),
                deadline.ToString("dd/MM/yyyy"),
                _quickIsPrivate ? currentUser : null);

            if (success)
            {
                QuickTitleInput.Text = string.Empty;
                QuickGroupInput.Text = string.Empty;
                QuickReceiveDate.Date = null;
                QuickDeadlineDate.Date = null;
                QuickCategoryInput.SelectedIndex = 0;
                RefreshKpiAndFooter();
                ShowNotification("Thành công", $"Đã tạo hồ sơ \"{title}\".");
            }
            else
            {
                await ShowErrorDialog("Lỗi", error ?? "Không thể tạo hồ sơ.");
            }
        }

        private void OnQuickSendClick(object sender, RoutedEventArgs e)
        {
            if (sender is Button button && button.DataContext is TaskItem task)
            {
                OnMenuStatusGuiYkienClick(task);
            }
        }

        private void OnQuickDoneClick(object sender, RoutedEventArgs e)
        {
            if (sender is Button button && button.DataContext is TaskItem task)
            {
                OnMenuStatusXongClick(task);
            }
        }

        private async void OnSentCompleteClick(object sender, RoutedEventArgs e)
        {
            if (sender is Button button && button.DataContext is TaskItem task)
            {
                var finalDialog = new FinalReviewDialog(task) { XamlRoot = this.XamlRoot };
                if (await finalDialog.ShowAsync() == ContentDialogResult.Primary)
                {
                    // Thêm dấu ! sau TaskService để C# biết cả ViewModel và TaskService đều chắc chắn không null
                    var (success, msg) = await ViewModel!.TaskService!.FinalizeTaskAsync(task, finalDialog.Result);
                    if (success)
                    {
                        await ViewModel.LoadTasksAsync();
                        ViewModel.ApplyFilter("all");
                        RefreshKpiAndFooter();
                        ShowNotification("Hoàn thành", $"Hồ sơ \"{task.Title}\" đã được rà soát hoàn tất.");
                        await AskAndExportWordReportAsync(task);
                    }
                    else
                    {
                        await ShowErrorDialog("Lỗi", msg);
                    }
                }
            }
        }

        private async void OnReceiveBackClick(object sender, RoutedEventArgs e)
        {
            if (sender is Button button && button.DataContext is TaskItem task)
            {
                var (success, msg) = await ViewModel!.TaskService!.UpdateStatusAsync(task, "doing");
                if (success)
                {
                    await ViewModel.LoadTasksAsync();
                    ViewModel.ApplyFilter(ViewModel.CurrentFilter);
                    RefreshKpiAndFooter();
                    ShowNotification("Đã nhận lại", $"Đã nhận lại hồ sơ \"{task.Title}\" về xử lý.");
                }
                else
                {
                    await ShowErrorDialog("Lỗi", msg);
                }
            }
        }

        private void OnQuickTitleChanged(object sender, TextChangedEventArgs e)
        {
            _searchTimer?.Stop();
            _searchTimer?.Start();
        }

        private void OnContentSizeChanged(object sender, SizeChangedEventArgs e)
        {
            bool isNarrow = e.NewSize.Width < 900;
            VisualStateManager.GoToState(this, isNarrow ? "NarrowState" : "WideState", true);
        }

        private void OnQuickPrivateToggleChanged(object sender, RoutedEventArgs e)
        {
            if (_isUpdatingToggle) return;
            if (QuickPrivateToggle == null || QuickPrivateToggleStack == null ||
                QuickPrivateIcon == null || QuickPrivateLabel == null ||
                QuickPrivateStackIcon == null || QuickPrivateStackLabel == null)
            {
                return;
            }

            _isUpdatingToggle = true;
            try
            {
                bool isPrivate = (sender as ToggleButton)?.IsChecked == true;
                _quickIsPrivate = isPrivate;

                string icon = isPrivate ? "🔒" : "📄";
                string label = isPrivate ? "Mật" : "Thường";
                string tooltip = isPrivate ? "Hồ sơ mật" : "Hồ sơ thường";

                QuickPrivateIcon.Text = icon;
                QuickPrivateLabel.Text = label;
                ToolTipService.SetToolTip(QuickPrivateToggle, tooltip);

                QuickPrivateStackIcon.Text = icon;
                QuickPrivateStackLabel.Text = label;
                ToolTipService.SetToolTip(QuickPrivateToggleStack, tooltip);

                if (QuickPrivateToggle.IsChecked != isPrivate)
                    QuickPrivateToggle.IsChecked = isPrivate;
                if (QuickPrivateToggleStack.IsChecked != isPrivate)
                    QuickPrivateToggleStack.IsChecked = isPrivate;
            }
            finally
            {
                _isUpdatingToggle = false;
            }
        }

        private void OnQuickCategoryChanged(object sender, SelectionChangedEventArgs e)
        {
            if (QuickDeadlineDate == null) return;
            string cat = MapCategoryFromUI(QuickCategoryInput);
            QuickDeadlineDate.Date = DateTimeOffset.Now.AddDays(SettingsService.GetDefaultDeadlineDays(cat));
        }

        private void OnQuickCategoryStackChanged(object sender, SelectionChangedEventArgs e)
        {
            if (QuickDeadlineDateStack == null) return;
            string cat = MapCategoryFromUI(QuickCategoryInputStack);
            QuickDeadlineDateStack.Date = DateTimeOffset.Now.AddDays(SettingsService.GetDefaultDeadlineDays(cat));
        }

        private async void OnQuickCreateClickStack(object sender, RoutedEventArgs e)
        {
            string title = QuickTitleInputStack.Text?.Trim() ?? string.Empty;
            if (string.IsNullOrEmpty(title))
            {
                QuickTitleInputStack.Focus(FocusState.Programmatic);
                return;
            }

            var (_, userSettings) = SettingsService.LoadSettings();
            string category = MapCategoryFromUI(QuickCategoryInputStack);
            string groupId = QuickGroupInputStack.Text?.Trim() ?? string.Empty;

            if (QuickDeadlineDateStack.Date == null)
                QuickDeadlineDateStack.Date = DateTimeOffset.Now.AddDays(SettingsService.GetDefaultDeadlineDays(category));

            DateTime receiveDate = QuickReceiveDateStack.Date?.DateTime ?? DateTime.Today;
            string cat = MapCategoryFromUI(QuickCategoryInputStack);
            DateTime deadline = QuickDeadlineDateStack.Date?.DateTime ?? receiveDate.AddDays(SettingsService.GetDefaultDeadlineDays(cat));
            DateTime dueDate = receiveDate.AddDays(1);

            var (success, error) = await ViewModel.CreateTaskAsync(
                title, category, groupId,
                receiveDate.ToString("dd/MM/yyyy"),
                dueDate.ToString("dd/MM/yyyy"),
                deadline.ToString("dd/MM/yyyy"),
                _quickIsPrivate ? ConfigLoader.CurrentUser : null);

            if (success)
            {
                QuickTitleInputStack.Text = string.Empty;
                QuickGroupInputStack.Text = string.Empty;
                QuickReceiveDateStack.Date = null;
                QuickDeadlineDateStack.Date = null;
                QuickCategoryInputStack.SelectedIndex = 0;
                RefreshKpiAndFooter();
                ShowNotification("Thành công", $"Đã tạo hồ sơ \"{title}\".");
            }
            else
            {
                await ShowErrorDialog("Lỗi", error ?? "Không thể tạo hồ sơ.");
            }
        }

        private void OnLogoutClick(object sender, RoutedEventArgs e)
        {
            ConfigLoader.CurrentUser = string.Empty;
            this.Frame?.Navigate(typeof(LoginPage));
        }

        private void OnUserPillTapped(object sender, TappedRoutedEventArgs e)
        {
            ShowAllToggle.IsChecked = ViewModel.ShowAllTasks;
            FlyoutBase.ShowAttachedFlyout((FrameworkElement)sender);
        }

        private void OnShowAllToggleClick(object sender, RoutedEventArgs e)
        {
            ViewModel.ShowAllTasks = ShowAllToggle.IsChecked;
            ViewModel.ApplyFilter(ViewModel.CurrentFilter);
            RefreshKpiAndFooter();
        }

        private void OnNavSelectionChanged(NavigationView sender, NavigationViewSelectionChangedEventArgs args)
        {
            if (args.SelectedItem is NavigationViewItem item && item.Tag is string filter)
            {
                if (filter == "dashboard")
                {
                    ActivitySplitView.Visibility = Visibility.Collapsed;
                    DashboardFrame.Visibility = Visibility.Visible;
                    DashboardFrame.Navigate(typeof(DashboardPage), ViewModel);
                }
                else
                {
                    DashboardFrame.Visibility = Visibility.Collapsed;
                    ActivitySplitView.Visibility = Visibility.Visible;
                    ViewModel.ApplyFilter(filter);
                    RefreshKpiAndFooter();
                }
            }
        }

        private void OnPrevPageClick(object sender, RoutedEventArgs e)
        {
            ViewModel.PrevPage();
            UpdatePaginationUI();
        }

        private void OnNextPageClick(object sender, RoutedEventArgs e)
        {
            ViewModel.NextPage();
            UpdatePaginationUI();
        }

        // Đảm bảo tên hàm khớp với XAML: Click="OnFilterClick"
        private void OnFilterClick(object sender, RoutedEventArgs e)
        {
            if (sender is MenuFlyoutItem { Tag: string filterType })
            {
                ViewModel.ApplyFilter(filterType);
            }
        }

        private MenuFlyout BuildTaskFlyout(TaskItem task)
        {
            var flyout = new MenuFlyout();

            flyout.Items.Add(new MenuFlyoutItem
            {
                Text = "Mở thư mục OneDrive",
                Icon = new FontIcon { Glyph = "\uE8B7" },
                Tag = task
            });
            flyout.Items.Add(new MenuFlyoutItem
            {
                Text = "Gửi ý kiến",
                Icon = new FontIcon { Glyph = "\uE736" },
                Tag = task
            });
            bool isCompleted = string.Equals(task.Status, "done", StringComparison.OrdinalIgnoreCase);
            flyout.Items.Add(new MenuFlyoutItem
            {
                Text = isCompleted ? "Rà soát lại tiến độ" : "Hoàn thành",
                Icon = new FontIcon { Glyph = "\uE73E" },
                Tag = task
            });
            flyout.Items.Add(new MenuFlyoutItem
            {
                Text = "Chỉnh sửa",
                Icon = new FontIcon { Glyph = "\uE70F" },
                Tag = task
            });

            flyout.Items.Add(new MenuFlyoutSeparator());

            flyout.Items.Add(new MenuFlyoutItem
            {
                Text = "Lịch sử",
                Icon = new FontIcon { Glyph = "\uE81C" },
                Tag = task
            });

            if (ViewModel.CanManagePermissions(task))
                flyout.Items.Add(new MenuFlyoutItem { Text = "Quản lý quyền", Icon = new FontIcon { Glyph = "\uE715" }, Tag = task });
            else
                flyout.Items.Add(new MenuFlyoutItem { Text = "Yêu cầu quyền truy cập", Icon = new FontIcon { Glyph = "\uE715" }, Tag = task });

            flyout.Items.Add(new MenuFlyoutItem
            {
                Text = "Link chuyển file",
                Icon = new FontIcon { Glyph = "\uE71B" },
                Tag = task
            });

            if (string.Equals(task.Status, "done", StringComparison.OrdinalIgnoreCase)
                && task.FinalReport?.Count > 0)
            {
                flyout.Items.Add(new MenuFlyoutSeparator());
                flyout.Items.Add(new MenuFlyoutItem
                {
                    Text = "📑 Xuất Mẫu 01 TTD",
                    Icon = new FontIcon { Glyph = "\uE736" },
                    Tag = task
                });
                flyout.Items.Add(new MenuFlyoutItem
                {
                    Text = "📦 Lưu file PDF vào Kho lưu trữ",
                    Icon = new FontIcon { Glyph = "\uE8B7" },
                    Tag = task
                });
            }

            flyout.Items.Add(new MenuFlyoutSeparator());

            flyout.Items.Add(new MenuFlyoutItem
            {
                Text = "Xóa",
                Icon = new FontIcon { Glyph = "\uE74D" },
                Tag = task
            });

            foreach (var item in flyout.Items.OfType<MenuFlyoutItem>())
            {
                item.Click += OnFlyoutItemClick;
            }
            return flyout;
        }

        private void OnItemRightTapped(object sender, Microsoft.UI.Xaml.Input.RightTappedRoutedEventArgs e)
        {
            System.Diagnostics.Debug.WriteLine($"[RightTapped] sender={sender?.GetType().Name} DataContext={(sender is FrameworkElement fe ? fe.DataContext?.GetType().Name : "null")}");

            if (sender is not FrameworkElement element) return;

            // Try DataContext trực tiếp (DataTemplate item)
            TaskItem? task = element.DataContext as TaskItem;

            // Fallback: tìm ListViewItem cha và lấy Content
            if (task == null)
            {
                System.Diagnostics.Debug.WriteLine("[RightTapped] DataContext null, walking up to ListViewItem...");
                DependencyObject? current = element;
                while (current != null)
                {
                    if (current is ListViewItem lvi)
                    {
                        task = lvi.Content as TaskItem;
                        System.Diagnostics.Debug.WriteLine($"[RightTapped] Found ListViewItem, Content={(task != null ? task.Title : "null")}");
                        break;
                    }
                    current = VisualTreeHelper.GetParent(current);
                }
            }

            if (task != null)
            {
                try
                {
                    var flyout = BuildTaskFlyout(task);
                    System.Diagnostics.Debug.WriteLine($"[RightTapped] Flyout built with {flyout.Items.Count} items for task={task.Title}");
                    var point = e.GetPosition(element);
                    flyout.ShowAt(element, point);
                    e.Handled = true;
                }
                catch (Exception ex)
                {
                    System.Diagnostics.Debug.WriteLine($"[RightTapped] ERROR: {ex.GetType().Name}: {ex.Message}");
                }
            }
            else
            {
                System.Diagnostics.Debug.WriteLine("[RightTapped] FAILED to resolve TaskItem from any source");
            }
        }

        private void OnItemDoubleTapped(object sender, DoubleTappedRoutedEventArgs e)
        {
            if (sender is not FrameworkElement element) return;

            TaskItem? task = element.DataContext as TaskItem;
            if (task == null)
            {
                DependencyObject? current = element;
                while (current != null)
                {
                    if (current is ListViewItem lvi)
                    {
                        task = lvi.Content as TaskItem;
                        break;
                    }
                    current = VisualTreeHelper.GetParent(current);
                }
            }

            if (task != null)
            {
                Frame?.Navigate(typeof(FileExplorerPage), task);
                e.Handled = true;
            }
        }

        private void OnMenuMoreClick(object sender, RoutedEventArgs e)
        {
            if (sender is Button button && button.DataContext is TaskItem task)
            {
                BuildTaskFlyout(task).ShowAt(button);
            }
        }

        private void OnFlyoutItemClick(object sender, RoutedEventArgs e)
        {
            if (sender is MenuFlyoutItem item && item.Tag is TaskItem task)
            {
                string text = item.Text;
                if (text.Contains("OneDrive", StringComparison.OrdinalIgnoreCase)) OnMenuOpenFolderClick(task);
                else if (text.Contains("ý kiến", StringComparison.OrdinalIgnoreCase)) OnMenuStatusGuiYkienClick(task);
                else if (text.Contains("Hoàn thành", StringComparison.OrdinalIgnoreCase) || text.Contains("Rà soát", StringComparison.OrdinalIgnoreCase)) OnMenuStatusXongClick(task);
                else if (text.Contains("Chỉnh sửa", StringComparison.OrdinalIgnoreCase)) OnMenuEditTaskClick(task);
                else if (text.Contains("Lịch sử", StringComparison.OrdinalIgnoreCase)) OnHistoryClick(task);
                else if (text.Contains("yêu cầu", StringComparison.OrdinalIgnoreCase)) OnRequestAccessClick(task);
                else if (text.Contains("quyền", StringComparison.OrdinalIgnoreCase)) OnPermissionClick(task);
                else if (text.Contains("chuyển", StringComparison.OrdinalIgnoreCase)) OnTransferLinkClick(task);
                else if (text.Contains("Xuất Mẫu", StringComparison.OrdinalIgnoreCase)) OnReExportWordClick(task);
                else if (text.Contains("Kho lưu trữ", StringComparison.OrdinalIgnoreCase)) OnSavePdfToVaultClick(task);
                else if (text.Contains("Xóa", StringComparison.OrdinalIgnoreCase)) OnMenuDeleteTaskClick(task);
            }
        }

        private async void OnRequestAccessClick(TaskItem task)
        {
            if (task == null) return;
            var dialog = new RequestAccessDialog(task)
            {
                XamlRoot = this.XamlRoot
            };
            await dialog.ShowAsync();
        }

        private async void OnRequestsBadgeClick(object sender, RoutedEventArgs e)
        {
            IntPtr hWnd = IntPtr.Zero;
            if (this.XamlRoot?.ContentIslandEnvironment != null)
            {
                var windowId = this.XamlRoot.ContentIslandEnvironment.AppWindowId;
                hWnd = Microsoft.UI.Win32Interop.GetWindowFromWindowId(windowId);
            }
            if (hWnd == IntPtr.Zero)
                hWnd = System.Diagnostics.Process.GetCurrentProcess().MainWindowHandle;

            var dialog = new ApproveRequestsDialog(hWnd)
            {
                XamlRoot = this.XamlRoot
            };
            await dialog.ShowAsync();
            UpdateRequestsBadge();
        }

        private async void OnRefreshClick(object sender, RoutedEventArgs e)
        {
            ViewModel.InvalidateCache();
            await ViewModel.LoadTasksAsync();
            Bindings.Update();
            RefreshKpiAndFooter();
            UpdateSystemStatusUI();
            UpdateRequestsBadge();
            _ = ViewModel.CheckEmailAssignmentsAsync();
            UpdateEmailBellTooltip();
        }

        private void OnSettingsClick(object sender, RoutedEventArgs e)
        {
            this.Frame?.Navigate(typeof(SettingsPage), ViewModel);
        }

        private async void OnOpenFolderClick(object sender, RoutedEventArgs e)
        {
            if (sender is Button button && button.DataContext is TaskItem task)
            {
                var (error, fullPath) = ViewModel.OpenOneDriveFolder(task);
                if (error != null)
                    await HandleFolderOpenError(task, error, fullPath);
            }
        }

        private async void OnHistoryClick(TaskItem task)
        {
            if (task == null) return;
            var dialog = new TaskHistoryDialog(task, task.History)
            {
                XamlRoot = this.XamlRoot
            };
            await dialog.ShowAsync();
        }

        private async void OnPermissionClick(TaskItem task)
        {
            if (task == null) return;

            string? url = task.IsActuallyPrivate ? ConfigLoader.PrivateFolderUrl : ConfigLoader.SharedFolderUrl;
            if (string.IsNullOrEmpty(url))
            {
                ContentDialog errDialog = new()
                {
                    Title = "Chưa cấu hình OneDrive URL",
                    Content = task.IsActuallyPrivate
                        ? "Chưa cấu hình Private Folder URL cho hồ sơ mật. Hệ thống sẽ chuyển hướng bạn đến trang Cấu hình để thiết lập."
                        : "Chưa cấu hình Shared Folder URL cho hồ sơ thường. Hệ thống sẽ chuyển hướng bạn đến trang Cấu hình để thiết lập.",
                    CloseButtonText = "Đóng",
                    XamlRoot = this.XamlRoot
                };
                await errDialog.ShowAsync();

                this.Frame?.Navigate(typeof(SettingsPage));
                return;
            }

            IntPtr hWnd = IntPtr.Zero;
            if (this.XamlRoot?.ContentIslandEnvironment != null)
            {
                var windowId = this.XamlRoot.ContentIslandEnvironment.AppWindowId;
                hWnd = Microsoft.UI.Win32Interop.GetWindowFromWindowId(windowId);
            }
            if (hWnd == IntPtr.Zero)
                hWnd = System.Diagnostics.Process.GetCurrentProcess().MainWindowHandle;

            var dialog = new PermissionEditorDialog(task, hWnd)
            {
                XamlRoot = this.XamlRoot
            };
            await dialog.ShowAsync();
        }

        private async void OnTransferLinkClick(TaskItem task)
        {
            if (task == null || _lanService == null) return;

            if (!_lanService.IsRunning)
            {
                string errMsg = _lanService.LastError ?? "Máy chủ LAN chưa khởi động hoặc đã dừng.";
                await ShowErrorDialog("Lỗi kết nối LAN", $"{errMsg}\n\nVui lòng kiểm tra Debug Output (Output window / DebugView) để biết chi tiết.");
                return;
            }

            string link = _lanService.BuildTransferLink(task.Folder);
            string ip = LanTransferService.GetLanIp();
            var dialog = new TransferLinkDialog(link, task.Folder, ip)
            {
                XamlRoot = this.XamlRoot
            };
            await dialog.ShowAsync();
        }

        #region --- HÀM XỬ LÝ CONTEXT MENU ---

        private async void OnMenuOpenFolderClick(TaskItem task)
        {
            var (error, fullPath) = ViewModel.OpenOneDriveFolder(task);
            if (error != null)
                await HandleFolderOpenError(task, error, fullPath);
        }

        private async void OnMenuStatusGuiYkienClick(TaskItem task)
        {
            if (task == null || ViewModel.TaskService == null) return;

            var (success, msg) = await ViewModel.TaskService.UpdateStatusAsync(task, "sent");
            if (success)
            {
                await ViewModel.LoadTasksAsync();
                ViewModel.ApplyFilter(ViewModel.CurrentFilter);
                RefreshKpiAndFooter();
                ShowNotification("Đã gửi", $"Đã gửi ý kiến cho hồ sơ \"{task.Title}\".");
            }
            else
            {
                await ShowErrorDialog("Lỗi", msg);
            }
        }

        private async void OnMenuStatusXongClick(TaskItem task)
        {
            if (task == null || ViewModel.TaskService == null) return;

            var finalDialog = new FinalReviewDialog(task)
            {
                XamlRoot = this.XamlRoot
            };

            if (await finalDialog.ShowAsync() == ContentDialogResult.Primary)
            {
                var (success, msg) = await ViewModel.TaskService.FinalizeTaskAsync(task, finalDialog.Result);
                if (success)
                {
                    await ViewModel.LoadTasksAsync();
                    ViewModel.ApplyFilter("all");
                    RefreshKpiAndFooter();
                    await AskAndExportWordReportAsync(task);
                }
                else
                {
                    await ShowErrorDialog("Lỗi", msg);
                }
            }
        }

        private async void OnMenuEditTaskClick(TaskItem task)
        {
            if (task == null || ViewModel.TaskService == null) return;

            var titleBox = new TextBox { Header = "Tiêu đề", Text = task.Title };
            var groupIdBox = new TextBox { Header = "Mã nhóm", Text = task.GroupId };
            var deadlinePicker = new CalendarDatePicker
            {
                Header = "Hạn xử lý",
                PlaceholderText = "dd/MM/yyyy",
                DateFormat = "{day.integer}/{month.integer}/{year.full}",
                HorizontalAlignment = HorizontalAlignment.Stretch
            };
            if (DateTime.TryParseExact(TaskItem.NormalizeDateFormat(task.Deadline), "dd/MM/yyyy", null, System.Globalization.DateTimeStyles.None, out var parsedDeadline))
                deadlinePicker.Date = parsedDeadline;

            var editPanel = new StackPanel { Spacing = 8 };
            editPanel.Children.Add(titleBox);
            editPanel.Children.Add(groupIdBox);
            editPanel.Children.Add(deadlinePicker);

            var editDialog = new ContentDialog
            {
                Title = "Chỉnh sửa hồ sơ",
                PrimaryButtonText = "Lưu",
                CloseButtonText = "Hủy",
                DefaultButton = ContentDialogButton.Primary,
                XamlRoot = this.XamlRoot,
                Content = editPanel
            };

            if (await editDialog.ShowAsync() == ContentDialogResult.Primary)
            {
                var newData = new TaskItem
                {
                    Title = titleBox.Text,
                    GroupId = groupIdBox.Text,
                    Deadline = deadlinePicker.Date?.DateTime.ToString("dd/MM/yyyy") ?? ""
                };

                var (success, msg) = await ViewModel.TaskService.EditTaskAsync(task, newData);
                if (success)
                {
                    await ViewModel.LoadTasksAsync();
                    RefreshKpiAndFooter();
                    ShowNotification("Đã cập nhật", $"Đã cập nhật hồ sơ \"{task.Title}\".");
                }
                else
                {
                    await ShowErrorDialog("Lỗi", msg);
                }
            }
        }

        private async void OnMenuDeleteTaskClick(TaskItem task)
        {
            if (task == null) return;
            
            // 1. Kiểm tra trạng thái folder thông qua Service
            bool isFolderEmpty = ViewModel.TaskService?.IsFolderEmpty(task) ?? true;
            
            ContentDialog deleteDialog;
            if (isFolderEmpty)
            {
                deleteDialog = new()
                {
                    Title = "Xác nhận xóa hồ sơ",
                    Content = $"Bạn có chắc chắn muốn xóa hồ sơ: {task.Title}?\n\nThư mục của hồ sơ này hiện đang trống. Bạn có muốn xóa vĩnh viễn thư mục trống này trên OneDrive không?",
                    PrimaryButtonText = "Xóa & Xóa luôn Folder",
                    SecondaryButtonText = "Xóa (Giữ lại Folder)",
                    CloseButtonText = "Hủy",
                    DefaultButton = ContentDialogButton.Secondary,
                    XamlRoot = this.XamlRoot
                };
            }
            else
            {
                deleteDialog = new()
                {
                    Title = "Xác nhận xóa hồ sơ",
                    Content = $"Bạn có chắc chắn muốn xóa hồ sơ: {task.Title}?\n\nThư mục chứa tài liệu có dữ liệu nên sẽ được đổi tên thành '_đã xóa' để bảo vệ tài liệu (xóa mềm).",
                    PrimaryButtonText = "Xóa",
                    CloseButtonText = "Hủy",
                    DefaultButton = ContentDialogButton.Primary,
                    XamlRoot = this.XamlRoot
                };
            }

            var result = await deleteDialog.ShowAsync();
            if (result == ContentDialogResult.None)
            {
                return; // Dừng lại, không làm gì cả
            }

            // Chỉ xóa vĩnh viễn nếu folder trống và người dùng chọn "Xóa & Xóa luôn Folder" (Primary)
            bool deleteFolderPermanently = isFolderEmpty && (result == ContentDialogResult.Primary);
            
            var (success, msg) = await ViewModel.DeleteTaskAsync(task, deleteFolderPermanently);
            if (success)
            {
                RefreshKpiAndFooter();
                ShowNotification("Đã xóa", $"Hồ sơ \"{task.Title}\" đã được xóa.");
            }
            else
            {
                await ShowErrorDialog("Lỗi xóa hồ sơ", msg);
            }
        }

        private void ShowNotification(string title, string message, InfoBarSeverity severity = InfoBarSeverity.Success, int autoHideMs = 4000)
        {
            NotificationBar.Title = title;
            NotificationBar.Message = message;
            NotificationBar.Severity = severity;
            NotificationBar.IsOpen = true;

            if (autoHideMs > 0)
            {
                var tag = Guid.NewGuid().ToString();
                NotificationBar.Tag = tag;
                _ = Task.Run(async () =>
                {
                    await Task.Delay(autoHideMs);
                    DispatcherQueue.TryEnqueue(() =>
                    {
                        if (NotificationBar.Tag?.ToString() == tag)
                            NotificationBar.IsOpen = false;
                    });
                });
            }
        }

        private async Task ShowErrorDialog(string title, string content)
        {
            var tcs = new System.Threading.Tasks.TaskCompletionSource<bool>();
            this.DispatcherQueue.TryEnqueue(async () =>
            {
                int retries = 5;
                while (retries > 0)
                {
                    try
                    {
                        ContentDialog dialog = new()
                        {
                            Title = title,
                            Content = content,
                            CloseButtonText = "OK",
                            XamlRoot = this.XamlRoot
                        };
                        await dialog.ShowAsync();
                        tcs.SetResult(true);
                        return;
                    }
                    catch (System.Runtime.InteropServices.COMException ex) when (ex.Message.Contains("Only a single ContentDialog") || ex.HResult == unchecked((int)0x8000000A))
                    {
                        retries--;
                        System.Diagnostics.Debug.WriteLine($"[TaskListPage] Hộp thoại khác đang đóng, đang thử lại... Còn {retries} lần thử.");
                        await Task.Delay(300);
                    }
                    catch (Exception ex)
                    {
                        System.Diagnostics.Debug.WriteLine($"[TaskListPage] ShowErrorDialog Error: {ex.Message}");
                        tcs.SetException(ex);
                        return;
                    }
                }
                tcs.SetResult(false);
            });
            await tcs.Task;
        }

        private async Task HandleFolderOpenError(TaskItem task, string error, string? fullPath)
        {
            if (fullPath == null)
            {
                await ShowErrorDialog("Lỗi mở thư mục", error);
                return;
            }

            var dialog = new ContentDialog
            {
                Title = "Thư mục không tồn tại",
                Content = $"Thư mục của hồ sơ \"{task.Title}\" không tìm thấy tại:\n{fullPath}\n\nNguyên nhân: thư mục có thể đã bị xóa hoặc di chuyển.",
                PrimaryButtonText = "Tạo lại thư mục",
                SecondaryButtonText = "Xóa hồ sơ",
                CloseButtonText = "OK",
                XamlRoot = this.XamlRoot
            };
            var result = await dialog.ShowAsync();

            if (result == ContentDialogResult.Primary)
            {
                try
                {
                    System.IO.Directory.CreateDirectory(fullPath);
                    System.Diagnostics.Process.Start("explorer.exe", $"\"{fullPath}\"");
                }
                catch (Exception ex)
                {
                    await ShowErrorDialog("Lỗi tạo thư mục", $"Không thể tạo thư mục:\n{ex.Message}");
                }
            }
            else if (result == ContentDialogResult.Secondary)
            {
                await ViewModel.DeleteTaskAsync(task);
                await InitializeDataAsync();
            }
        }

        private void OnCloseSidebarClick(object sender, RoutedEventArgs e)
        {
            ViewModel.IsActivitySidebarOpen = false;
        }

        private async Task AskAndExportWordReportAsync(TaskItem task)
        {
            ContentDialog askDialog = new()
            {
                Title = "Xuất báo cáo",
                Content = "Bạn có muốn xuất báo cáo Mẫu 01D không?",
                PrimaryButtonText = "Có",
                CloseButtonText = "Không",
                DefaultButton = ContentDialogButton.Primary,
                XamlRoot = this.XamlRoot
            };

            if (await askDialog.ShowAsync() == ContentDialogResult.Primary)
            {
                // Đợi hộp thoại trước đó đóng hoàn toàn (do code C# xuất quá nhanh)
                await Task.Delay(400);
                
                var (success, msg, path) = await ExportWordReportAsync(task);
                if (success)
                {
                    ContentDialog successDialog = new()
                    {
                        Title = "Xuất thành công",
                        Content = $"Đã xuất báo cáo thành công tại:\n{path}\nBạn có muốn mở file này không?",
                        PrimaryButtonText = "Mở file",
                        CloseButtonText = "Đóng",
                        XamlRoot = this.XamlRoot
                    };
                    if (await successDialog.ShowAsync() == ContentDialogResult.Primary)
                    {
                        try
                        {
                            System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo
                            {
                                FileName = path,
                                UseShellExecute = true
                            });
                        }
                        catch (Exception ex)
                        {
                            await Task.Delay(400);
                            await ShowErrorDialog("Lỗi mở file", ex.Message);
                        }
                    }
                }
                else
                {
                    await ShowErrorDialog("Lỗi xuất báo cáo", msg);
                }
            }
        }

        private async Task<(bool Success, string Message, string FilePath)> ExportWordReportAsync(TaskItem task)
        {
            try
            {
                var (_, userSettings) = Services.SettingsService.LoadSettings();
                string rootFolder = userSettings.LocalRootPath;
                if (string.IsNullOrEmpty(rootFolder))
                    return (false, "Chưa cấu hình đường dẫn thư mục gốc OneDrive cục bộ.", "");

                string templatePath = System.IO.Path.Combine(rootFolder, $"Năm {task.Year}", "TaskApp", "Mẫu 01_TTD - Winui3.docx");
                if (!System.IO.File.Exists(templatePath))
                {
                    return (false, $"Không tìm thấy file mẫu Word tại {templatePath}", "");
                }

                string taskPath = System.IO.Path.Combine(rootFolder, $"Năm {task.Year}", task.Folder ?? "");
                System.IO.Directory.CreateDirectory(taskPath);

                string safeTitle = task.Title ?? "Bao_cao";
                foreach (char c in System.IO.Path.GetInvalidFileNameChars())
                {
                    safeTitle = safeTitle.Replace(c, '-');
                }
                string[] invalidChars = { "\\", "/", "*", "?", "\"", "<", ">", "|" };
                foreach (var ic in invalidChars)
                {
                    safeTitle = safeTitle.Replace(ic, "-");
                }

                string destFile = System.IO.Path.Combine(taskPath, $"Mau_01_TTD_{safeTitle}.docx");

                // Trích xuất các tham số
                string start = "";
                task.FinalReport.TryGetValue("start_date", out start);
                start ??= "";

                string first = "";
                task.FinalReport.TryGetValue("first_sent_date", out first);
                first ??= "";

                string comp = "";
                task.FinalReport.TryGetValue("completion_date", out comp);
                comp ??= "";

                string report = "";
                task.FinalReport.TryGetValue("final_report_date", out report);
                report ??= "";

                // Tính toán số ngày
                string diff12 = GetDaysBetween(start, first);
                string diff34 = GetDaysBetween(comp, report);

                var value = new Dictionary<string, object>
                {
                    { "title", task.Title ?? "" },
                    { "startDate", start },
                    { "firstSentDate", first },
                    { "completionDate", comp },
                    { "finalReportDate", report },
                    { "diff12", diff12 },
                    { "diff34", diff34 }
                };

                // Chạy bất đồng bộ
                await Task.Run(() => MiniWord.SaveAsByTemplate(destFile, templatePath, value));

                return (true, "Xuất thành công", destFile);
            }
            catch (Exception ex)
            {
                return (false, $"Ngoại lệ xảy ra: {ex.Message}", "");
            }
        }

        private async void OnReExportWordClick(TaskItem task)
        {
            var (success, msg, path) = await ExportWordReportAsync(task);
            if (!success)
            {
                await ShowErrorDialog("Lỗi xuất báo cáo", msg);
                return;
            }

            ContentDialog successDialog = new()
            {
                Title = "Xuất thành công",
                Content = $"Đã xuất báo cáo thành công tại:\n{path}\nBạn có muốn mở file này không?",
                PrimaryButtonText = "Mở file",
                CloseButtonText = "Đóng",
                XamlRoot = this.XamlRoot
            };
            if (await successDialog.ShowAsync() == ContentDialogResult.Primary)
            {
                try
                {
                    System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo
                    {
                        FileName = path,
                        UseShellExecute = true
                    });
                }
                catch (Exception ex)
                {
                    await Task.Delay(400);
                    await ShowErrorDialog("Lỗi mở file", ex.Message);
                }
            }
        }

        private async void OnSavePdfToVaultClick(TaskItem task)
        {
            try
            {
                // 1. Kiểm tra group_id cho dau_thau/tham_tra
                string catKey = task.Category;
                if ((catKey == "dau_thau" || catKey == "tham_tra") && string.IsNullOrWhiteSpace(task.GroupId))
                {
                    var groupDialog = new ContentDialog
                    {
                        Title = "Mã nhóm",
                        Content = "Hồ sơ này chưa có mã nhóm. Vui lòng nhập mã nhóm để tạo thư mục lưu trữ:",
                        PrimaryButtonText = "Lưu",
                        CloseButtonText = "Hủy",
                        XamlRoot = this.XamlRoot
                    };
                    var input = new TextBox { PlaceholderText = "VD: GT45", Margin = new Thickness(0, 12, 0, 0) };
                    groupDialog.Content = new StackPanel
                    {
                        Children =
                        {
                            new TextBlock { Text = "Hồ sơ này chưa có mã nhóm. Vui lòng nhập mã nhóm để tạo thư mục lưu trữ:", TextWrapping = TextWrapping.Wrap },
                            input
                        },
                        Spacing = 8
                    };
                    if (await groupDialog.ShowAsync() != ContentDialogResult.Primary)
                        return;

                    string gId = (input.Text ?? "").Trim().ToUpper();
                    if (string.IsNullOrEmpty(gId))
                    {
                        await ShowErrorDialog("Lỗi", "Vui lòng nhập mã nhóm.");
                        return;
                    }

                    task.GroupId = gId;
                    var (saved, _) = await ViewModel!.TaskService!.EditTaskAsync(task, task);
                    if (!saved)
                    {
                        await ShowErrorDialog("Lỗi", "Không thể lưu mã nhóm.");
                        return;
                    }
                }

                // 2. Lấy đường dẫn vault + task
                var (_, userSettings) = Services.SettingsService.LoadSettings();
                string rootFolder = userSettings.LocalRootPath;
                if (string.IsNullOrEmpty(rootFolder))
                {
                    await ShowErrorDialog("Lỗi", "Chưa cấu hình đường dẫn thư mục gốc OneDrive cục bộ.");
                    return;
                }

                string taskPath = ViewModel!.TaskService!.GetTaskFolderPath(task);
                if (string.IsNullOrEmpty(taskPath) || !Directory.Exists(taskPath))
                {
                    await ShowErrorDialog("Lỗi", "Không tìm thấy thư mục làm việc của hồ sơ.");
                    return;
                }

                // 3. FileOpenPicker — chọn PDF
                var picker = new Windows.Storage.Pickers.FileOpenPicker
                {
                    ViewMode = Windows.Storage.Pickers.PickerViewMode.List,
                    SuggestedStartLocation = Windows.Storage.Pickers.PickerLocationId.DocumentsLibrary
                };
                picker.FileTypeFilter.Add(".pdf");

                IntPtr hWnd = System.Diagnostics.Process.GetCurrentProcess().MainWindowHandle;
                if (this.XamlRoot?.ContentIslandEnvironment != null)
                {
                    var windowId = this.XamlRoot.ContentIslandEnvironment.AppWindowId;
                    hWnd = Microsoft.UI.Win32Interop.GetWindowFromWindowId(windowId);
                }
                WinRT.Interop.InitializeWithWindow.Initialize(picker, hWnd);

                var file = await picker.PickSingleFileAsync();
                if (file == null) return;

                // 4. Chọn loại báo cáo (cho dau_thau/tham_tra)
                string docPrefix = "";
                if (catKey == "dau_thau" || catKey == "tham_tra")
                {
                    string[] options = { "BCTĐ KHLCNT", "BCTĐ HSMT", "BCTĐ KQĐGKT", "BCTĐ KQLCNT", "BCTĐ Khác" };
                    var chooseDialog = new ContentDialog
                    {
                        Title = "Loại báo cáo thẩm định",
                        PrimaryButtonText = "Chọn",
                        CloseButtonText = "Hủy",
                        XamlRoot = this.XamlRoot
                    };
                    var combo = new ComboBox
                    {
                        ItemsSource = options,
                        SelectedIndex = 0,
                        Margin = new Thickness(0, 12, 0, 0)
                    };
                    chooseDialog.Content = new StackPanel
                    {
                        Children =
                        {
                            new TextBlock { Text = "Đây là loại báo cáo thẩm định gì?", TextWrapping = TextWrapping.Wrap },
                            combo
                        },
                        Spacing = 8
                    };
                    if (await chooseDialog.ShowAsync() != ContentDialogResult.Primary)
                        return;

                    string chosen = combo.SelectedItem as string ?? "";
                    if (!string.IsNullOrEmpty(chosen))
                        docPrefix = $"{chosen} - ";
                }

                // 5. Copy PDF vào vault
                var (ok, vaultMsg, destPath) = await ReportService.SavePdfToVaultAsync(
                    task, file.Path, docPrefix, ViewModel!.TaskService!.ApiService);
                if (!ok)
                {
                    await ShowErrorDialog("Lỗi lưu kho", vaultMsg);
                    return;
                }

                // 6. Thông báo + mở folder
                await ViewModel.LoadTasksAsync();
                ViewModel.ApplyFilter(ViewModel.CurrentFilter);
                RefreshKpiAndFooter();

                ContentDialog resultDialog = new()
                {
                    Title = "Lưu thành công",
                    Content = vaultMsg + "\nBạn có muốn mở thư mục lưu trữ không?",
                    PrimaryButtonText = "Mở thư mục",
                    CloseButtonText = "Đóng",
                    XamlRoot = this.XamlRoot
                };
                if (await resultDialog.ShowAsync() == ContentDialogResult.Primary)
                {
                    try
                    {
                        string destDir = System.IO.Path.GetDirectoryName(destPath) ?? "";
                        if (!string.IsNullOrEmpty(destDir) && Directory.Exists(destDir))
                        {
                            System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo
                            {
                                FileName = "explorer.exe",
                                Arguments = destDir,
                                UseShellExecute = true
                            });
                        }
                    }
                    catch { }
                }
            }
            catch (Exception ex)
            {
                await ShowErrorDialog("Lỗi", ex.Message);
            }
        }

        private DateTime? ParseDate(string? dateStr)
        {
            if (string.IsNullOrWhiteSpace(dateStr) || dateStr == "N/A") return null;
            string raw = dateStr.Trim();
            if (raw.Length > 10) raw = raw.Substring(0, 10);
            string[] formats = { "dd/MM/yyyy", "yyyy-MM-dd" };
            if (DateTime.TryParseExact(raw, formats, System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.None, out var dt))
            {
                return dt;
            }
            return null;
        }

        private string GetDaysBetween(string d1, string d2)
        {
            var date1 = ParseDate(d1);
            var date2 = ParseDate(d2);
            if (date1 != null && date2 != null)
            {
                return Math.Abs((date2.Value - date1.Value).Days).ToString();
            }
            return "...";
        }

        private void OnEmailBellClick(object sender, RoutedEventArgs e)
        {
            if (!EmailAssignmentService.HasConfig())
            {
                _ = ShowEwsConfigDialog();
                return;
            }

            ViewModel.IsActivitySidebarOpen = true;
            RecentActivityFrame.Navigate(typeof(EmailView), ViewModel);
        }

        private async Task ShowEwsConfigDialog()
        {
            var panel = new StackPanel { Spacing = 12, MaxWidth = 460 };

            panel.Children.Add(new TextBlock
            {
                Text = "Tính năng phát hiện giao việc cần cấu hình email Exchange (EWS) trước.",
                TextWrapping = TextWrapping.Wrap
            });

            panel.Children.Add(new TextBlock
            {
                Text = "📧 Email EWS:     kietnht@vinhtan4tpp.evn.vn",
                FontSize = 13
            });
            panel.Children.Add(new TextBlock
            {
                Text = "🔑 Mật khẩu:      Mật khẩu email Exchange nội bộ",
                FontSize = 13
            });
            panel.Children.Add(new TextBlock
            {
                Text = "🌐 EWS URL:       https://vinhtan4tpp.evn.vn/EWS/Exchange.asmx",
                FontSize = 13
            });
            panel.Children.Add(new TextBlock
            {
                Text = "👤 Email tổ trưởng: hoangbh@vinhtan4tpp.evn.vn",
                FontSize = 13
            });

            panel.Children.Add(new TextBlock
            {
                Text = "📌 Bấm 'Đi tới Cấu hình' → tab User → nhập thông tin → Lưu.",
                TextWrapping = TextWrapping.Wrap,
                FontSize = 12,
                Foreground = (Brush)Application.Current.Resources["SystemAccentColor"]
            });

            var dialog = new ContentDialog
            {
                Title = "Cấu hình Email EWS",
                PrimaryButtonText = "Đi tới Cấu hình",
                CloseButtonText = "Để sau",
                DefaultButton = ContentDialogButton.Primary,
                Content = panel,
                XamlRoot = this.XamlRoot
            };

            if (await dialog.ShowAsync() == ContentDialogResult.Primary)
            {
                this.Frame?.Navigate(typeof(SettingsPage), "user");
            }
        }

        private void UpdateEmailBellTooltip()
        {
            if (EmailBellButton == null) return;

            if (!EmailAssignmentService.HasConfig())
            {
                ToolTipService.SetToolTip(EmailBellButton, "Chưa cấu hình email giao việc — Bấm để thiết lập");
                return;
            }

            int count = ViewModel.EmailBadgeCount;
            ToolTipService.SetToolTip(EmailBellButton, count > 0
                ? $"{count} email giao việc mới"
                : "Không có email giao việc mới");
        }

        private async void OnEmailFlyoutItemClick(object sender, RoutedEventArgs e)
        {
            if (sender is MenuFlyoutItem item && item.Tag is EmailAssignment email)
            {
                ViewModel.MarkEmailNoticed(email);

                var result = await ShowEmailAssignmentDialog(email);
                if (result == ContentDialogResult.Primary)
                {
                    OnCreateTaskFromEmail(email);
                }
            }
        }

        private async Task<ContentDialogResult> ShowEmailAssignmentDialog(EmailAssignment email)
        {
            var panel = new StackPanel { Spacing = 8, MaxWidth = 500 };

            panel.Children.Add(new TextBlock
            {
                Text = $"Từ: {email.FromName} ({email.FromEmail})",
                FontWeight = Microsoft.UI.Text.FontWeights.SemiBold,
                TextWrapping = TextWrapping.Wrap
            });

            panel.Children.Add(new TextBlock
            {
                Text = $"Ngày: {email.ReceivedAt:dd/MM/yyyy HH:mm} ({email.TimeAgo})",
                Foreground = (Brush)Application.Current.Resources["TextFillColorSecondaryBrush"],
                FontSize = 12
            });

            panel.Children.Add(new Border { Height = 1, Background = (Brush)Application.Current.Resources["CardStrokeColorDefaultBrush"], Margin = new Thickness(0, 4, 0, 4) });

            panel.Children.Add(new TextBlock
            {
                Text = email.Subject,
                FontWeight = Microsoft.UI.Text.FontWeights.Bold,
                TextWrapping = TextWrapping.Wrap
            });

            panel.Children.Add(new TextBlock
            {
                Text = email.BodyPreview,
                TextWrapping = TextWrapping.Wrap,
                MaxHeight = 200,
                TextTrimming = TextTrimming.Clip
            });

            var dialog = new ContentDialog
            {
                Title = "📧 Email giao việc",
                PrimaryButtonText = "Tạo hồ sơ từ email",
                CloseButtonText = "Bỏ qua",
                DefaultButton = ContentDialogButton.Primary,
                Content = panel,
                XamlRoot = this.XamlRoot
            };

            return await dialog.ShowAsync();
        }

        private void OnCreateTaskFromEmail(EmailAssignment email)
        {
            if (email == null) return;

            var form = new NewTaskForm();
            form.TitleInput.Text = email.Subject;
            form.ReceiveDateInput.Date = DateTimeOffset.Now;
            string defaultCat = MapCategoryFromUI(form.CategoryInput);
            form.DeadlineInput.Date = DateTimeOffset.Now.AddDays(SettingsService.GetDefaultDeadlineDays(defaultCat));

            form.CategoryInput.SelectionChanged += (_, _) =>
            {
                string cat = MapCategoryFromUI(form.CategoryInput);
                form.DeadlineInput.Date = DateTimeOffset.Now.AddDays(SettingsService.GetDefaultDeadlineDays(cat));
            };

            ContentDialog dialog = new()
            {
                Title = "Thêm hồ sơ từ email",
                PrimaryButtonText = "Lưu hồ sơ",
                CloseButtonText = "Hủy",
                DefaultButton = ContentDialogButton.Primary,
                Content = form,
                XamlRoot = this.XamlRoot
            };

            dialog.PrimaryButtonClick += async (s, args) =>
            {
                args.Cancel = true;
                form.ErrorText.Visibility = Visibility.Collapsed;

                if (string.IsNullOrWhiteSpace(form.TitleInput.Text))
                {
                    form.ErrorText.Text = "Tên hồ sơ không được để trống.";
                    form.ErrorText.Visibility = Visibility.Visible;
                    return;
                }

                string category = MapCategoryFromUI(form.CategoryInput);
                string groupId = form.GroupCodeInput.Text?.Trim() ?? string.Empty;

                if ((category == "dau_thau" || category == "tham_tra") && string.IsNullOrEmpty(groupId))
                {
                    form.ErrorText.Text = "Loại hồ sơ này bắt buộc nhập Mã nhóm.";
                    form.ErrorText.Visibility = Visibility.Visible;
                    return;
                }

                DateTime receiveDate = form.ReceiveDateInput.Date?.DateTime ?? DateTime.Today;
                DateTime dueDate = receiveDate.AddDays(1);
                string cat = MapCategoryFromUI(form.CategoryInput);
                DateTime deadline = form.DeadlineInput.Date?.DateTime ?? receiveDate.AddDays(SettingsService.GetDefaultDeadlineDays(cat));

                dialog.IsPrimaryButtonEnabled = false;

                try
                {
                    var (success, error) = await ViewModel.CreateTaskAsync(
                        form.TitleInput.Text.Trim(), category, groupId,
                        receiveDate.ToString("dd/MM/yyyy"),
                        dueDate.ToString("dd/MM/yyyy"),
                        deadline.ToString("dd/MM/yyyy"));

                    if (success)
                    {
                        ViewModel.MarkTaskCreatedFromEmail(email, form.TitleInput.Text.Trim());
                        dialog.Hide();
                        RefreshKpiAndFooter();
                        ShowNotification("Thành công", $"Đã tạo hồ sơ từ email \"{form.TitleInput.Text.Trim()}\".");
                    }
                    else
                    {
                        form.ErrorText.Text = error ?? "Không thể lưu hồ sơ mới.";
                        form.ErrorText.Visibility = Visibility.Visible;
                        dialog.IsPrimaryButtonEnabled = true;
                    }
                }
                catch (Exception ex)
                {
                    form.ErrorText.Text = $"Lỗi: {ex.Message}";
                    form.ErrorText.Visibility = Visibility.Visible;
                    dialog.IsPrimaryButtonEnabled = true;
                }
            };

            _ = dialog.ShowAsync();
        }

        #endregion
    }

}