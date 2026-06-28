using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Navigation;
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
        public TaskListViewModel ViewModel { get; } = new();
        private LanTransferService? _lanService;
        private bool _isInitialized;

        public TaskListPage()
        {
            this.InitializeComponent();
        }

        protected override async void OnNavigatedTo(NavigationEventArgs e)
        {
            base.OnNavigatedTo(e);

            try
            {
                if (!_isInitialized)
                {
                    ViewModel.Initialize(
                        ConfigLoader.CurrentUser,
                        DateTime.Now.Year,
                        Microsoft.UI.Dispatching.DispatcherQueue.GetForCurrentThread(),
                        this.Frame
                    );
                    ViewModel.StartAutoRefresh();

                    _lanService = new LanTransferService();

                    string? rootPath = ConfigLoader.GetPathForCurrentUser();
                    if (!string.IsNullOrEmpty(rootPath))
                    {
                        await _lanService.StartAsync(rootPath);
                    }

                    _isInitialized = true;
                }

                await InitializeDataAsync();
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
                if (string.Equals(currentUser, "Hoangbh", StringComparison.OrdinalIgnoreCase))
                {
                    NewTaskButton.Visibility = Visibility.Collapsed;
                }

                await ViewModel.LoadTasksAsync();
                RefreshKpiAndFooter();
                UpdateSystemStatusUI();
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"[LỖI] Lỗi nạp data: {ex.Message}");
            }
        }

        protected override void OnNavigatedFrom(NavigationEventArgs e)
        {
            base.OnNavigatedFrom(e);
            ViewModel.StopAutoRefresh();
        }

        private void RefreshKpiAndFooter()
        {
            KpiTotal.Text = ViewModel.TotalCount.ToString();
            KpiDoing.Text = ViewModel.DoingCount.ToString();
            KpiOverdue.Text = ViewModel.OverdueCount.ToString();
            KpiDone.Text = ViewModel.DoneCount.ToString();
            ListFooterText.Text = $"Hiển thị {ViewModel.FilteredCount} / {ViewModel.TotalCount} hồ sơ";
        }

        private void UpdateSystemStatusUI()
        {
            string ip = LanTransferService.GetLanIp();
            SystemStatusCompact.Text = $"Online (LAN: {ip}:3000)";
        }

        private static string MapCategoryFromUI(ComboBox comboBox)
        {
            string display = (comboBox.SelectedItem as ComboBoxItem)?.Content?.ToString() ?? "khac";
            return display switch
            {
                "Dự toán" => "du_toan",
                "Đấu thầu" => "dau_thau",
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

        private void OnSearchTextChanged(AutoSuggestBox sender, AutoSuggestBoxTextChangedEventArgs args)
        {
            ViewModel.SearchTasks(sender.Text);
        }

        private void OnLogoutClick(object sender, RoutedEventArgs e)
        {
            ConfigLoader.CurrentUser = string.Empty;
            this.Frame?.Navigate(typeof(LoginPage));
        }

        // Đảm bảo tên hàm khớp với XAML: Click="OnFilterClick"
        private void OnFilterClick(object sender, RoutedEventArgs e)
        {
            if (sender is MenuFlyoutItem { Tag: string filterType })
            {
                ViewModel.ApplyFilter(filterType);
            }
        }

        private void OnNavFilterClick(object sender, RoutedEventArgs e)
        {
            if (sender is Button btn && btn.Tag is string filter)
            {
                ViewModel.ApplyFilter(filter);
                UpdateNavActiveState(btn);
                RefreshKpiAndFooter();
            }
        }

        private void OnFilterStatusChanged(object sender, SelectionChangedEventArgs e)
        {
            if (FilterStatusCombo.SelectedItem is ComboBoxItem item && item.Tag is string filter)
            {
                ViewModel.ApplyFilter(filter);
                RefreshKpiAndFooter();
            }
        }

        private void OnFilterMonthChanged(object sender, SelectionChangedEventArgs e)
        {
            if (FilterMonthCombo.SelectedItem is ComboBoxItem item)
            {
                string month = item.Content?.ToString()?.Replace("Tháng ", "") ?? "Tất cả";
                if (month == "Tất cả") month = "Tất cả";
                ViewModel.SetMonthFilter(month == "Tất cả" ? "Tất cả" : month.TrimStart('0'));
                RefreshKpiAndFooter();
            }
        }

        private void OnKpiTotalClick(object sender, PointerRoutedEventArgs e)
        {
            ViewModel.ApplyFilter("all");
            UpdateNavActiveState(NavAll);
            RefreshKpiAndFooter();
        }
        private void OnKpiDoingClick(object sender, PointerRoutedEventArgs e)
        {
            ViewModel.ApplyFilter("doing");
            UpdateNavActiveState(NavDoing);
            RefreshKpiAndFooter();
        }
        private void OnKpiOverdueClick(object sender, PointerRoutedEventArgs e)
        {
            ViewModel.ApplyFilter("overdue");
            ResetNavActiveState();
            RefreshKpiAndFooter();
        }
        private void OnKpiDoneClick(object sender, PointerRoutedEventArgs e)
        {
            ViewModel.ApplyFilter("done");
            UpdateNavActiveState(NavDone);
            RefreshKpiAndFooter();
        }

        private void UpdateNavActiveState(Button? active)
        {
            var navButtons = new[] { NavDashboard, NavAll, NavDoing, NavSent, NavDone };
            foreach (var btn in navButtons)
            {
                if (btn == null) continue;
                if (btn == active)
                {
                    btn.Background = new Microsoft.UI.Xaml.Media.SolidColorBrush(Windows.UI.Color.FromArgb(255, 232, 232, 232));
                    if (btn.Content is StackPanel sp && sp.Children.Count > 1 && sp.Children[1] is TextBlock tb)
                        tb.FontWeight = Microsoft.UI.Text.FontWeights.SemiBold;
                }
                else
                {
                    btn.Background = new Microsoft.UI.Xaml.Media.SolidColorBrush(Windows.UI.Color.FromArgb(0, 0, 0, 0));
                    if (btn.Content is StackPanel sp && sp.Children.Count > 1 && sp.Children[1] is TextBlock tb)
                        tb.FontWeight = Microsoft.UI.Text.FontWeights.Normal;
                }
            }
        }

        private void ResetNavActiveState()
        {
            var navButtons = new[] { NavDashboard, NavAll, NavDoing, NavSent, NavDone };
            foreach (var btn in navButtons)
            {
                if (btn == null) continue;
                btn.Background = new Microsoft.UI.Xaml.Media.SolidColorBrush(Windows.UI.Color.FromArgb(0, 0, 0, 0));
                if (btn.Content is StackPanel sp && sp.Children.Count > 1 && sp.Children[1] is TextBlock tb)
                    tb.FontWeight = Microsoft.UI.Text.FontWeights.Normal;
            }
        }

        private MenuFlyout BuildTaskFlyout(TaskItem task)
        {
            var flyout = new MenuFlyout();
            flyout.Items.Add(new MenuFlyoutItem { Text = "Mở thư mục OneDrive", Icon = new SymbolIcon(Symbol.Folder), Tag = task });
            flyout.Items.Add(new MenuFlyoutItem { Text = "Gửi ý kiến Zalo", Icon = new FontIcon { Glyph = "\uE736" }, Tag = task });
            flyout.Items.Add(new MenuFlyoutItem { Text = "Đánh dấu Hoàn thành", Icon = new SymbolIcon(Symbol.Accept), Tag = task });
            flyout.Items.Add(new MenuFlyoutItem { Text = "Chỉnh sửa", Icon = new SymbolIcon(Symbol.Edit), Tag = task });
            flyout.Items.Add(new MenuFlyoutSeparator());
            flyout.Items.Add(new MenuFlyoutItem { Text = "Lịch sử", Icon = new FontIcon { Glyph = "\uE81C" }, Tag = task });
            flyout.Items.Add(new MenuFlyoutItem { Text = "Quản lý quyền", Icon = new FontIcon { Glyph = "\uE8B7" }, Tag = task });
            flyout.Items.Add(new MenuFlyoutItem { Text = "Link chuyển file", Icon = new FontIcon { Glyph = "\uE71B" }, Tag = task });
            flyout.Items.Add(new MenuFlyoutSeparator());
            flyout.Items.Add(new MenuFlyoutItem { Text = "Xóa", Icon = new SymbolIcon(Symbol.Delete), Tag = task });

            foreach (var item in flyout.Items.OfType<MenuFlyoutItem>())
            {
                item.Click += OnFlyoutItemClick;
            }
            return flyout;
        }

        private void OnBorderContextRequested(UIElement sender, RoutedEventArgs args)
        {
            if (sender is FrameworkElement element && element.DataContext is TaskItem task)
            {
                BuildTaskFlyout(task).ShowAt(element);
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
                if (text.Contains("OneDrive")) OnMenuOpenFolderClick(task);
                else if (text.Contains("ý kiến")) OnMenuStatusGuiYkienClick(task);
                else if (text.Contains("Hoàn thành")) OnMenuStatusXongClick(task);
                else if (text.Contains("Chỉnh sửa")) OnMenuEditTaskClick(task);
                else if (text.Contains("Lịch sử")) OnHistoryClick(task);
                else if (text.Contains("quyền")) OnPermissionClick(task);
                else if (text.Contains("chuyển")) OnTransferLinkClick(task);
                else if (text.Contains("Xóa")) OnMenuDeleteTaskClick(task);
            }
        }

        private void OnSettingsClick(object sender, RoutedEventArgs e)
        {
            this.Frame?.Navigate(typeof(SettingsPage));
        }

        private async void OnDashboardClick(object sender, RoutedEventArgs e)
        {
            try
            {
                var dialog = new ContentDialog
                {
                    Title = "Bảng điều khiển",
                    Content = new DashboardPage(ViewModel),
                    PrimaryButtonText = "Đóng",
                    DefaultButton = ContentDialogButton.Primary,
                    XamlRoot = this.XamlRoot
                };
                await dialog.ShowAsync();
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"[LỖI] Dashboard dialog: {ex.Message}");
            }
        }

        private void OnTaskPointerEntered(object sender, PointerRoutedEventArgs e)
        {
            if (sender is Border border)
                border.Background = new Microsoft.UI.Xaml.Media.SolidColorBrush(Windows.UI.Color.FromArgb(255, 245, 245, 250));
        }

        private void OnTaskPointerExited(object sender, PointerRoutedEventArgs e)
        {
            if (sender is Border border)
                border.Background = new Microsoft.UI.Xaml.Media.SolidColorBrush(Windows.UI.Color.FromArgb(255, 255, 255, 255));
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

        private void OnPermissionClick(TaskItem task)
        {
            // Permission management removed — app operates locally, OneDrive auto-syncs
        }

        private async void OnTransferLinkClick(TaskItem task)
        {
            if (task == null || _lanService == null) return;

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
            var deadlineBox = new TextBox { Header = "Hạn xử lý", Text = task.Deadline };

            var editPanel = new StackPanel { Spacing = 8 };
            editPanel.Children.Add(titleBox);
            editPanel.Children.Add(groupIdBox);
            editPanel.Children.Add(deadlineBox);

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
                    Deadline = deadlineBox.Text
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

            ContentDialog deleteDialog = new()
            {
                Title = "Xác nhận xóa",
                Content = $"Bạn có chắc muốn xóa hồ sơ: {task.Title}?",
                PrimaryButtonText = "Xóa",
                CloseButtonText = "Hủy",
                XamlRoot = this.XamlRoot
            };

            if (await deleteDialog.ShowAsync() == ContentDialogResult.Primary)
            {
                bool success = await ViewModel.DeleteTaskAsync(task);
                if (success)
                {
                    RefreshKpiAndFooter();
                }
                else
                {
                    await ShowErrorDialog("Lỗi xóa hồ sơ", "Không thể xóa hồ sơ trên Cloud. Vui lòng kiểm tra lại kết nối.");
                }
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

        #endregion
    }
}