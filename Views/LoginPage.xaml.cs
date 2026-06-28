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

                SettingsService.SaveSettings(admin, user);
                ConfigLoader.CurrentUser = selectedUser;
                Debug.WriteLine($"[INFO] Đăng nhập thành công với user: {ConfigLoader.CurrentUser}");

                string tenantId = ConfigLoader.TenantId;
                string clientId = ConfigLoader.ClientId;

                bool hasClientConfig = !string.IsNullOrEmpty(clientId);
                bool hasFolderConfig = !string.IsNullOrEmpty(admin.FolderUrl) ||
                    (!string.IsNullOrEmpty(admin.DriveId) && !string.IsNullOrEmpty(admin.RootFolderId));

                if (hasClientConfig)
                {
                    SetControlsEnabledState(false);
                    ProgressText.Text = "Đang kết nối OneDrive Cloud...";

                    try
                    {
                        IntPtr hWnd = GetWindowHandle();
                        var graphService = new GraphApiService();

                        string accessToken = await graphService.GetAccessTokenAsync(tenantId, clientId, hWnd);

                        // Nếu user hiện tại là admin, lưu token vào admin cache (dùng proxy tạo folder)
                        if (IsCurrentUserAdmin(selectedUser))
                        {
                            var (adminSettings, _) = SettingsService.LoadSettings();
                            if (!string.IsNullOrEmpty(adminSettings.TenantId) && !string.IsNullOrEmpty(adminSettings.ClientId))
                            {
                                DateTime expiry = DateTime.Now.AddHours(1);
                                SettingsService.SaveAdminTokenCache(accessToken, expiry);
                                Debug.WriteLine($"[LoginPage] Đã lưu Admin Token Cache cho {selectedUser}");
                            }
                        }

                        if (hasFolderConfig && !string.IsNullOrEmpty(admin.FolderUrl) &&
                            (string.IsNullOrEmpty(admin.DriveId) || string.IsNullOrEmpty(admin.RootFolderId)))
                        {
                            ProgressText.Text = "Đang phân giải đường dẫn OneDrive...";
                            var resolved = await graphService.ResolveSharingUrlAsync(accessToken, admin.FolderUrl);
                            admin.DriveId = resolved.driveId;
                            admin.RootFolderId = resolved.rootFolderId;
                            SettingsService.SaveSettings(admin, user);
                        }

                        if (hasFolderConfig)
                        {
                            ProgressText.Text = "Đang quét và đồng bộ danh sách hồ sơ...";
                            var topFolders = await graphService.GetChildFoldersAsync(accessToken, admin.DriveId, admin.RootFolderId);
                            var folderPaths = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

                            foreach (var folder in topFolders)
                            {
                                if (folder.Name.Trim().StartsWith("năm ", StringComparison.OrdinalIgnoreCase))
                                {
                                    try
                                    {
                                        var subFolders = await graphService.GetChildFoldersAsync(accessToken, admin.DriveId, folder.Id);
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
                    }
                    catch (Exception ex)
                    {
                        Debug.WriteLine($"[LoginPage] Không thể đồng bộ OneDrive Cloud: {ex.Message}.");
                        await ShowMessage("Lỗi kết nối", $"Không thể kết nối OneDrive Cloud.\n{ex.Message}");
                        return;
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

        private static bool IsCurrentUserAdmin(string username)
        {
            if (string.IsNullOrEmpty(username)) return false;

            // Hardcoded admin users
            var defaultAdmins = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
            {
                "hieuna_3", "vt4", "admin"
            };
            if (defaultAdmins.Contains(username)) return true;

            // Kiểm tra trong shared_folder_config.json
            try
            {
                string configPath = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "shared_folder_config.json");
                if (File.Exists(configPath))
                {
                    string json = File.ReadAllText(configPath);
                    using var doc = System.Text.Json.JsonDocument.Parse(json);
                    if (doc.RootElement.TryGetProperty("admin_users", out var adminListEl) &&
                        adminListEl.ValueKind == System.Text.Json.JsonValueKind.Array)
                    {
                        foreach (var item in adminListEl.EnumerateArray())
                        {
                            if (string.Equals(item.GetString(), username, StringComparison.OrdinalIgnoreCase))
                                return true;
                        }
                    }
                }
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"[LoginPage] Lỗi đọc admin_users config: {ex.Message}");
            }

            return false;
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
