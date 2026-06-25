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

        public TaskListPage()
        {
            this.InitializeComponent();
        }

        protected override async void OnNavigatedTo(NavigationEventArgs e)
        {
            base.OnNavigatedTo(e);
            await InitializeDataAsync();
        }

        private async Task InitializeDataAsync()
        {
            try
            {
                // Cập nhật thông tin User hiển thị trên UI
                string currentUser = ConfigLoader.CurrentUser;
                var (_, userSettings) = SettingsService.LoadSettings();
                string userEmail = userSettings.UserEmail;
                
                bool isAdmin = string.Equals(currentUser, "hieuna_3", StringComparison.OrdinalIgnoreCase) ||
                               currentUser.StartsWith("hieuna", StringComparison.OrdinalIgnoreCase) ||
                               (!string.IsNullOrEmpty(userEmail) && userEmail.StartsWith("hieuna", StringComparison.OrdinalIgnoreCase));

                LoggedInUserText.Text = string.IsNullOrEmpty(currentUser) ? "Chưa đăng nhập" : currentUser;
                UserRoleText.Text = isAdmin ? "Trưởng phòng (Admin)" : "Chuyên viên";
                UserInitialText.Text = !string.IsNullOrEmpty(currentUser) ? currentUser.Substring(0, 1).ToUpper() : "U";

                await ViewModel.LoadTasksAsync();
                UpdateSystemStatusUI(ViewModel.IsOffline);
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"[LỖI] Lỗi nạp data: {ex.Message}");
            }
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
            if (GetSelectedTaskFromMenu(sender) is TaskItem task)
            {
                string oldStatus = task.Status;
                task.Status = "done";
                
                bool success = await ViewModel.UpdateTaskAsync(task);
                if (success)
                {
                    ViewModel.ApplyFilter("all");
                }
                else
                {
                    task.Status = oldStatus;
                    await ShowErrorDialog("Lỗi cập nhật", "Không thể cập nhật trạng thái lên Cloud. Vui lòng kiểm tra lại kết nối.");
                }
            }
        }

        private void OnMenuEditTaskClick(object sender, RoutedEventArgs e)
        {
            var task = GetSelectedTaskFromMenu(sender);
            if (task != null)
            {
                // Logic chỉnh sửa của bạn ở đây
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