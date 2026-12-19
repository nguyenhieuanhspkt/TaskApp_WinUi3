using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using TaskApp_WinUI3.Helpers;
using TaskApp_WinUI3.Services;
using TaskApp_WinUI3.Messages;
using CommunityToolkit.Mvvm.Messaging;

namespace TaskApp_WinUI3.Views
{
    public sealed partial class LoginPage : Page
    {
        private string? _resolvedLocalPath;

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

                _resolvedLocalPath = null;
                if (!await ValidateUserEnvironment(selectedUser)) return;

                var (admin, user) = SettingsService.LoadSettings();
                string? resolvedEmail = ConfigLoader.GetEmailForUser(selectedUser);
                string? resolvedLocalPath = !string.IsNullOrEmpty(_resolvedLocalPath)
                    ? _resolvedLocalPath
                    : ConfigLoader.GetPathForUser(selectedUser);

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

        // Phương thức kiểm tra thư mục riêng biệt (có tự động dò OneDrive & cho chọn thủ công)
        private async Task<bool> ValidateUserEnvironment(string username)
        {
            // 1. Kiểm tra đường dẫn từ config.json / Tauri sync theo user
            string? path = ConfigLoader.GetPathForUser(username);
            if (!string.IsNullOrEmpty(path) && Directory.Exists(path))
            {
                _resolvedLocalPath = path;
                return true;
            }

            // 2. Fallback: Kiểm tra đường dẫn đã lưu trước đó trong SettingsService
            var (admin, user) = SettingsService.LoadSettings();
            if (!string.IsNullOrEmpty(user.LocalRootPath) && Directory.Exists(user.LocalRootPath))
            {
                _resolvedLocalPath = user.LocalRootPath;
                return true;
            }

            // 3. Fallback: Kiểm tra RootFolder trong app_config.json của TaskApp_Tauri (dù khác SelectedUser)
            var tauriApp = TauriCryptoHelper.TryLoadTauriAppConfig();
            if (tauriApp != null && !string.IsNullOrWhiteSpace(tauriApp.RootFolder) && Directory.Exists(tauriApp.RootFolder))
            {
                _resolvedLocalPath = tauriApp.RootFolder.Trim();
                return true;
            }

            // 4. Fallback: Tự động dò tìm thư mục OneDrive trên máy
            string? detected = AutoDetectOneDriveRoot();
            if (!string.IsNullOrEmpty(detected) && Directory.Exists(detected))
            {
                _resolvedLocalPath = detected;
                return true;
            }

            // 5. Hỏi người dùng chọn thư mục thủ công qua FolderPicker
            var dialog = new ContentDialog
            {
                Title = "Chưa tìm thấy thư mục OneDrive",
                Content = $"Không tìm thấy thư mục làm việc tự động cho tài khoản '{username}'.\n" +
                          (string.IsNullOrEmpty(path) ? string.Empty : $"Đường dẫn cấu hình: {path}\n") +
                          "Vui lòng chọn thư mục gốc (VD: Tổ Thẩm định) trên OneDrive của máy này.",
                PrimaryButtonText = "Chọn thư mục...",
                CloseButtonText = "Hủy",
                DefaultButton = ContentDialogButton.Primary,
                XamlRoot = this.XamlRoot
            };

            if (await dialog.ShowAsync() == ContentDialogResult.Primary)
            {
                string? pickedPath = await PickOneDriveFolderAsync();
                if (!string.IsNullOrEmpty(pickedPath) && Directory.Exists(pickedPath))
                {
                    _resolvedLocalPath = pickedPath;
                    return true;
                }
            }

            return false;
        }

        private static string? AutoDetectOneDriveRoot()
        {
            var oneDriveRoots = new List<string>();

            void AddCandidate(string? dir)
            {
                if (!string.IsNullOrWhiteSpace(dir) && Directory.Exists(dir) &&
                    !oneDriveRoots.Contains(dir, StringComparer.OrdinalIgnoreCase))
                {
                    oneDriveRoots.Add(dir);
                }
            }

            // Kiểm tra biến môi trường Windows và thư mục người dùng
            AddCandidate(Environment.GetEnvironmentVariable("OneDriveCommercial"));
            AddCandidate(Environment.GetEnvironmentVariable("OneDrive"));
            AddCandidate(Environment.GetEnvironmentVariable("OneDriveConsumer"));

            string userProfile = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
            if (!string.IsNullOrEmpty(userProfile))
            {
                AddCandidate(Path.Combine(userProfile, "OneDrive - EVN"));
                AddCandidate(Path.Combine(userProfile, "OneDrive"));
            }

            // Quét các ổ đĩa cố định (C:, D:, E:, ...)
            try
            {
                foreach (var drive in DriveInfo.GetDrives())
                {
                    if (!drive.IsReady || drive.DriveType != DriveType.Fixed) continue;
                    string root = drive.RootDirectory.FullName;

                    AddCandidate(Path.Combine(root, "OneDrive - EVN"));
                    AddCandidate(Path.Combine(root, "OneDrive"));

                    try
                    {
                        foreach (string subDir in Directory.GetDirectories(root, "onedrive*"))
                        {
                            AddCandidate(Path.Combine(subDir, "OneDrive - EVN"));
                            AddCandidate(subDir);
                        }
                    }
                    catch { }
                }
            }
            catch { }

            string[] preferredSubFolders =
            {
                "Tổ Thẩm định",
                "Tệp của Nguyễn Anh Hiếu - Tổ Thẩm định",
                "Nguyễn Anh Hiếu's files - Tổ Thẩm định"
            };

            foreach (string odRoot in oneDriveRoots)
            {
                foreach (string sub in preferredSubFolders)
                {
                    string candidate = Path.Combine(odRoot, sub);
                    if (Directory.Exists(candidate))
                        return candidate;
                }

                // Tìm thư mục con có chứa "Tổ Thẩm định" hoặc có cấu trúc "Năm 20xx"
                try
                {
                    foreach (string dir in Directory.GetDirectories(odRoot))
                    {
                        string name = Path.GetFileName(dir);
                        if (name.Contains("Tổ Thẩm định", StringComparison.OrdinalIgnoreCase))
                            return dir;

                        if (Directory.GetDirectories(dir, "Năm 20*").Any())
                            return dir;
                    }
                }
                catch { }
            }

            return null;
        }

        private async Task<string?> PickOneDriveFolderAsync()
        {
            try
            {
                var folderPicker = new Windows.Storage.Pickers.FolderPicker();
                folderPicker.FileTypeFilter.Add("*");

                IntPtr hWnd = GetWindowHandle();
                WinRT.Interop.InitializeWithWindow.Initialize(folderPicker, hWnd);

                var folder = await folderPicker.PickSingleFolderAsync();
                return folder?.Path;
            }
            catch (Exception ex)
            {
                await ShowMessage("Lỗi chọn thư mục", $"Không thể mở hộp thoại chọn thư mục: {ex.Message}");
                return null;
            }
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
