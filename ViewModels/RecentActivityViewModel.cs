using System;
using System.Collections.ObjectModel;
using System.Diagnostics;
using System.Windows.Input;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using TaskApp_WinUI3.Models;

namespace TaskApp_WinUI3.ViewModels
{
    public class RecentActivityViewModel : ObservableObject
    {
        public ObservableCollection<ActivityModel> Activities { get; } = new();

        public ICommand RefreshCommand { get; }

        public RecentActivityViewModel()
        {
            Debug.WriteLine("[RecentActivityViewModel] Khởi tạo RecentActivityViewModel...");
            RefreshCommand = new RelayCommand(LoadMockActivities);
            LoadMockActivities();
        }

        private void LoadMockActivities()
        {
            Debug.WriteLine("[RecentActivityViewModel] LoadMockActivities bắt đầu chạy...");
            Activities.Clear();

            // Mock activities from 4 users in config.json: Hoangbh, Kietnht, Chinvn, hieuna_3
            Activities.Add(new ActivityModel
            {
                Id = "1",
                UserName = "hieuna_3",
                UserAvatar = "HN",
                ActionDescription = "đã tạo hồ sơ thẩm định mới \"Thẩm định trạm biến áp 110kV\"",
                Timestamp = DateTime.Now.AddMinutes(-5)
            });

            Activities.Add(new ActivityModel
            {
                Id = "2",
                UserName = "Kietnht",
                UserAvatar = "KN",
                ActionDescription = "đã phê duyệt hồ sơ \"Báo cáo thẩm tra thiết kế kỹ thuật\"",
                Timestamp = DateTime.Now.AddMinutes(-15)
            });

            Activities.Add(new ActivityModel
            {
                Id = "3",
                UserName = "Chinvn",
                UserAvatar = "CN",
                ActionDescription = "đã cập nhật trạng thái hồ sơ sang \"Đang xử lý\"",
                Timestamp = DateTime.Now.AddMinutes(-45)
            });

            Activities.Add(new ActivityModel
            {
                Id = "4",
                UserName = "Hoangbh",
                UserAvatar = "HB",
                ActionDescription = "đã tải lên tài liệu đính kèm mới \"Dự toán chi phí thiết bị.xlsx\"",
                Timestamp = DateTime.Now.AddHours(-2)
            });

            Activities.Add(new ActivityModel
            {
                Id = "5",
                UserName = "hieuna_3",
                UserAvatar = "HN",
                ActionDescription = "đã hoàn thành thẩm định gói thầu \"Vật tư thiết bị đợt 2\"",
                Timestamp = DateTime.Now.AddHours(-4)
            });

            Activities.Add(new ActivityModel
            {
                Id = "6",
                UserName = "Chinvn",
                UserAvatar = "CN",
                ActionDescription = "đã gửi yêu cầu cấp quyền truy cập OneDrive cho Tổ Thẩm định",
                Timestamp = DateTime.Now.AddHours(-6)
            });

            Activities.Add(new ActivityModel
            {
                Id = "7",
                UserName = "Kietnht",
                UserAvatar = "KN",
                ActionDescription = "đã thêm bình luận mới vào hồ sơ \"Trạm cắt 220kV Khánh Hòa\"",
                Timestamp = DateTime.Now.AddHours(-12)
            });

            Activities.Add(new ActivityModel
            {
                Id = "8",
                UserName = "Hoangbh",
                UserAvatar = "HB",
                ActionDescription = "đã chuyển đổi một hồ sơ sang chế độ \"Riêng tư\"",
                Timestamp = DateTime.Now.AddDays(-1)
            });

            Activities.Add(new ActivityModel
            {
                Id = "9",
                UserName = "hieuna_3",
                UserAvatar = "HN",
                ActionDescription = "đã thay đổi thời hạn hoàn thành của hồ sơ dự án",
                Timestamp = DateTime.Now.AddDays(-2)
            });

            Activities.Add(new ActivityModel
            {
                Id = "10",
                UserName = "Chinvn",
                UserAvatar = "CN",
                ActionDescription = "đã đăng xuất khỏi phiên làm việc",
                Timestamp = DateTime.Now.AddDays(-3)
            });

            Debug.WriteLine($"[RecentActivityViewModel] LoadMockActivities hoàn thành. Đã tải {Activities.Count} hoạt động.");
        }
    }
}
