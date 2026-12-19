using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Navigation;
using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.Extensions.DependencyInjection;
using TaskApp_WinUI3.Models;
using TaskApp_WinUI3.ViewModels;
using TaskApp_WinUI3.Helpers;
using TaskApp_WinUI3.Services;

namespace TaskApp_WinUI3.Views
{
    public sealed partial class TaskListPage : Page
    {
        public TaskListViewModel ViewModel { get; }
        private readonly Services.DialogService _dialogService;
        private Services.TaskListCoordinator? _coordinator;
        private bool _quickIsPrivate = SettingsService.LoadSettings().Item2.DefaultTaskIsPrivate;
        private bool _isUpdatingToggle = false;
        private DispatcherTimer? _searchTimer;

        public TaskListPage()
        {
            this.InitializeComponent();
            ViewModel = App.Services.GetRequiredService<TaskListViewModel>();
            _dialogService = App.Services.GetRequiredService<Services.DialogService>();
            
            // Khởi tạo DispatcherHelper
            DispatcherHelper.Initialize(this.DispatcherQueue);

            // Trì hoãn gán XamlRoot cho đến khi Page loaded hoàn toàn
            this.Loaded += (s, e) =>
            {
                _dialogService.Initialize(this.XamlRoot);
            };

            _searchTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(300) };
            _searchTimer.Tick += (s, e) =>
            {
                _searchTimer.Stop();
                ViewModel.SearchTasks(QuickTitleInput.Text);
            };

            // Ctrl+F: focus search box
            var ctrlF = new KeyboardAccelerator
            {
                Key = Windows.System.VirtualKey.F,
                Modifiers = Windows.System.VirtualKeyModifiers.Control,
            };
            ctrlF.Invoked += (s, args) =>
            {
                QuickTitleInput.Focus(FocusState.Keyboard);
                QuickTitleInput.SelectAll();
                args.Handled = true;
            };
            KeyboardAccelerators.Add(ctrlF);
        }

