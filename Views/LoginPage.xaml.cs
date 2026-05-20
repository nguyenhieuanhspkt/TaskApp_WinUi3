using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using System;
using System.Diagnostics;
using System.IO;
using System.Threading.Tasks;
using TaskApp_WinUI3.Helpers;

namespace TaskApp_WinUI3.Views
{
    public sealed partial class LoginPage : Page
    {
        public LoginPage()
        {
            this.InitializeComponent();
        }

        private async void StartButton_Click(object _, RoutedEventArgs _1)
        {
            object? selected = UserComboBox?.SelectedItem;

            // Kiểm tra lựa chọn từ ComboBox
            string selectedUser = selected is ComboBoxItem item
                ? (item.Content?.ToString() ?? string.Empty)
                : (selected?.ToString() ?? string.Empty);

            if (string.IsNullOrEmpty(selectedUser))
            {
                await ShowMessage("Lỗi", "Vui lòng chọn tài khoản từ danh sách.");
                return;
            }

            // 1. Kiểm tra xác thực đường dẫn qua ConfigLoader
            if (!await ValidateUserEnvironment(selectedUser)) return;

            // 2. Lưu thông tin đăng nhập
            ConfigLoader.CurrentUser = selectedUser;
            Debug.WriteLine($"[INFO] Đăng nhập thành công với user: {ConfigLoader.CurrentUser}");

            // 3. Xử lý kích thước cửa sổ
            IntPtr hWnd = IntPtr.Zero;
            if (this.XamlRoot != null && this.XamlRoot.ContentIslandEnvironment != null)
            {
                var windowId = this.XamlRoot.ContentIslandEnvironment.AppWindowId;
                hWnd = Microsoft.UI.Win32Interop.GetWindowFromWindowId(windowId);
            }
            if (hWnd == IntPtr.Zero) hWnd = Process.GetCurrentProcess().MainWindowHandle;

            if (hWnd != IntPtr.Zero)
            {
                var finalWindowId = Microsoft.UI.Win32Interop.GetWindowIdFromWindow(hWnd);
                var appWindow = Microsoft.UI.Windowing.AppWindow.GetFromWindowId(finalWindowId);
                if (appWindow != null)
                {
                    appWindow.Resize(new Windows.Graphics.SizeInt32(1200, 800));
                }
            }

            // 4. Chuyển trang
            this.Frame?.Navigate(typeof(TaskListPage));
        }

        // Phương thức kiểm tra thư mục riêng biệt
        private async Task<bool> ValidateUserEnvironment(string username)
        {
            string? path = ConfigLoader.GetPathForUser(username);
            Debug.WriteLine($"[DEBUG] Đường dẫn code nhận được: '{path}'");
            Debug.WriteLine($"[DEBUG] Độ dài chuỗi: {path.Length}");
            Debug.WriteLine($"[DEBUG] Kiểm tra tồn tại: {Directory.Exists(path)}");
            if (string.IsNullOrEmpty(path) || !Directory.Exists(path))
            {
                await ShowMessage("Lỗi xác thực OneDrive",
                    $"Không tìm thấy thư mục làm việc hợp lệ cho tài khoản '{username}'. \nĐường dẫn yêu cầu: {path}");
                return false;
            }
            return true;
        }

        // Hàm hỗ trợ hiển thị ContentDialog
        private async Task ShowMessage(string title, string content)
        {
            ContentDialog dialog = new ContentDialog
            {
                Title = title,
                Content = content,
                CloseButtonText = "OK",
                XamlRoot = this.XamlRoot
            };
            await dialog.ShowAsync();
        }
    }
}