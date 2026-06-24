using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Navigation;
using System;
using System.Collections.Generic;
using System.IO;
using System.Threading.Tasks;
using TaskApp_WinUI3.Services;
using TaskApp_WinUI3.Messages;
using CommunityToolkit.Mvvm.Messaging;

namespace TaskApp_WinUI3.Views
{
    public sealed partial class SettingsPage : Page
    {
        public SettingsPage()
        {
            this.InitializeComponent();
        }

        protected override void OnNavigatedTo(NavigationEventArgs e)
        {
            base.OnNavigatedTo(e);
            LoadSavedSettings();
        }

        /// <summary>
        /// Điền dữ liệu cấu hình đã lưu vào các trường nhập liệu
        /// </summary>
        private void LoadSavedSettings()
        {
            try
            {
                var (admin, user) = SettingsService.LoadSettings();
                TenantIdTextBox.Text = admin.TenantId;
                ClientIdTextBox.Text = admin.ClientId;
                DriveIdTextBox.Text = admin.DriveId;
                RootFolderIdTextBox.Text = admin.RootFolderId;

                UserEmailTextBox.Text = user.UserEmail;
                LocalPathTextBox.Text = user.LocalRootPath;
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"[SettingsPage] Lỗi tải cấu hình: {ex.Message}");
            }
        }

        /// <summary>
        /// Xử lý chuyển tab hiển thị giữa Admin và User
        /// </summary>
        private void OnNavSelectionChanged(NavigationView sender, NavigationViewSelectionChangedEventArgs args)
        {
            if (args.SelectedItemContainer is NavigationViewItem selectedItem)
            {
                string tag = selectedItem.Tag?.ToString() ?? string.Empty;
                if (tag == "admin")
                {
                    AdminPanel.Visibility = Visibility.Visible;
                    UserPanel.Visibility = Visibility.Collapsed;
                }
                else if (tag == "user")
                {
                    AdminPanel.Visibility = Visibility.Collapsed;
                    UserPanel.Visibility = Visibility.Visible;
                }
            }
        }

        /// <summary>
        /// Lựa chọn thư mục cục bộ thông qua FolderPicker
        /// </summary>
        private async void OnBrowseFolderClick(object sender, RoutedEventArgs e)
        {
            try
            {
                var folderPicker = new Windows.Storage.Pickers.FolderPicker();
                folderPicker.FileTypeFilter.Add("*");

                // Lấy HWND (Window Handle) của ứng dụng WinUI 3
                IntPtr hWnd = GetWindowHandle();

                // Bắt buộc khởi tạo FolderPicker với Window handle trên WinUI 3
                WinRT.Interop.InitializeWithWindow.Initialize(folderPicker, hWnd);

                var folder = await folderPicker.PickSingleFolderAsync();
                if (folder != null)
                {
                    LocalPathTextBox.Text = folder.Path;
                }
            }
            catch (Exception ex)
            {
                await ShowMessageDialog("Lỗi chọn thư mục", $"Không thể mở hộp thoại chọn thư mục: {ex.Message}");
            }
        }

        /// <summary>
        /// Lấy handle của cửa sổ hiện tại
        /// </summary>
        private IntPtr GetWindowHandle()
        {
            IntPtr hWnd = IntPtr.Zero;
            if (this.XamlRoot != null && this.XamlRoot.ContentIslandEnvironment != null)
            {
                var windowId = this.XamlRoot.ContentIslandEnvironment.AppWindowId;
                hWnd = Microsoft.UI.Win32Interop.GetWindowFromWindowId(windowId);
            }
            if (hWnd == IntPtr.Zero)
            {
                hWnd = System.Diagnostics.Process.GetCurrentProcess().MainWindowHandle;
            }
            return hWnd;
        }

