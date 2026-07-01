using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Navigation;
using Windows.UI.Text;
using System;
using System.Linq;
using System.Threading.Tasks;
using TaskApp_WinUI3.Models;
using TaskApp_WinUI3.ViewModels;
using TaskApp_WinUI3.Helpers;
using TaskApp_WinUI3.Services;

namespace TaskApp_WinUI3.Views
{
    public sealed partial class TaskListPage : Page
    {
        private LeaderElectionService? _leaderService;
        public TaskListViewModel ViewModel { get; } = new();
        private LanTransferService? _lanService;
        private bool _isInitialized;
        private DispatcherTimer? _searchTimer;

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

            try
            {
                if (!_isInitialized)
                {
                    // LAP: Leader election trước
                    _leaderService = new LeaderElectionService();
                    await _leaderService.InitializeAsync();
                    ViewModel.SetLeaderElectionService(_leaderService);

                    ViewModel.Initialize(
                        ConfigLoader.CurrentUser,
                        DateTime.Now.Year,
                        Microsoft.UI.Dispatching.DispatcherQueue.GetForCurrentThread(),
                        this.Frame
                    );

                    // Set ApiService mode based on election result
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

                    ViewModel.StartAutoRefresh();

                    _lanService = new LanTransferService();
                    _lanService.ServerReady += () => DispatcherQueue.TryEnqueue(() => UpdateSystemStatusUI());

                    string? rootPath = ConfigLoader.GetPathForCurrentUser();
                    if (!string.IsNullOrEmpty(rootPath) && _leaderService.IsLanConnected)
                    {
                        _ = _lanService.StartAsync(rootPath);
                    }

                    UpdateSystemStatusUI();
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
            int transferPort = LanTransferService.DefaultTransferPort;

            (string label, string color) = mode switch
            {
                "host" => ($"🔵 Host · {ip}:{ConfigLoader.ApiPort} | Transfer {ip}:{transferPort}", "#22C55E"),
                "client" => ($"🟢 Client · {ip}:{ConfigLoader.ApiPort} | Transfer {ip}:{transferPort}", "#3B82F6"),
                _ => ($"🟡 Standalone · {ip}", "#F59E0B")
            };

            if (mode != "standalone" && _lanService != null && !_lanService.IsTcpListening())
            {
                color = "#EF4444";
                label = mode switch
                {
                    "host" => $"🔴 Host · {ip}:{ConfigLoader.ApiPort} | Transfer DOWN",
                    "client" => $"🔴 Client · {ip}:{ConfigLoader.ApiPort} | Transfer DOWN",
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

            // 1. Kiểm tra / hỏi PrivateRootPath nếu chưa có
            var (_, userSettings) = SettingsService.LoadSettings();
            bool hasPrivatePath = !string.IsNullOrEmpty(userSettings.PrivateRootPath);

            if (!hasPrivatePath)
            {
                var pathTextBox = new TextBox
                {
                    Header = "Đường dẫn thư mục hồ sơ mật",
                    PlaceholderText = "VD: D:\\onedrive_bh\\OneDrive - EVN\\Tổ thẩm định",
                    Text = "D:\\onedrive_bh\\OneDrive - EVN\\Tổ thẩm định",
                    AcceptsReturn = false,
                    Width = 400
                };

                var pathPanel = new StackPanel { Spacing = 8 };
                pathPanel.Children.Add(new TextBlock
                {
                    Text = "Nhập đường dẫn thư mục gốc chứa hồ sơ mật trên OneDrive của Hoàng.\n" +
                           "Có thể bỏ qua nếu chưa muốn tạo hồ sơ mật.",
                    TextWrapping = TextWrapping.Wrap
                });
                pathPanel.Children.Add(pathTextBox);

                var pathDialog = new ContentDialog
                {
                    Title = "Thiết lập thư mục hồ sơ mật",
                    PrimaryButtonText = "Lưu",
                    CloseButtonText = "Bỏ qua",
                    DefaultButton = ContentDialogButton.Primary,
                    Content = pathPanel,
                    XamlRoot = this.XamlRoot
                };

                if (await pathDialog.ShowAsync() == ContentDialogResult.Primary)
                {
                    string enteredPath = pathTextBox.Text.Trim();
                    if (!string.IsNullOrEmpty(enteredPath))
                    {
                        var (admin, us) = SettingsService.LoadSettings();
                        us.PrivateRootPath = enteredPath;
                        SettingsService.SaveSettings(admin, us);
                        hasPrivatePath = true;
                    }
                }
            }

            // 2. Tạo form nhập task
            var form = new NewTaskForm();
            form.ReceiveDateInput.Date = DateTimeOffset.Now;
            form.DeadlineInput.Date = DateTimeOffset.Now.AddDays(1);

            form.PrivateCheck.IsEnabled = hasPrivatePath;
            form.PrivateCheck.IsChecked = hasPrivatePath;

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
                DateTime deadline = form.DeadlineInput.Date?.DateTime ?? receiveDate.AddDays(3);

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

            // Kiểm tra / hỏi PrivateRootPath nếu chưa có
            var (_, userSettings) = SettingsService.LoadSettings();
            bool hasPrivatePath = !string.IsNullOrEmpty(userSettings.PrivateRootPath);

            if (!hasPrivatePath)
            {
                var pathTextBox = new TextBox
                {
                    Header = "Đường dẫn thư mục hồ sơ mật",
                    PlaceholderText = "VD: D:\\onedrive_bh\\OneDrive - EVN\\Tổ thẩm định",
                    Text = "D:\\onedrive_bh\\OneDrive - EVN\\Tổ thẩm định",
                    AcceptsReturn = false,
                    Width = 400
                };

                var pathPanel = new StackPanel { Spacing = 8 };
                pathPanel.Children.Add(new TextBlock
                {
                    Text = "Nhập đường dẫn thư mục gốc chứa hồ sơ mật trên OneDrive của Hoàng.\n" +
                           "Có thể bỏ qua nếu chưa muốn tạo hồ sơ mật.",
                    TextWrapping = TextWrapping.Wrap
                });
                pathPanel.Children.Add(pathTextBox);

                var pathDialog = new ContentDialog
                {
                    Title = "Thiết lập thư mục hồ sơ mật",
                    PrimaryButtonText = "Lưu",
                    CloseButtonText = "Bỏ qua",
                    DefaultButton = ContentDialogButton.Primary,
                    Content = pathPanel,
                    XamlRoot = this.XamlRoot
                };

                if (await pathDialog.ShowAsync() == ContentDialogResult.Primary)
                {
                    string enteredPath = pathTextBox.Text.Trim();
                    if (!string.IsNullOrEmpty(enteredPath))
                    {
                        var (admin, us) = SettingsService.LoadSettings();
                        us.PrivateRootPath = enteredPath;
                        SettingsService.SaveSettings(admin, us);
                        hasPrivatePath = true;
                    }
                }
            }

            string category = MapCategoryFromUI(QuickCategoryInput);
            string groupId = QuickGroupInput.Text?.Trim() ?? string.Empty;

            if ((category == "dau_thau" || category == "tham_tra") && string.IsNullOrEmpty(groupId))
            {
                await ShowErrorDialog("Lỗi", "Loại hồ sơ này bắt buộc nhập Mã nhóm.");
                return;
            }

            DateTime receiveDate = QuickReceiveDate.Date?.DateTime ?? DateTime.Today;
            DateTime deadline = QuickDeadlineDate.Date?.DateTime ?? receiveDate.AddDays(3);
            DateTime dueDate = receiveDate.AddDays(1);

            var (success, error) = await ViewModel.CreateTaskAsync(
                title, category, groupId,
                receiveDate.ToString("dd/MM/yyyy"),
                dueDate.ToString("dd/MM/yyyy"),
                deadline.ToString("dd/MM/yyyy"),
                currentUser);

            if (success)
            {
                QuickTitleInput.Text = string.Empty;
                QuickGroupInput.Text = string.Empty;
                QuickReceiveDate.Date = null;
                QuickDeadlineDate.Date = null;
                QuickCategoryInput.SelectedIndex = 0;
                RefreshKpiAndFooter();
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

            DateTime receiveDate = QuickReceiveDateStack.Date?.DateTime ?? DateTime.Today;
            DateTime deadline = QuickDeadlineDateStack.Date?.DateTime ?? receiveDate.AddDays(3);
            DateTime dueDate = receiveDate.AddDays(1);

            var (success, error) = await ViewModel.CreateTaskAsync(
                title, category, groupId,
                receiveDate.ToString("dd/MM/yyyy"),
                dueDate.ToString("dd/MM/yyyy"),
                deadline.ToString("dd/MM/yyyy"),
                ConfigLoader.CurrentUser);

            if (success)
            {
                QuickTitleInputStack.Text = string.Empty;
                QuickGroupInputStack.Text = string.Empty;
                QuickReceiveDateStack.Date = null;
                QuickDeadlineDateStack.Date = null;
                QuickCategoryInputStack.SelectedIndex = 0;
                RefreshKpiAndFooter();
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

        private async void OnNavSelectionChanged(NavigationView sender, NavigationViewSelectionChangedEventArgs args)
        {
            if (args.SelectedItem is NavigationViewItem item && item.Tag is string filter)
            {
                if (filter == "dashboard")
                {
                    var dashboardPage = new DashboardPage(ViewModel);
                    var dialog = new ContentDialog
                    {
                        Title = "Phân tích hiệu suất",
                        Content = dashboardPage,
                        CloseButtonText = "Đóng",
                        XamlRoot = this.XamlRoot,
                        MinWidth = 800,
                        MaxWidth = 1100
                    };
                    
                    await dialog.ShowAsync();
                    
                    // Reset lại lựa chọn trên menu về bộ lọc cũ để tránh bị kẹt ở item Bảng điều khiển
                    sender.SelectedItem = sender.MenuItems.OfType<NavigationViewItem>().FirstOrDefault(i => i.Tag as string == ViewModel.CurrentFilter) ?? NavDoing;
                }
                else
                {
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
        }

        private void OnSettingsClick(object sender, RoutedEventArgs e)
        {
            this.Frame?.Navigate(typeof(SettingsPage));
        }

        private void OnOpenFolderClick(object sender, RoutedEventArgs e)
        {
            if (sender is Button button && button.DataContext is TaskItem task)
            {
                ViewModel.OpenOneDriveFolder(task);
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

        private void OnMenuOpenFolderClick(TaskItem task)
        {
            ViewModel.OpenOneDriveFolder(task);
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
            
            bool success = await ViewModel.DeleteTaskAsync(task, deleteFolderPermanently);
            if (success)
            {
                RefreshKpiAndFooter();
            }
            else
            {
                await ShowErrorDialog("Lỗi xóa hồ sơ", "Không thể xóa hồ sơ trên Cloud hoặc Local. Vui lòng kiểm tra lại kết nối.");
            }
        }

        private async Task ShowErrorDialog(string title, string content)
        {
            ContentDialog dialog = new()
            {
                Title = title,
                Content = content,
                CloseButtonText = "OK",
                XamlRoot = this.XamlRoot
            };
            await dialog.ShowAsync();
        }

        #region Sidebar Drag-to-Resize

        private bool _isResizingPane = false;
        private double _originalPaneLength;
        private double _originalPointerX;

        private void OnPaneResizeHandle_PointerPressed(object sender, PointerRoutedEventArgs e)
        {
            if (sender is UIElement el)
            {
                el.CapturePointer(e.Pointer);
                _isResizingPane = true;
                _originalPaneLength = ActivitySplitView.OpenPaneLength;
                
                var pt = e.GetCurrentPoint(this);
                _originalPointerX = pt.Position.X;
                
                if (Application.Current.Resources.TryGetValue("SystemAccentColor", out object? accentColorObj) && accentColorObj is Windows.UI.Color accentColor)
                {
                    PaneResizeHandle.Background = new SolidColorBrush(accentColor);
                }
                else
                {
                    PaneResizeHandle.Background = new SolidColorBrush(Microsoft.UI.Colors.DodgerBlue);
                }
                e.Handled = true;
            }
        }

        private void OnPaneResizeHandle_PointerReleased(object sender, PointerRoutedEventArgs e)
        {
            if (_isResizingPane && sender is UIElement el)
            {
                el.ReleasePointerCapture(e.Pointer);
                _isResizingPane = false;
                PaneResizeHandle.Background = new SolidColorBrush(Windows.UI.Color.FromArgb(0, 0, 0, 0));
                e.Handled = true;
            }
        }

        private void OnPaneResizeHandle_PointerMoved(object sender, PointerRoutedEventArgs e)
        {
            if (_isResizingPane)
            {
                var pt = e.GetCurrentPoint(this);
                double currentX = pt.Position.X;
                double deltaX = currentX - _originalPointerX;
                
                double newLength = _originalPaneLength - deltaX;
                
                if (newLength >= 280 && newLength <= 600)
                {
                    ActivitySplitView.OpenPaneLength = newLength;
                }
                e.Handled = true;
            }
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

                // Tìm file python exe
                string pythonExe = "python";
                string[] fallbackPythons = new[] { "python", "python3", "py" };
                bool pythonFound = false;

                foreach (var py in fallbackPythons)
                {
                    try
                    {
                        var psi = new System.Diagnostics.ProcessStartInfo
                        {
                            FileName = py,
                            Arguments = "--version",
                            RedirectStandardOutput = true,
                            UseShellExecute = false,
                            CreateNoWindow = true
                        };
                        using var proc = System.Diagnostics.Process.Start(psi);
                        if (proc != null)
                        {
                            await proc.WaitForExitAsync();
                            if (proc.ExitCode == 0)
                            {
                                pythonExe = py;
                                pythonFound = true;
                                break;
                            }
                        }
                    }
                    catch {}
                }

                // Đường dẫn export_report.py
                string currentDir = AppDomain.CurrentDomain.BaseDirectory;
                string scriptPath = System.IO.Path.Combine(currentDir, "Tools", "export_report.py");
                
                // Nếu chạy trong VS ở chế độ Debug, script có thể ở thư mục gốc của project
                if (!System.IO.File.Exists(scriptPath))
                {
                    string projectDir = System.IO.Path.GetFullPath(System.IO.Path.Combine(currentDir, "..", "..", "..", ".."));
                    scriptPath = System.IO.Path.Combine(projectDir, "Tools", "export_report.py");
                }

                if (!System.IO.File.Exists(scriptPath))
                {
                    return (false, $"Không tìm thấy script xuất báo cáo tại:\n{scriptPath}", "");
                }

                // Trích xuất các tham số
                string start = "";
                task.FinalReport.TryGetValue("start_date", out start);
                start ??= "";

                string first = "";
                task.FinalReport.TryGetValue("first_sent_date", out first);
                first ??= "";

                string count = "";
                if (!task.FinalReport.TryGetValue("sent_count", out count) || count == null)
                    count = "0";

                string comp = "";
                task.FinalReport.TryGetValue("completion_date", out comp);
                comp ??= "";

                string report = "";
                task.FinalReport.TryGetValue("final_report_date", out report);
                report ??= "";

                // Lắp đối số
                string args = $"\"{scriptPath}\" \"{rootFolder}\" \"{task.Year}\" \"{task.Folder}\" \"{task.Title}\" \"{start}\" \"{first}\" \"{comp}\" \"{report}\"";

                System.Diagnostics.Debug.WriteLine($"[ExportReport] Running: {pythonExe} {args}");

                var runPsi = new System.Diagnostics.ProcessStartInfo
                {
                    FileName = pythonExe,
                    Arguments = args,
                    RedirectStandardOutput = true,
                    RedirectStandardError = true,
                    UseShellExecute = false,
                    CreateNoWindow = true,
                    StandardOutputEncoding = System.Text.Encoding.UTF8,
                    StandardErrorEncoding = System.Text.Encoding.UTF8
                };

                using var runProc = System.Diagnostics.Process.Start(runPsi);
                if (runProc == null)
                    return (false, "Không thể khởi chạy tiến trình Python.", "");

                string stdout = await runProc.StandardOutput.ReadToEndAsync();
                string stderr = await runProc.StandardError.ReadToEndAsync();
                await runProc.WaitForExitAsync();

                System.Diagnostics.Debug.WriteLine($"[ExportReport] Stdout: {stdout}");
                System.Diagnostics.Debug.WriteLine($"[ExportReport] Stderr: {stderr}");

                if (runProc.ExitCode == 0 && stdout.Contains("SUCCESS:"))
                {
                    int idx = stdout.IndexOf("SUCCESS:");
                    string filePath = stdout.Substring(idx + 8).Trim();
                    return (true, "Xuất thành công", filePath);
                }
                else
                {
                    string errorMsg = string.IsNullOrWhiteSpace(stderr) ? stdout : stderr;
                    return (false, $"Lỗi xuất báo cáo từ Python:\n{errorMsg}", "");
                }
            }
            catch (Exception ex)
            {
                return (false, $"Ngoại lệ xảy ra: {ex.Message}", "");
            }
        }

        #endregion

        #endregion
    }

    public class DraggableControl : ContentControl
    {
        public DraggableControl()
        {
            this.ProtectedCursor = Microsoft.UI.Input.InputSystemCursor.Create(Microsoft.UI.Input.InputSystemCursorShape.SizeWestEast);
            this.Template = (ControlTemplate)Microsoft.UI.Xaml.Markup.XamlReader.Load(
                @"<ControlTemplate xmlns=""http://schemas.microsoft.com/winfx/2006/xaml/presentation"">
                    <Border Background=""{TemplateBinding Background}"" 
                            BorderBrush=""{TemplateBinding BorderBrush}"" 
                            BorderThickness=""{TemplateBinding BorderThickness}"" 
                            HorizontalAlignment=""Stretch"" 
                            VerticalAlignment=""Stretch""/>
                </ControlTemplate>");
        }
    }
}