        protected override async void OnNavigatedTo(NavigationEventArgs e)
        {
            base.OnNavigatedTo(e);

            // Khởi tạo Coordinator với các UI Callbacks
            _coordinator = new Services.TaskListCoordinator(
                ViewModel, 
                _dialogService,
                (title, msg, severity) => ShowNotification(title, msg, severity),
                () => this.Frame?.Navigate(typeof(SettingsPage), ViewModel),
                (email) => OnCreateTaskFromEmail(email),
                () => RefreshKpiAndFooter()
            );

            try
            {
                ViewModel.Initialize(ConfigLoader.CurrentUser, DateTime.Now.Year, this.DispatcherQueue, this.Frame);
                await ViewModel.LoadTasksAsync();
                ViewModel.StartAutoRefresh(30000);

                UpdateSystemStatusUI();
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
                LoggedInUserText.Text = string.IsNullOrEmpty(currentUser) ? "Chưa đăng nhập" : currentUser;
                UserRoleText.Text = ViewModel.IsAdmin ? "Trưởng phòng (Admin)" : "Chuyên viên";
                UserInitialText.Text = !string.IsNullOrEmpty(currentUser) ? currentUser.Substring(0, 1).ToUpper() : "U";

                if (string.Equals(currentUser, "hoangbh", StringComparison.OrdinalIgnoreCase))
                    NewTaskButton.Visibility = Visibility.Collapsed;

                await ViewModel.LoadTasksAsync();
                RefreshKpiAndFooter();
                UpdateSystemStatusUI();

                await ViewModel.CheckEmailAssignmentsAsync();
                UpdateEmailBellTooltip();
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"[LỖI] Lỗi nạp data: {ex.Message}");
            }
        }

        protected override void OnNavigatedFrom(NavigationEventArgs e)
        {
            base.OnNavigatedFrom(e);
            ViewModel.Deactivate();
        }

        private void RefreshKpiAndFooter()
        {
            UpdatePaginationUI();
            TotalBadge.Value = ViewModel.TotalCount;
            DoingBadge.Value = ViewModel.DoingCount;
            SentBadge.Value = ViewModel.SentCount;
            OverdueBadge.Value = ViewModel.OverdueCount;
            DoneBadge.Value = ViewModel.DoneCount;
            Bindings.Update();
            UpdateRequestsBadge();
            UpdateEmailBellTooltip();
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
            TotalInfoText.Text = $"({ViewModel.TotalFilteredCount} hồ sơ)";
        }

        private void UpdateSystemStatusUI()
        {
            var src = ViewModel.ApiService.CurrentNasSource;
            (string label, string color, string detail) = src switch
            {
                NasSource.Relay => ("🟢 NAS Relay", "#22C55E", $"Đang kết nối NAS Relay ({ConfigLoader.NasSharePath})"),
                NasSource.Backup => ("🟡 NAS Dự phòng", "#F59E0B", $"{ViewModel.ApiService.DataSourceLabel}"),
                _ => ("🔴 Chưa kết nối NAS", "#EF4444", "Kiểm tra cấu hình NasSharePath / NasBackupPath trong Cài đặt")
            };

            var c = Windows.UI.Color.FromArgb(255,
                byte.Parse(color[1..3], System.Globalization.NumberStyles.HexNumber),
                byte.Parse(color[3..5], System.Globalization.NumberStyles.HexNumber),
                byte.Parse(color[5..7], System.Globalization.NumberStyles.HexNumber));

            StatusDot.Fill = new SolidColorBrush(c);
            SystemStatusCompact.Text = label;
            NodeStatusTitle.Text = label;
            NodeStatusList.Text = detail;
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

        private static string MapCategoryToDisplay(string category) => category switch
        {
            "du_toan" => "Dự toán",
            "dau_thau" => "Đấu thầu",
            "tham_tra" => "Thẩm tra",
            _ => "Khác"
        };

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

        private async void OnCreateNewTaskClick(object sender, RoutedEventArgs e)
        {
            string currentUser = ConfigLoader.CurrentUser;

            var (_, userSettings) = SettingsService.LoadSettings();
            bool hasPrivatePath = !string.IsNullOrEmpty(userSettings.PrivateRootPath) 
                && Directory.Exists(userSettings.PrivateRootPath);

            if (!hasPrivatePath)
            {
                await _dialogService.ShowErrorAsync("Chưa cấu hình hồ sơ mật",
                    "Không tìm thấy thư mục hồ sơ mật.\nVui lòng vào Cài đặt để kiểm tra đường dẫn.");
                return;
            }

            var form = new NewTaskForm();
            form.ReceiveDateInput.Date = DateTimeOffset.Now;
            string defaultCat = MapCategoryFromUI(form.CategoryInput);
            form.DeadlineInput.Date = DateTimeOffset.Now.AddDays(SettingsService.GetDefaultDeadlineDays(defaultCat));

            form.PrivateCheck.IsEnabled = hasPrivatePath;
            form.PrivateCheck.IsChecked = hasPrivatePath && userSettings.DefaultTaskIsPrivate;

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
                string? targetUser = null;
                if (isPrivate)
                {
                    if (ConfigLoader.IsPrivateRootOwner() && form.TargetUserInput.Visibility == Visibility.Visible)
                    {
                        var selectedItem = form.TargetUserInput.SelectedItem as ComboBoxItem;
                        targetUser = selectedItem?.Tag?.ToString() ?? currentUser;
                    }
                    else
                    {
                        targetUser = currentUser;
                    }
                }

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

            // Hoàng: private quick create → redirect to full dialog to pick target user
            if (_quickIsPrivate && ConfigLoader.IsPrivateRootOwner())
            {
                OnCreateNewTaskClick(sender, e);
                return;
            }

            string title = QuickTitleInput.Text?.Trim() ?? string.Empty;
            if (string.IsNullOrEmpty(title))
            {
                QuickTitleInput.Focus(FocusState.Programmatic);
                return;
            }

            if (_quickIsPrivate)
            {
                var (_, userSettings) = SettingsService.LoadSettings();
                if (string.IsNullOrEmpty(userSettings.PrivateRootPath) || !Directory.Exists(userSettings.PrivateRootPath))
                {
                    await _dialogService.ShowErrorAsync("Chưa cấu hình hồ sơ mật",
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
                await _dialogService.ShowErrorAsync("Lỗi", "Loại hồ sơ này bắt buộc nhập Mã nhóm.");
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
                await _dialogService.ShowErrorAsync("Lỗi", error ?? "Không thể tạo hồ sơ.");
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
                await _dialogService.ShowErrorAsync("Lỗi", error ?? "Không thể tạo hồ sơ.");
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

        private void OnFilterClick(object sender, RoutedEventArgs e)
        {
            if (sender is MenuFlyoutItem { Tag: string filterType })
            {
                ViewModel.ApplyFilter(filterType);
            }
        }

        private void OnItemRightTapped(object sender, Microsoft.UI.Xaml.Input.RightTappedRoutedEventArgs e)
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
                try
                {
                    // Dựng Menu chuột phải từ ContextMenuHelper bằng Command binding
                    var flyout = ContextMenuHelper.BuildTaskFlyout(ViewModel, task);
                    var point = e.GetPosition(element);
                    flyout.ShowAt(element, point);
                    e.Handled = true;
                }
                catch (Exception ex)
                {
                    System.Diagnostics.Debug.WriteLine($"[RightTapped] ERROR: {ex.Message}");
                }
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
                ContextMenuHelper.BuildTaskFlyout(ViewModel, task).ShowAt(button);
            }
        }

        private async void OnRequestsBadgeClick(object sender, RoutedEventArgs e)
        {
            var dialog = new Views.ApproveRequestsDialog(_dialogService.WindowHandle)
            {
                XamlRoot = this.XamlRoot
            };
            await dialog.ShowAsync();
            UpdateRequestsBadge();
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
            panel.Children.Add(new TextBlock { Text = "📧 Email EWS:     kietnht@vinhtan4tpp.evn.vn", FontSize = 13 });
            panel.Children.Add(new TextBlock { Text = "🔑 Mật khẩu:      Mật khẩu email Exchange nội bộ", FontSize = 13 });
            panel.Children.Add(new TextBlock { Text = "🌐 EWS URL:       https://vinhtan4tpp.evn.vn/EWS/Exchange.asmx", FontSize = 13 });
            panel.Children.Add(new TextBlock { Text = "👤 Email tổ trưởng: hoangbh@vinhtan4tpp.evn.vn", FontSize = 13 });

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
            panel.Children.Add(new TextBlock { Text = email.Subject, FontWeight = Microsoft.UI.Text.FontWeights.Bold, TextWrapping = TextWrapping.Wrap });
            panel.Children.Add(new TextBlock { Text = email.BodyPreview, TextWrapping = TextWrapping.Wrap, MaxHeight = 200, TextTrimming = TextTrimming.Clip });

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
                    var (_, userSettings) = SettingsService.LoadSettings();
                    string? emailTargetUser = userSettings.EmailTaskIsPrivate ? ConfigLoader.CurrentUser : null;
                    var (success, error) = await ViewModel.CreateTaskAsync(
                        form.TitleInput.Text.Trim(), category, groupId,
                        receiveDate.ToString("dd/MM/yyyy"),
                        dueDate.ToString("dd/MM/yyyy"),
                        deadline.ToString("dd/MM/yyyy"),
                        emailTargetUser);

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
                    DispatcherHelper.RunOnUIThread(() =>
                    {
                        if (NotificationBar.Tag?.ToString() == tag)
                            NotificationBar.IsOpen = false;
                    });
                });
            }
        }
    }
}