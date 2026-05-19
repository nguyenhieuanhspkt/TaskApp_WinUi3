using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using System;
using TaskApp_WinUI3.Models;
using TaskApp_WinUI3.ViewModels;

namespace TaskApp_WinUI3.Views
{
    public sealed partial class TaskListPage : Page
    {
        // Khởi tạo tầng logic ViewModel
        public TaskListViewModel ViewModel { get; } = new TaskListViewModel();

        public TaskListPage()
        {
            this.InitializeComponent();

            // TUYỆT ĐỐI KHÔNG gán ItemsSource hay gọi API ở đây nữa
            // Đăng ký sự kiện Loaded: Khi nào trang XAML vẽ xong hoàn toàn trên màn hình
            this.Loaded += TaskListPage_Loaded;
        }

        private async void TaskListPage_Loaded(object sender, RoutedEventArgs e)
        {
            try
            {
                // 1. Trang đã vẽ xong, giờ gán nguồn dữ liệu an toàn 100% không sợ lỗi ánh xạ
                TaskListView.ItemsSource = ViewModel.Tasks;

                // 2. Tiến hành gọi API FastAPI bốc dữ liệu về đổ vào bảng
                await ViewModel.LoadTasksAsync();
            }
            catch (Exception)
            {
                // Chặn toàn bộ lỗi crash luồng nếu API có vấn đề
            }
        }

        // Xử lý sự kiện khi bấm nút Làm mới dữ liệu
        private async void RefreshButton_Click(object sender, RoutedEventArgs e)
        {
            await ViewModel.LoadTasksAsync();
        }

        // Xử lý sự kiện bấm nút: Mở OneDrive tương ứng máy trạm
        private void OpenFolderButton_Click(object sender, RoutedEventArgs e)
        {
            var button = sender as Button;
            if (button != null && button.DataContext is TaskItem selectedTask)
            {
                ViewModel.OpenOneDriveFolder(selectedTask);
            }
        }
    }
}