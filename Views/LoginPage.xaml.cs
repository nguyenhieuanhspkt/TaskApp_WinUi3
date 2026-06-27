using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Threading.Tasks;
using TaskApp_WinUI3.Helpers;
using TaskApp_WinUI3.Services;
using TaskApp_WinUI3.Messages;
using CommunityToolkit.Mvvm.Messaging;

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
            try
            {
                object? selected = UserComboBox?.SelectedItem;

                string selectedUser = selected is ComboBoxItem item
                    ? (item.Content?.ToString() ?? string.Empty)
                    : (selected?.ToString() ?? string.Empty);

                if (string.IsNullOrEmpty(selectedUser))
                {
                    await ShowMessage("Lỗi", "Vui lòng chọn tài khoản từ danh sách.");
                    return;
                }

                if (!await ValidateUserEnvironment(selectedUser)) return;

                var (admin, user) = SettingsService.LoadSettings();
                string? resolvedEmail = ConfigLoader.GetEmailForUser(selectedUser);
                string? resolvedLocalPath = ConfigLoader.GetPathForUser(selectedUser);

                if (!string.IsNullOrEmpty(resolvedEmail))
                    user.UserEmail = resolvedEmail;
                if (!string.IsNullOrEmpty(resolvedLocalPath))
                    user.LocalRootPath = resolvedLocalPath;

                if (!string.IsNullOrEmpty(ConfigLoader.SharedFolderUrl) && admin.FolderUrl != ConfigLoader.SharedFolderUrl)
                {
                    admin.FolderUrl = ConfigLoader.SharedFolderUrl;
                    admin.DriveId = string.Empty;
                    admin.RootFolderId = string.Empty;
                }

                SettingsService.SaveSettings(admin, user);
                ConfigLoader.CurrentUser = selectedUser;
                Debug.WriteLine($"[INFO] Đăng nhập thành công với user: {ConfigLoader.CurrentUser}");

                string envTenantId = Environment.GetEnvironmentVariable("TENANT_ID") ?? string.Empty;
                string tenantId = !string.IsNullOrEmpty(admin.TenantId) ? admin.TenantId : (!string.IsNullOrEmpty(envTenantId) ? envTenantId : SettingsService.DefaultTenantId);

                string envClientId = Environment.GetEnvironmentVariable("CLIENT_ID") ?? string.Empty;
                string clientId = !string.IsNullOrEmpty(admin.ClientId) ? admin.ClientId : envClientId;

                string folderUrl = admin.FolderUrl;
                string driveId = admin.DriveId;
                string rootFolderId = admin.RootFolderId;

                bool hasAdminConfig = !string.IsNullOrEmpty(clientId) && (!string.IsNullOrEmpty(folderUrl) || (!string.IsNullOrEmpty(driveId) && !string.IsNullOrEmpty(rootFolderId)));

                if (hasAdminConfig)
                {
                    SetControlsEnabledState(false);
                    ProgressText.Text = "Đang kết nối OneDrive Cloud...";

                    try
                    {
                        IntPtr hWnd = GetWindowHandle();
                        var graphService = new GraphApiService();

                        string accessToken = await graphService.GetAccessTokenAsync(tenantId, clientId, hWnd);

                        if (!string.IsNullOrEmpty(folderUrl) && (string.IsNullOrEmpty(driveId) || string.IsNullOrEmpty(rootFolderId)))
                        {
                            ProgressText.Text = "Đang phân giải đường dẫn OneDrive...";
                            var resolved = await graphService.ResolveSharingUrlAsync(accessToken, folderUrl);
                            driveId = resolved.driveId;
                            rootFolderId = resolved.rootFolderId;

                            admin.DriveId = driveId;
                            admin.RootFolderId = rootFolderId;
                            SettingsService.SaveSettings(admin, user);
                        }

                        ProgressText.Text = "Đang quét và đồng bộ danh sách hồ sơ...";
                        var topFolders = await graphService.GetChildFoldersAsync(accessToken, driveId, rootFolderId);
                        var folderPaths = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

                        foreach (var folder in topFolders)
                        {
                            if (folder.Name.Trim().StartsWith("năm ", StringComparison.OrdinalIgnoreCase))
                            {
                                try
                                {
                                    var subFolders = await graphService.GetChildFoldersAsync(accessToken, driveId, folder.Id);
                                    foreach (var subFolder in subFolders)
                                    {
                                        string cleanedSubName = SanitizeFolderName(subFolder.Name);
                                        string calculatedPath = !string.IsNullOrEmpty(user.LocalRootPath)
                                            ? Path.Combine(user.LocalRootPath, folder.Name, cleanedSubName)
                                            : string.Empty;
                                        folderPaths[subFolder.Name] = calculatedPath;
                                    }
                                }
                                catch (Exception ex)
                                {
                                    Debug.WriteLine($"[LoginPage] Lỗi quét thư mục con của {folder.Name}: {ex.Message}");
                                }
                            }
                            else
                            {
                                string cleanedName = SanitizeFolderName(folder.Name);
                                string calculatedPath = !string.IsNullOrEmpty(user.LocalRootPath)
                                    ? Path.Combine(user.LocalRootPath, cleanedName)
                                    : string.Empty;
                                folderPaths[folder.Name] = calculatedPath;
                            }
                        }

                        SettingsService.SaveScannedFolders(folderPaths);
                        WeakReferenceMessenger.Default.Send(new FoldersUpdatedMessage(folderPaths));
                    }
                    catch (Exception ex)
                    {
                        Debug.WriteLine($"[LoginPage] Không thể đồng bộ OneDrive Cloud: {ex.Message}. Chuyển sang ngoại tuyến.");
                    }
                    finally
                    {
                        SetControlsEnabledState(true);
                    }
                }

                bool navSuccess = this.Frame?.Navigate(typeof(TaskListPage)) ?? false;
                if (!navSuccess)
                {
                    await ShowMessage("Lỗi", "Không thể chuyển sang trang quản lý hồ sơ. Frame.Navigate trả về false.");
                }
            }
            catch (Exception ex)
            {
                await ShowMessage("Lỗi", $"Đã xảy ra lỗi: {ex.Message}\n\nChi tiết: {ex}");
                System.Diagnostics.Debug.WriteLine($"[LoginPage] LỖI: {ex}");
            }
        }

        // Phương thức kiểm tra thư mục riêng biệt
        private async Task<bool> ValidateUserEnvironment(string username)
        {
            string? path = ConfigLoader.GetPathForUser(username);

            if (string.IsNullOrEmpty(path) || !Directory.Exists(path))
            {
                await ShowMessage("Lỗi xác thực OneDrive",
                    $"Không tìm thấy thư mục làm việc hợp lệ cho tài khoản '{username}'.\nĐường dẫn yêu cầu: {path}");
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

        private void SetControlsEnabledState(bool enabled)
        {
            UserComboBox.IsEnabled = enabled;
            StartWorkButton.IsEnabled = enabled;
            ProgressOverlay.Visibility = enabled ? Visibility.Collapsed : Visibility.Visible;
            LoadingRing.IsActive = !enabled;
        }

        private string SanitizeFolderName(string folderName)
        {
            if (string.IsNullOrEmpty(folderName)) return string.Empty;
            char[] invalidChars = Path.GetInvalidFileNameChars();
            foreach (char c in invalidChars)
            {
                folderName = folderName.Replace(c, '-');
            }
            return folderName.Trim();
        }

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
                hWnd = Process.GetCurrentProcess().MainWindowHandle;
            }
            return hWnd;
        }
    }
}
