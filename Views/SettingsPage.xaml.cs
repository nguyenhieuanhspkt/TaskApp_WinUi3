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
                
                // Nạp từ biến môi trường nếu có, nếu không lấy từ cấu hình đã lưu
                string envTenantId = Environment.GetEnvironmentVariable("TENANT_ID") ?? string.Empty;
                TenantIdTextBox.Text = !string.IsNullOrEmpty(envTenantId) ? envTenantId : admin.TenantId;

                string envClientId = Environment.GetEnvironmentVariable("CLIENT_ID") ?? string.Empty;
                ClientIdTextBox.Text = !string.IsNullOrEmpty(envClientId) ? envClientId : admin.ClientId;

                DriveIdTextBox.Text = admin.DriveId;
                RootFolderIdTextBox.Text = admin.RootFolderId;
                FolderUrlTextBox.Text = admin.FolderUrl;
                SiteIdTextBox.Text = admin.SiteId;
                ListIdTextBox.Text = admin.ListId;
                ListNameTextBox.Text = string.IsNullOrEmpty(admin.ListName) ? "TaskApp_Database" : admin.ListName;

                UserEmailTextBox.Text = user.UserEmail;
                LocalPathTextBox.Text = user.LocalRootPath;
                PrivatePathTextBox.Text = user.PrivateRootPath;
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
            // Lấy cấu hình cũ trước khi ghi đè để có thể cập nhật lại đường dẫn từ lịch sử và bảo toàn dữ liệu
            var (oldAdmin, oldUser) = SettingsService.LoadSettings();
            string oldLocalRoot = oldUser.LocalRootPath;
 
            // 1. Thu thập dữ liệu nhập
            string inputTenantId = TenantIdTextBox.Text.Trim();
            string inputClientId = ClientIdTextBox.Text.Trim();
            string inputDriveId = DriveIdTextBox.Text.Trim();
            string inputRootFolderId = RootFolderIdTextBox.Text.Trim();
            string inputFolderUrl = FolderUrlTextBox.Text.Trim();
            string inputSiteId = SiteIdTextBox.Text.Trim();
            string inputListId = ListIdTextBox.Text.Trim();
            string inputListName = ListNameTextBox.Text.Trim();

            string inputUserEmail = UserEmailTextBox.Text.Trim();
            string inputLocalRootPath = LocalPathTextBox.Text.Trim();
            string inputPrivatePath = PrivatePathTextBox.Text.Trim();

            // Xác định xem người dùng có thực sự thay đổi cấu hình Admin so với bản lưu cũ không
            bool isAdminModified = !string.IsNullOrEmpty(inputClientId) && (
                inputTenantId != oldAdmin.TenantId ||
                inputClientId != oldAdmin.ClientId ||
                inputDriveId != oldAdmin.DriveId ||
                inputRootFolderId != oldAdmin.RootFolderId ||
                inputFolderUrl != oldAdmin.FolderUrl ||
                inputSiteId != oldAdmin.SiteId ||
                inputListId != oldAdmin.ListId ||
                inputListName != oldAdmin.ListName
            );

            // Gộp cấu hình: Nếu để trống ô nhập trên giao diện thì lấy từ Env Var hoặc mặc định Tenant ID của tổ chức
            string envTenantId = Environment.GetEnvironmentVariable("TENANT_ID") ?? string.Empty;
            string tenantId = string.IsNullOrEmpty(inputTenantId)
                ? (!string.IsNullOrEmpty(envTenantId) ? envTenantId : (!string.IsNullOrEmpty(oldAdmin.TenantId) ? oldAdmin.TenantId : SettingsService.DefaultTenantId))
                : inputTenantId;

            string envClientId = Environment.GetEnvironmentVariable("CLIENT_ID") ?? string.Empty;
            string clientId = string.IsNullOrEmpty(inputClientId)
                ? (!string.IsNullOrEmpty(envClientId) ? envClientId : (!string.IsNullOrEmpty(oldAdmin.ClientId) ? oldAdmin.ClientId : SettingsService.DefaultClientId))
                : inputClientId;

            string driveId = string.IsNullOrEmpty(inputDriveId) ? oldAdmin.DriveId : inputDriveId;
            string rootFolderId = string.IsNullOrEmpty(inputRootFolderId) ? oldAdmin.RootFolderId : inputRootFolderId;
            string folderUrl = string.IsNullOrEmpty(inputFolderUrl) ? oldAdmin.FolderUrl : inputFolderUrl;
            string siteId = string.IsNullOrEmpty(inputSiteId) ? oldAdmin.SiteId : inputSiteId;
            string listId = string.IsNullOrEmpty(inputListId) ? oldAdmin.ListId : inputListId;
            string listName = string.IsNullOrEmpty(inputListName) ? (string.IsNullOrEmpty(oldAdmin.ListName) ? "TaskApp_Database" : oldAdmin.ListName) : inputListName;

            string userEmail = string.IsNullOrEmpty(inputUserEmail) ? oldUser.UserEmail : inputUserEmail;
            string localRootPath = string.IsNullOrEmpty(inputLocalRootPath) ? oldUser.LocalRootPath : inputLocalRootPath;

            // Kiểm tra xem có cấu hình Admin và cấu hình User hay không
            bool hasAdminConfig = !string.IsNullOrEmpty(tenantId) && !string.IsNullOrEmpty(clientId) &&
                                  ((!string.IsNullOrEmpty(driveId) && !string.IsNullOrEmpty(rootFolderId)) || !string.IsNullOrEmpty(folderUrl));

            bool hasUserConfig = !string.IsNullOrEmpty(userEmail) && !string.IsNullOrEmpty(localRootPath);

            // Báo lỗi nếu không điền bất cứ tab nào
            if (!hasAdminConfig && !hasUserConfig)
            {
                await ShowMessageDialog("Thông báo", "Vui lòng nhập cấu hình Admin (Client ID & Folder URL/thủ công) hoặc cấu hình User để thực hiện lưu.");
                return;
            }

            // 2. Kích hoạt trạng thái loading (khóa UI)
            SetControlsEnabledState(false);
            ProgressText.Text = "Đang lưu cấu hình...";

            try
            {
                // 3. Lưu thông số cấu hình xuống bộ nhớ cục bộ tạm thời (sẽ ghi đè DriveId/RootFolderId/SiteId/ListId sau khi phân giải nếu cần)
                var admin = new AdminSettings
                {
                    TenantId = tenantId,
                    ClientId = clientId,
                    DriveId = driveId,
                    RootFolderId = rootFolderId,
                    FolderUrl = folderUrl,
                    SiteId = siteId,
                    ListId = listId,
                    ListName = listName
                };

                var user = new UserSettings
                {
                    UserEmail = userEmail,
                    LocalRootPath = localRootPath,
                    PrivateRootPath = inputPrivatePath
                };

                SettingsService.SaveSettings(admin, user);

                // 4. Quét local folders để xây dựng mapping path
                var folderPaths = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                if (!string.IsNullOrEmpty(localRootPath) && Directory.Exists(localRootPath))
                {
                    foreach (string yearDir in Directory.GetDirectories(localRootPath))
                    {
                        string yearName = Path.GetFileName(yearDir);
                        foreach (string folderDir in Directory.GetDirectories(yearDir))
                        {
                            string folderName = Path.GetFileName(folderDir);
                            if (!folderPaths.ContainsKey(folderName))
                                folderPaths[folderName] = Path.Combine(localRootPath, yearName, folderName);
                        }
                    }
                }

                SettingsService.SaveScannedFolders(folderPaths);
                WeakReferenceMessenger.Default.Send(new FoldersUpdatedMessage(folderPaths));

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
            FolderUrlTextBox.IsEnabled = enabled;
            SiteIdTextBox.IsEnabled = enabled;
            ListIdTextBox.IsEnabled = enabled;
            ListNameTextBox.IsEnabled = enabled;
            UserEmailTextBox.IsEnabled = enabled;
            LocalPathTextBox.IsEnabled = enabled;
            PrivatePathTextBox.IsEnabled = enabled;
            BrowseFolderButton.IsEnabled = enabled;
            BrowsePrivateFolderButton.IsEnabled = enabled;
            SaveButton.IsEnabled = enabled;
            CancelButton.IsEnabled = enabled;
            BackButton.IsEnabled = enabled;
            TestConnectionButton.IsEnabled = enabled;

            // Hiển thị/Ẩn lớp mờ Loading
            ProgressOverlay.Visibility = enabled ? Visibility.Collapsed : Visibility.Visible;
            LoadingRing.IsActive = !enabled;
        }

        /// <summary>
        /// Kiểm tra thư mục local OneDrive (app hoạt động local, không cần Graph API)
        /// </summary>
        private async void OnTestConnectionClick(object sender, RoutedEventArgs e)
        {
            string localPath = LocalPathTextBox.Text.Trim();
            if (string.IsNullOrEmpty(localPath) || !Directory.Exists(localPath))
            {
                await ShowMessageDialog("Kiểm tra thư mục", "Đường dẫn OneDrive local không tồn tại. Vui lòng kiểm tra lại.");
                return;
            }

            int folderCount = Directory.GetDirectories(localPath).Length;
            await ShowMessageDialog("Kiểm tra thành công ✅",
                $"Thư mục OneDrive local hợp lệ.\nĐường dẫn: {localPath}\nTổng cộng: {folderCount} thư mục.");
        }

        /// <summary>
        /// Lựa chọn thư mục hồ sơ mật cục bộ thông qua FolderPicker
        /// </summary>
        private async void OnBrowsePrivateFolderClick(object sender, RoutedEventArgs e)
        {
            try
            {
                var folderPicker = new Windows.Storage.Pickers.FolderPicker();
                folderPicker.FileTypeFilter.Add("*");

                IntPtr hWnd = GetWindowHandle();
                WinRT.Interop.InitializeWithWindow.Initialize(folderPicker, hWnd);

                var folder = await folderPicker.PickSingleFolderAsync();
                if (folder != null)
                {
                    PrivatePathTextBox.Text = folder.Path;
                }
            }
            catch (Exception ex)
            {
                await ShowMessageDialog("Lỗi chọn thư mục", $"Không thể mở hộp thoại chọn thư mục: {ex.Message}");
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
