using System;
using System.Collections.ObjectModel;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Threading.Tasks;
using TaskApp_WinUI3.Models;
using TaskApp_WinUI3.Services;

namespace TaskApp_WinUI3.ViewModels
{
    public class TaskListViewModel
    {
        private readonly ApiService _apiService = new();

        // Tối ưu dòng 17: Thay '= new()' bằng '= [];' để tắt hoàn toàn thông báo IDE0028
        public ObservableCollection<TaskItem> Tasks { get; set; } = [];

        // Gọi hàm từ ApiService để đổ dữ liệu lên bảng WinUI 3
        public async Task LoadTasksAsync()
        {
            var data = await _apiService.GetTasksAsync();
            Tasks.Clear();
            foreach (var item in data)
            {
                Tasks.Add(item);
            }
        }

        // TỰ ĐỘNG CHECK TÊN USER WINDOWS ĐỂ MỞ ĐÚNG THƯ MỤC ONEDRIVE CỦA TỔ THẨM ĐỊNH
        public static void OpenOneDriveFolder(TaskItem selectedTask)
        {
            if (selectedTask == null || string.IsNullOrEmpty(selectedTask.Folder)) return;

            try
            {
                // Lấy tên User đang đăng nhập Windows hiện tại (Ví dụ: Hieuna, Hoangbh...)
                string currentUser = Environment.UserName.Trim();

                // Bảng ánh xạ đường dẫn gốc OneDrive thực tế của 4 anh em trong tổ
                var userPaths = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
                {
                    { "Hoangbh", @"D:\onedrive_bh\OneDrive - EVN\Nguyễn Anh Hiếu's files - Tổ Thẩm định" },
                    { "Kietnht", @"E:\OneDrive - EVN\Tệp của Nguyễn Anh Hiếu - Tổ Thẩm định" },
                    { "Chinvn",  @"D:\OneDrive - EVN\Tệp của Nguyễn Anh Hiếu - Tổ Thẩm định" },
                    { "hieuna_3",  @"D:\onedrive_hieuna\OneDrive - EVN\Tổ Thẩm định" }
                };

                // Khai báo gộp biến 'out' trực tiếp trong hàm Check
                if (userPaths.TryGetValue(currentUser, out string? oneDriveRoot) && !string.IsNullOrEmpty(oneDriveRoot))
                {
                    string fullPath = Path.Combine(oneDriveRoot, selectedTask.Folder.TrimStart('\\', '/'));

                    // Kiểm tra nếu thư mục thực sự tồn tại trên ổ đĩa thì mới mở
                    if (Directory.Exists(fullPath))
                    {
                        Process.Start(new ProcessStartInfo
                        {
                            FileName = fullPath,
                            UseShellExecute = true
                        });
                    }
                }
            }
            catch (Exception)
            {
                // Bỏ qua hoặc ghi log nếu có lỗi xảy ra
            }
        }
    }
}