        /// <summary>
        /// Lưu cấu hình và đồng bộ danh sách thư mục từ OneDrive Cloud
        /// </summary>
        private async void OnSaveClick(object sender, RoutedEventArgs e)
        {
            // 1. Thu thập dữ liệu nhập
            string tenantId = TenantIdTextBox.Text.Trim();
            string clientId = ClientIdTextBox.Text.Trim();
            string driveId = DriveIdTextBox.Text.Trim();
            string rootFolderId = RootFolderIdTextBox.Text.Trim();

            string userEmail = UserEmailTextBox.Text.Trim();
            string localRootPath = LocalPathTextBox.Text.Trim();

            // Kiểm tra các trường dữ liệu bắt buộc
            if (string.IsNullOrEmpty(tenantId) || string.IsNullOrEmpty(clientId) ||
                string.IsNullOrEmpty(driveId) || string.IsNullOrEmpty(rootFolderId) ||
                string.IsNullOrEmpty(userEmail) || string.IsNullOrEmpty(localRootPath))
            {
                await ShowMessageDialog("Thông báo", "Vui lòng nhập đầy đủ các trường thông tin cấu hình.");
                return;
            }

            // 2. Kích hoạt trạng thái loading (khóa UI)
            SetControlsEnabledState(false);
            ProgressText.Text = "Đang xác thực tài khoản & Quét OneDrive...";

            try
            {
                // 3. Lưu thông số cấu hình xuống bộ nhớ cục bộ
                var admin = new AdminSettings
                {
                    TenantId = tenantId,
                    ClientId = clientId,
                    DriveId = driveId,
                    RootFolderId = rootFolderId
                };

                var user = new UserSettings
                {
                    UserEmail = userEmail,
                    LocalRootPath = localRootPath
                };

                SettingsService.SaveSettings(admin, user);

                // Buộc xóa Cache token cũ để thực hiện xác thực tươi (verify thông tin nhập mới)
                SettingsService.ClearTokenCache();

                // 4. Kết nối Microsoft Graph API và đồng bộ
                var graphService = new GraphApiService();

                // Lấy handle của ứng dụng để truyền cho popup Microsoft
                IntPtr hWnd = GetWindowHandle();

                // Lấy access token mới (có thể hiện popup đăng nhập)
                string accessToken = await graphService.GetAccessTokenAsync(tenantId, clientId, hWnd);

                // Quét danh sách thư mục con
                var folders = await graphService.GetChildFoldersAsync(accessToken, driveId, rootFolderId);

                // 5. Chuẩn hóa tên thư mục và tính toán đường dẫn local
                var folderPaths = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                foreach (var folder in folders)
                {
                    string cleanedName = SanitizeFolderName(folder.Name);
                    string calculatedPath = Path.Combine(localRootPath, cleanedName);
                    
                    // Lưu map: Tên thư mục gốc từ Cloud -> Đường dẫn cục bộ đã chuẩn hóa
                    folderPaths[folder.Name] = calculatedPath;
                }

                // 6. Lưu kết quả map và gửi tín hiệu đồng bộ cho MainPage/TaskListPage
                SettingsService.SaveScannedFolders(folderPaths);
                
                // Gửi tin nhắn đồng bộ tức thì cho ViewModel
                WeakReferenceMessenger.Default.Send(new FoldersUpdatedMessage(folderPaths));

                // 7. Mở khóa UI và báo thành công
                SetControlsEnabledState(true);
                await ShowMessageDialog("Đồng bộ thành công", $"Đã xác thực và đồng bộ thành công {folders.Count} thư mục hồ sơ.");

                // Quay về trang danh sách
                NavigateBack();
            }
            catch (Exception ex)
            {
                // Mở khóa UI và báo lỗi
                SetControlsEnabledState(true);
                await ShowMessageDialog("Lỗi đồng bộ", $"Có lỗi xảy ra: {ex.Message}");
            }
        }

        private void OnCancelClick(object sender, RoutedEventArgs e)
        {
            NavigateBack();
        }

        private void OnBackClick(object sender, RoutedEventArgs e)
        {
            NavigateBack();
        }

        private void NavigateBack()
        {
            if (this.Frame != null && this.Frame.CanGoBack)
            {
                this.Frame.GoBack();
            }
            else
            {
                this.Frame?.Navigate(typeof(TaskListPage));
            }
        }

        /// <summary>
        /// Bật/Tắt các điều khiển trên giao diện để khóa thao tác của người dùng
        /// </summary>
        private void SetControlsEnabledState(bool enabled)
        {
            NavView.IsEnabled = enabled;
            TenantIdTextBox.IsEnabled = enabled;
            ClientIdTextBox.IsEnabled = enabled;
            DriveIdTextBox.IsEnabled = enabled;
            RootFolderIdTextBox.IsEnabled = enabled;
            UserEmailTextBox.IsEnabled = enabled;
            LocalPathTextBox.IsEnabled = enabled;
            BrowseFolderButton.IsEnabled = enabled;
            SaveButton.IsEnabled = enabled;
            CancelButton.IsEnabled = enabled;
            BackButton.IsEnabled = enabled;
            TestConnectionButton.IsEnabled = enabled;

            // Hiển thị/Ẩn lớp mờ Loading
            ProgressOverlay.Visibility = enabled ? Visibility.Collapsed : Visibility.Visible;
            LoadingRing.IsActive = !enabled;
        }

