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
        public TaskListViewModel ViewModel { get; }

        public TaskListPage()
        {
            this.InitializeComponent();
            ViewModel = new TaskListViewModel();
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
                TaskListView.ItemsSource = ViewModel.Tasks;
                System.Diagnostics.Debug.WriteLine($"[OK] Đã render thành công {ViewModel.Tasks.Count} gói thầu lên màn hình!");
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"[LỖI] Lỗi nạp data lên giao diện: {ex.Message}");
            }
        }

        // Tối ưu IDE0060: Thay đổi tên tham số không dùng thành dấu gạch dưới
        private async void RefreshButton_Click(object _, RoutedEventArgs _1)
        {
            await InitializeDataAsync();
        }

        // Tối ưu IDE0060: Thay đổi tên tham số không dùng thành dấu gạch dưới
        private void OpenFolderButton_Click(object sender, RoutedEventArgs _)
        {
            if (sender is Button btn && btn.DataContext is TaskItem selectedTask)
            {
                TaskListViewModel.OpenOneDriveFolder(selectedTask);
            }
        }
    }
}