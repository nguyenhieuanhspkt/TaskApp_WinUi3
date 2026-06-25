using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Navigation;
using System;
using System.Threading.Tasks;
using TaskApp_WinUI3.Models;
using TaskApp_WinUI3.ViewModels;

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
                DateTime receiveDate = form.ReceiveDateInput.Date?.DateTime ?? DateTime.Today;

                var newTask = new TaskItem
                {
                    Title = form.TitleInput.Text,
                    Category = ((ComboBoxItem)form.CategoryInput.SelectedItem)?.Content?.ToString() ?? "Khác",
                    Folder = form.GroupCodeInput.Text,
                    Status = "Đang làm",
                    StartDate = receiveDate.ToString("dd/MM/yyyy"),
                    DueDate = receiveDate.AddDays(1).ToString("dd/MM/yyyy")
                };

                ViewModel.Tasks.Add(newTask);
            }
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

        private void OnMenuStatusXongClick(object sender, RoutedEventArgs e)
        {
            if (GetSelectedTaskFromMenu(sender) is TaskItem task)
                task.Status = "Hoàn thành";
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
                ViewModel.Tasks.Remove(task);
            }
        }

        #endregion
    }
}