        /// <summary>
        /// Chạy thử luồng kết nối tương tác với Microsoft Account
        /// </summary>
        private async void OnTestConnectionClick(object sender, RoutedEventArgs e)
        {
            string tenantId = TenantIdTextBox.Text.Trim();
            string clientId = ClientIdTextBox.Text.Trim();
            string driveId = DriveIdTextBox.Text.Trim();
            string rootFolderId = RootFolderIdTextBox.Text.Trim();

            // Kiểm tra thông số Admin bắt buộc
            if (string.IsNullOrEmpty(tenantId) || string.IsNullOrEmpty(clientId) ||
                string.IsNullOrEmpty(driveId) || string.IsNullOrEmpty(rootFolderId))
            {
                await ShowMessageDialog("Đăng nhập tài khoản", "Vui lòng điền đầy đủ thông tin Admin (Tenant ID, Client ID, Drive ID, Root Folder ID) để kiểm tra.");
                return;
            }

            // Khóa giao diện và hiển thị loading chuyên dụng
            SetControlsEnabledState(false);
            ProgressText.Text = "Đang mở cửa sổ đăng nhập Microsoft...";

            try
            {
                var graphService = new GraphApiService();

                // Lấy handle của ứng dụng để làm cha cho cửa sổ popup MSAL.NET
                IntPtr hWnd = GetWindowHandle();

                // 1. Kiểm thử lấy Token qua đăng nhập popup tương tác (bypassCache: true)
                string accessToken = await graphService.GetAccessTokenAsync(tenantId, clientId, hWnd, bypassCache: true);

                ProgressText.Text = "Đăng nhập thành công! Đang quét thử thư mục OneDrive...";

                // 2. Kiểm thử gọi API quét thư mục
                var folders = await graphService.GetChildFoldersAsync(accessToken, driveId, rootFolderId);

                // Mở khóa UI
                SetControlsEnabledState(true);

                // Thông báo thành công
                await ShowMessageDialog("Kết nối thành công ✅", 
                    $"Đã đăng nhập tài khoản và truy cập OneDrive thành công!\nQuét được {folders.Count} thư mục hồ sơ từ Cloud.");
            }
            catch (Exception ex)
            {
                // Mở khóa UI
                SetControlsEnabledState(true);

                // Thông báo thất bại với chi tiết lỗi trực quan
                string errorMsg = ex.Message;
                if (errorMsg.Contains("403") || errorMsg.Contains("AccessDenied") || errorMsg.Contains("Authorization_RequestDenied"))
                {
                    errorMsg += "\n👉 Gợi ý: Tài khoản đăng nhập của bác có thể chưa có quyền truy cập vào Drive ID hoặc Root Folder ID này. Bác hãy kiểm tra lại phân quyền chia sẻ thư mục trên OneDrive.";
                }
                else if (errorMsg.Contains("404") || errorMsg.Contains("itemNotFound"))
                {
                    errorMsg += "\n👉 Gợi ý: Hãy chắc chắn Drive ID và Root Folder ID là chính xác.";
                }
                else if (errorMsg.Contains("90002") || errorMsg.Contains("AADSTS90002"))
                {
                    errorMsg += "\n👉 Gợi ý: Kiểm tra lại Tenant ID.";
                }
                else if (errorMsg.Contains("700016") || errorMsg.Contains("AADSTS700016"))
                {
                    errorMsg += "\n👉 Gợi ý: Hãy chắc chắn Client ID (Application ID) của bác là chính xác.";
                }

                await ShowMessageDialog("Đăng nhập thất bại ❌", $"Lỗi chi tiết:\n{errorMsg}");
            }
        }

        /// <summary>
        /// Loại bỏ các ký tự cấm đặt tên của hệ điều hành Windows
        /// </summary>
        private string SanitizeFolderName(string folderName)
        {
            if (string.IsNullOrEmpty(folderName)) return string.Empty;

            // Các ký tự cấm: \ / : * ? " < > |
            char[] invalidChars = Path.GetInvalidFileNameChars();
            
            // Thay thế bằng ký tự gạch ngang '-'
            foreach (char c in invalidChars)
            {
                folderName = folderName.Replace(c, '-');
            }

            // Loại bỏ khoảng trắng thừa ở 2 đầu
            return folderName.Trim();
        }

        /// <summary>
        /// Tiện ích hiển thị hộp thoại thông báo
        /// </summary>
        private async Task ShowMessageDialog(string title, string content)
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
