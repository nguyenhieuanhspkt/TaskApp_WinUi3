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
                {
                    user.LocalRootPath = resolvedLocalPath;
                    // Auto-derive PrivateRootPath từ UserPrivatePaths
                    string? privateSuffix = ConfigLoader.GetPrivatePathForUser(selectedUser);
                    if (!string.IsNullOrEmpty(privateSuffix))
                    {
                        string? parentDir = Path.GetDirectoryName(resolvedLocalPath);
                        if (!string.IsNullOrEmpty(parentDir))
                        {
                            string derivedPath = System.IO.Path.Combine(parentDir, privateSuffix);
                            if (Directory.Exists(derivedPath))
                                user.PrivateRootPath = derivedPath;
                        }
                    }
                }

                SettingsService.SaveSettings(admin, user);
                ConfigLoader.CurrentUser = selectedUser;
                Debug.WriteLine($"[INFO] Đăng nhập thành công với user: {ConfigLoader.CurrentUser}");

                // App hoạt động local — OneDrive tự đồng bộ, không cần Graph API

                // Quét local folders để xây dựng mapping path
                try
                {
                    var localFolders = ScanLocalFolders(user.LocalRootPath);
                    SettingsService.SaveScannedFolders(localFolders);
                    WeakReferenceMessenger.Default.Send(new FoldersUpdatedMessage(localFolders));
                }
                catch (Exception ex)
                {
                    Debug.WriteLine($"[LoginPage] Lỗi quét folder local: {ex.Message}");
                }

                bool navSuccess = this.Frame?.Navigate(typeof(TaskListPage)) ?? false;
                if (navSuccess)
                {
                    MainWindow.SetHalfScreen();
                }
                else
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
                "hoangbh", "vt4"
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

        private static Dictionary<string, string> ScanLocalFolders(string? localRoot)
        {
            var result = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            if (string.IsNullOrEmpty(localRoot) || !Directory.Exists(localRoot)) return result;

            try
            {
                foreach (string yearDir in Directory.GetDirectories(localRoot))
                {
                    string yearName = Path.GetFileName(yearDir);
                    if (!yearName.StartsWith("Năm ", StringComparison.OrdinalIgnoreCase))
                        continue;
                    foreach (string folderDir in Directory.GetDirectories(yearDir))
                    {
                        string folderName = Path.GetFileName(folderDir);
                        if (!result.ContainsKey(folderName))
                            result[folderName] = folderDir;
                    }
                }
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"[LoginPage] Lỗi quét local folders: {ex.Message}");
            }

            return result;
        }
    }
}
