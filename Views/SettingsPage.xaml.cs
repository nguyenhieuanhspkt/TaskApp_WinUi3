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
            // Lấy cấu hình cũ trước khi ghi đè để có thể cập nhật lại đường dẫn từ lịch sử và bảo toàn dữ liệu
            var (oldAdmin, oldUser) = SettingsService.LoadSettings();
            string oldLocalRoot = oldUser.LocalRootPath;

            // 1. Thu thập dữ liệu nhập
            string inputTenantId = TenantIdTextBox.Text.Trim();
            string inputClientId = ClientIdTextBox.Text.Trim();
            string inputDriveId = DriveIdTextBox.Text.Trim();
            string inputRootFolderId = RootFolderIdTextBox.Text.Trim();

            string inputUserEmail = UserEmailTextBox.Text.Trim();
            string inputLocalRootPath = LocalPathTextBox.Text.Trim();

            // Xác định xem người dùng có thực sự thay đổi cấu hình Admin so với bản lưu cũ không
            bool isAdminModified = !string.IsNullOrEmpty(inputTenantId) && (
                inputTenantId != oldAdmin.TenantId ||
                inputClientId != oldAdmin.ClientId ||
                inputDriveId != oldAdmin.DriveId ||
                inputRootFolderId != oldAdmin.RootFolderId
            );

            // Gộp cấu hình: Nếu để trống ô nhập trên giao diện thì giữ nguyên giá trị cũ đã lưu
            string tenantId = string.IsNullOrEmpty(inputTenantId) ? oldAdmin.TenantId : inputTenantId;
            string clientId = string.IsNullOrEmpty(inputClientId) ? oldAdmin.ClientId : inputClientId;
            string driveId = string.IsNullOrEmpty(inputDriveId) ? oldAdmin.DriveId : inputDriveId;
            string rootFolderId = string.IsNullOrEmpty(inputRootFolderId) ? oldAdmin.RootFolderId : inputRootFolderId;

            string userEmail = string.IsNullOrEmpty(inputUserEmail) ? oldUser.UserEmail : inputUserEmail;
            string localRootPath = string.IsNullOrEmpty(inputLocalRootPath) ? oldUser.LocalRootPath : inputLocalRootPath;

            // Kiểm tra xem có cấu hình Admin và cấu hình User hay không
            bool hasAdminConfig = !string.IsNullOrEmpty(tenantId) && !string.IsNullOrEmpty(clientId) &&
                                  !string.IsNullOrEmpty(driveId) && !string.IsNullOrEmpty(rootFolderId);

            bool hasUserConfig = !string.IsNullOrEmpty(userEmail) && !string.IsNullOrEmpty(localRootPath);

            // Báo lỗi nếu không điền bất cứ tab nào
            if (!hasAdminConfig && !hasUserConfig)
            {
                await ShowMessageDialog("Thông báo", "Vui lòng nhập cấu hình Admin hoặc cấu hình User để thực hiện lưu.");
                return;
            }

            // 2. Kích hoạt trạng thái loading (khóa UI)
            SetControlsEnabledState(false);
            ProgressText.Text = "Đang lưu cấu hình...";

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

                // 4. Nếu có cấu hình Admin và thực sự sửa đổi hoặc chưa có dữ liệu quét trước đó -> Chạy đồng bộ OneDrive Cloud
                var scannedFolders = SettingsService.GetScannedFolders();
                bool needCloudSync = hasAdminConfig && (isAdminModified || scannedFolders.Count == 0);

                if (needCloudSync)
                {
                    ProgressText.Text = "Đang xác thực & Quét OneDrive Cloud...";
                    
                    // Buộc xóa Cache token cũ để xác thực tươi
                    SettingsService.ClearTokenCache();

                    var graphService = new GraphApiService();
                    IntPtr hWnd = GetWindowHandle();

                    // Lấy access token mới (có thể hiện popup đăng nhập)
                    string accessToken = await graphService.GetAccessTokenAsync(tenantId, clientId, hWnd);

                    // Quét danh sách thư mục con cấp 1 (Tổ Thẩm định)
                    var topFolders = await graphService.GetChildFoldersAsync(accessToken, driveId, rootFolderId);

                    // Chuẩn hóa tên thư mục và tính toán đường dẫn local đệ quy cho các thư mục năm
                    var folderPaths = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                    int totalMappedFolders = 0;

                    foreach (var folder in topFolders)
                    {
                        if (folder.Name.Trim().StartsWith("năm ", StringComparison.OrdinalIgnoreCase))
                        {
                            try
                            {
                                // Quét danh sách thư mục con bên trong thư mục năm
                                var subFolders = await graphService.GetChildFoldersAsync(accessToken, driveId, folder.Id);
                                foreach (var subFolder in subFolders)
                                {
                                    string cleanedSubName = SanitizeFolderName(subFolder.Name);
                                    string calculatedPath = !string.IsNullOrEmpty(localRootPath)
                                        ? Path.Combine(localRootPath, folder.Name, cleanedSubName)
                                        : string.Empty;
                                    
                                    folderPaths[subFolder.Name] = calculatedPath;
                                    totalMappedFolders++;
                                }
                            }
                            catch (Exception ex)
                            {
                                System.Diagnostics.Debug.WriteLine($"[SettingsPage] Không thể quét thư mục con của {folder.Name}: {ex.Message}");
                            }
                        }
                        else
                        {
                            string cleanedName = SanitizeFolderName(folder.Name);
                            string calculatedPath = !string.IsNullOrEmpty(localRootPath)
                                ? Path.Combine(localRootPath, cleanedName)
                                : string.Empty;
                            
                            folderPaths[folder.Name] = calculatedPath;
                            totalMappedFolders++;
                        }
                    }

                    // Lưu kết quả map và gửi tín hiệu đồng bộ cho MainPage/TaskListPage
                    SettingsService.SaveScannedFolders(folderPaths);
                    WeakReferenceMessenger.Default.Send(new FoldersUpdatedMessage(folderPaths));

                    SetControlsEnabledState(true);
                    await ShowMessageDialog("Đồng bộ thành công", $"Đã xác thực và đồng bộ thành công {totalMappedFolders} thư mục hồ sơ.");
                }
                // 5. Nếu KHÔNG có cấu hình Admin nhưng CÓ cấu hình User -> Tự động tính toán lại đường dẫn từ lịch sử
                else if (hasUserConfig)
                {
                    if (scannedFolders.Count > 0)
                    {
                        var updatedFolders = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                        foreach (var pair in scannedFolders)
                        {
                            string relativePath = pair.Value;
                            if (!string.IsNullOrEmpty(oldLocalRoot) && pair.Value.StartsWith(oldLocalRoot, StringComparison.OrdinalIgnoreCase))
                            {
                                relativePath = pair.Value.Substring(oldLocalRoot.Length).TrimStart('\\', '/');
                            }
                            else
                            {
                                int index = pair.Value.IndexOf("Năm ", StringComparison.OrdinalIgnoreCase);
                                if (index >= 0)
                                {
                                    relativePath = pair.Value.Substring(index);
                                }
                                else
                                {
                                    relativePath = SanitizeFolderName(pair.Key);
                                }
                            }
                            updatedFolders[pair.Key] = Path.Combine(localRootPath, relativePath);
                        }
                        SettingsService.SaveScannedFolders(updatedFolders);
                        WeakReferenceMessenger.Default.Send(new FoldersUpdatedMessage(updatedFolders));
                    }
                    
                    SetControlsEnabledState(true);
                    await ShowMessageDialog("Thông báo", "Đã cập nhật đường dẫn thư mục cục bộ thành công.");
                }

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
                var topFolders = await graphService.GetChildFoldersAsync(accessToken, driveId, rootFolderId);
                int totalMappedFolders = 0;

                foreach (var folder in topFolders)
                {
                    if (folder.Name.Trim().StartsWith("năm ", StringComparison.OrdinalIgnoreCase))
                    {
                        try
                        {
                            var subFolders = await graphService.GetChildFoldersAsync(accessToken, driveId, folder.Id);
                            totalMappedFolders += subFolders.Count;
                        }
                        catch (Exception ex)
                        {
                            System.Diagnostics.Debug.WriteLine($"[SettingsPage] Không thể quét thư mục con của {folder.Name}: {ex.Message}");
                        }
                    }
                    else
                    {
                        totalMappedFolders++;
                    }
                }

                // Mở khóa UI
                SetControlsEnabledState(true);

                // Thông báo thành công
                await ShowMessageDialog("Kết nối thành công ✅", 
                    $"Đã đăng nhập tài khoản và truy cập OneDrive thành công!\nTổng cộng quét được {totalMappedFolders} thư mục hồ sơ từ Cloud.");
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
