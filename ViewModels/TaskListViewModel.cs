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
        private readonly ApiService _apiService = new ApiService();
        public ObservableCollection<TaskItem> Tasks { get; set; } = new ObservableCollection<TaskItem>();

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
        public void OpenOneDriveFolder(TaskItem selectedTask)
        {
            if (selectedTask == null || string.IsNullOrEmpty(selectedTask.ThuMucCon)) return;

            try
            {
                // Lấy tên User đang đăng nhập Windows hiện tại (Ví dụ: Hieuna, Hoangbh...)
                // Dùng Environment.UserName sẽ chuẩn xác hơn MachineName khi map theo tên người
                string currentUser = Environment.UserName.Trim();

                string oneDriveRoot = string.Empty;

                // Bảng ánh xạ đường dẫn gốc OneDrive thực tế của 4 anh em trong tổ
                var userPaths = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
                {
                    { "Hoangbh", @"D:\onedrive_bh\OneDrive - EVN\Nguyễn Anh Hiếu's files - Tổ Thẩm định" },
                    { "Kietnht", @"E:\OneDrive - EVN\Tệp của Nguyễn Anh Hiếu - Tổ Thẩm định" },
                    { "Chinvn",  @"D:\OneDrive - EVN\Tệp của Nguyễn Anh Hiếu - Tổ Thẩm định" },
                    { "hieuna_3",  @"D:\onedrive_hieuna\OneDrive - EVN\Tổ Thẩm định" }
                };

                // Khớp tên User (Không phân biệt hoa thường nhờ StringComparer.OrdinalIgnoreCase)
                if (userPaths.TryGetValue(currentUser, out oneDriveRoot))
                {
                    // Ghép Đường dẫn gốc + Đuôi thư mục con từ SQLite (Ví dụ: \SCTX_2026\Dot_4_S3)
                    string fullPath = Path.Combine(oneDriveRoot, selectedTask.ThuMucCon.TrimStart('\\', '/'));

                    // Kiểm tra nếu thư mục thực sự tồn tại trên ổ đĩa thì mới mở
                    if (Directory.Exists(fullPath))
                    {
                        Process.Start(new ProcessStartInfo
                        {
                            FileName = fullPath,
                            UseShellExecute = true // Kích hoạt trình mở thư mục Native của Windows
                        });
                    }
                }
            }
            catch (Exception)
            {
                // Bỏ qua hoặc ghi log nếu có lỗi xảy ra (ví dụ máy chưa đồng bộ xong folder)
            }
        }
    }
}