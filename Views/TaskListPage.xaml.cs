using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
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

                await ViewModel.LoadTasksAsync();
                UpdateSystemStatusUI(ViewModel.IsOffline);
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

        private void UpdateSystemStatusUI(bool isOffline)
        {
            if (isOffline)
            {
                SystemStatusIcon.Fill = new Microsoft.UI.Xaml.Media.SolidColorBrush(Windows.UI.Color.FromArgb(255, 234, 179, 8)); // Yellow/Orange
                SystemStatusText.Text = "Ngoại tuyến (Offline)";
            }
            else
            {
                SystemStatusIcon.Fill = new Microsoft.UI.Xaml.Media.SolidColorBrush(Windows.UI.Color.FromArgb(255, 34, 197, 94)); // Green
                SystemStatusText.Text = "Đồng bộ ổn định (Online)";
            }
        }

        // Đảm bảo tên hàm khớp với XAML: Click="OnCreateNewTaskClick"
        private async void OnCreateNewTaskClick(object sender, RoutedEventArgs e)
        {
            var form = new NewTaskForm();
            form.ReceiveDateInput.Date = DateTimeOffset.Now;

            // Tính toán nextId dựa trên năm hiện tại và AllTasks
            int currentYear = DateTime.Today.Year;
            int nextId = 1;
            if (ViewModel.AllTasks != null && ViewModel.AllTasks.Any())
            {
                var yearTasks = ViewModel.AllTasks.Where(t => t.Year == currentYear);
                if (yearTasks.Any())
                {
                    nextId = yearTasks.Max(t => t.Id) + 1;
                }
            }

            string username = ConfigLoader.CurrentUser;
            if (string.Equals(username, "Chinvn", StringComparison.OrdinalIgnoreCase))
            {
                username = "admins";
            }
            else if (string.Equals(username, "Kietnht", StringComparison.OrdinalIgnoreCase))
            {
                username = "tuank";
            }
            else if (string.IsNullOrEmpty(username))
            {
                username = "user";
            }
            form.GroupCodeInput.Text = $"Thẩm định {nextId}_{username.ToLower()}";

            ContentDialog dialog = new()
            {
                Title = "Thêm hồ sơ thẩm định mới",
                PrimaryButtonText = "Lưu hồ sơ",
                CloseButtonText = "Hủy",
                DefaultButton = ContentDialogButton.Primary,
                Content = form,
                XamlRoot = this.XamlRoot
            };

            try
            {
                if (await dialog.ShowAsync() == ContentDialogResult.Primary)
                {
                    string folderName = form.GroupCodeInput.Text?.Trim() ?? string.Empty;
                if (string.IsNullOrEmpty(folderName))
                {
                    await ShowErrorDialog("Lỗi nhập liệu", "Mã nhóm/Thư mục không được để trống.");
                    return;
                }

                DateTime receiveDate = form.ReceiveDateInput.Date?.DateTime ?? DateTime.Today;

                var newTask = new TaskItem
                {
                    Title = form.TitleInput.Text,
                    Category = ((ComboBoxItem)form.CategoryInput.SelectedItem)?.Content?.ToString() ?? "Khác",
                    Folder = folderName,
                    Status = "doing",
                    StartDate = receiveDate.ToString("dd/MM/yyyy"),
                    DueDate = receiveDate.AddDays(1).ToString("dd/MM/yyyy"),
                    Year = receiveDate.Year
                };

                // Tạo và bảo mật thư mục trên Cloud trước
                bool folderSuccess = await ViewModel.ApiService.CreateAndSecureFolderAsync(newTask.Folder, newTask.Year);
                if (!folderSuccess)
                {
                    await ShowErrorDialog("Lỗi tạo thư mục", "Không thể tạo hoặc phân quyền thư mục trên OneDrive Cloud. Vui lòng kiểm tra lại kết nối mạng.");
                    return;
                }

                bool success = await ViewModel.CreateTaskAsync(newTask);
                if (!success)
                {
                    await ShowErrorDialog("Lỗi lưu hồ sơ", "Không thể lưu hồ sơ mới lên Cloud. Vui lòng kiểm tra lại kết nối mạng hoặc cấu hình.");
                }
                }
                }
                catch (Exception ex)
                {
                    System.Diagnostics.Debug.WriteLine($"[LỖI] Không thể hiển thị dialog: {ex.Message}");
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

        private void OnFilterAllClick(object sender, RoutedEventArgs e) => ViewModel.ApplyFilter("all");
        private void OnFilterDoingClick(object sender, RoutedEventArgs e) => ViewModel.ApplyFilter("doing");
        private void OnFilterSentClick(object sender, RoutedEventArgs e) => ViewModel.ApplyFilter("sent");
        private void OnFilterDoneClick(object sender, RoutedEventArgs e) => ViewModel.ApplyFilter("done");

        private MenuFlyout BuildTaskFlyout(TaskItem task)
        {
            var flyout = new MenuFlyout();
            flyout.Items.Add(new MenuFlyoutItem { Text = "Mở thư mục OneDrive", Icon = new SymbolIcon(Symbol.Folder), Tag = task });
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
                if (text.Contains("OneDrive")) OnMenuOpenFolderClick(sender, e);
                else if (text.Contains("Hoàn thành")) OnMenuStatusXongClick(sender, e);
                else if (text.Contains("Chỉnh sửa")) OnMenuEditTaskClick(sender, e);
                else if (text.Contains("Lịch sử")) OnHistoryClick(sender, e);
                else if (text.Contains("quyền")) OnPermissionClick(sender, e);
                else if (text.Contains("chuyển")) OnTransferLinkClick(sender, e);
                else if (text.Contains("Xóa")) OnMenuDeleteTaskClick(sender, e);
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

        private void OnOpenFolderClick(object sender, RoutedEventArgs e)
        {
            if (sender is Button button && button.DataContext is TaskItem task)
            {
                ViewModel.OpenOneDriveFolder(task);
            }
        }

        private async void OnHistoryClick(object sender, RoutedEventArgs e)
        {
            var task = GetSelectedTaskFromMenu(sender);
            if (task == null) return;
            var dialog = new TaskHistoryDialog(task, task.History)
            {
                XamlRoot = this.XamlRoot
            };
            await dialog.ShowAsync();
        }

        private async void OnPermissionClick(object sender, RoutedEventArgs e)
        {
            var task = GetSelectedTaskFromMenu(sender);
            if (task == null) return;
            var dialog = new PermissionEditorDialog(task, ViewModel.ApiService)
            {
                XamlRoot = this.XamlRoot
            };
            await dialog.ShowAsync();
        }

        private async void OnTransferLinkClick(object sender, RoutedEventArgs e)
        {
            var task = GetSelectedTaskFromMenu(sender);
            if (task == null || _lanService == null) return;

            string link = _lanService.BuildTransferLink(task.Folder);
            string ip = LanTransferService.GetLanIp();
            var dialog = new TransferLinkDialog(link, task.Folder, ip)
            {
                XamlRoot = this.XamlRoot
            };
            await dialog.ShowAsync();
        }

        // Helper lấy task từ ContextFlyout
        private TaskItem? GetSelectedTaskFromMenu(object sender)
        {
            if (sender is MenuFlyoutItem { Parent: MenuFlyout flyout } &&
                flyout.Target is FrameworkElement element)
            {
                return element.DataContext as TaskItem;
            }
            return null;
        }

        #region --- HÀM XỬ LÝ CONTEXT MENU ---

        // Tính năng mới: Mở thư mục OneDrive
        private void OnMenuOpenFolderClick(object sender, RoutedEventArgs e)
        {
            if (GetSelectedTaskFromMenu(sender) is TaskItem task)
            {
                ViewModel.OpenOneDriveFolder(task);
            }
        }

        private async void OnMenuStatusXongClick(object sender, RoutedEventArgs e)
        {
            var task = GetSelectedTaskFromMenu(sender);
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
                }
                else
                {
                    await ShowErrorDialog("Lỗi", msg);
                }
            }
        }

        private async void OnMenuEditTaskClick(object sender, RoutedEventArgs e)
        {
            var task = GetSelectedTaskFromMenu(sender);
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
                }
                else
                {
                    await ShowErrorDialog("Lỗi", msg);
                }
            }
        }

        private async void OnMenuDeleteTaskClick(object sender, RoutedEventArgs e)
        {
            var task = GetSelectedTaskFromMenu(sender);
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
                if (!success)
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