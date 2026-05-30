using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using System;
using System.Diagnostics;
using System.IO;
using System.Threading.Tasks;
using TaskApp_WinUI3.Helpers; // Giữ nguyên namespace helpers của bạn

namespace TaskApp_WinUI3.Views
{
    public sealed partial class LoginPage : Page
    {
        public LoginPage()
        {
            this.InitializeComponent();
        }

        private async void StartWorkButton_Click(object sender, RoutedEventArgs e)
        {
            // 1. Lấy dữ liệu an toàn từ ComboBox (xử lý cảnh báo CS8600)
            if (UserComboBox.SelectedItem is ComboBoxItem selectedItem)
            {
                string selectedUser = selectedItem.Content?.ToString() ?? string.Empty;

                if (string.IsNullOrEmpty(selectedUser))
                {
                    await ShowMessage("Lỗi", "Vui lòng chọn tài khoản từ danh sách.");
                    return;
                }

                // 2. Kiểm tra xác thực đường dẫn qua ConfigLoader (logic cũ)
                if (!await ValidateUserEnvironment(selectedUser)) return;

                // 3. Lưu thông tin đăng nhập
                ConfigLoader.CurrentUser = selectedUser;
                Debug.WriteLine($"[INFO] Đăng nhập thành công với user: {ConfigLoader.CurrentUser}");

                // 4. Xử lý kích thước cửa sổ (WinUI 3 Windowing)
                ResizeAppWindow(1200, 800);

                // 5. Chuyển trang
                this.Frame?.Navigate(typeof(TaskListPage));
            }
            else
            {
                await ShowMessage("Lỗi", "Vui lòng chọn tài khoản trước.");
            }
        }

        private void ResizeAppWindow(int width, int height)
        {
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
                appWindow?.Resize(new Windows.Graphics.SizeInt32(width, height));
            }
        }

        private async Task<bool> ValidateUserEnvironment(string username)
        {
            string? path = ConfigLoader.GetPathForUser(username);

            if (string.IsNullOrEmpty(path) || !Directory.Exists(path))
            {
                await ShowMessage("Lỗi xác thực OneDrive",
                    $"Không tìm thấy thư mục làm việc hợp lệ cho tài khoản '{username}'. \nĐường dẫn yêu cầu: {path}");
                return false;
            }
            return true;
        }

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