using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Navigation;
using System;
using System.Collections.Generic;
using System.IO;
using System.Threading.Tasks;
using System.Diagnostics;
using System.Text.Json;
using System.Linq;
using System.Text;
using TaskApp_WinUI3.Services;
using TaskApp_WinUI3.Helpers;
using TaskApp_WinUI3.Messages;
using CommunityToolkit.Mvvm.Messaging;
using TaskApp_WinUI3.ViewModels;

namespace TaskApp_WinUI3.Views
{
    public sealed partial class SettingsPage : Page
    {
        private TaskListViewModel? _viewModel;

        public SettingsPage()
        {
            this.InitializeComponent();
        }

        protected override void OnNavigatedTo(NavigationEventArgs e)
        {
            base.OnNavigatedTo(e);

            if (e.Parameter is TaskListViewModel vm)
                _viewModel = vm;

            LoadSavedSettings();
            LoadEwsSettings();

            if (!IsCurrentUserAdmin(ConfigLoader.CurrentUser))
            {
                NavView.MenuItems.Remove(AdminTab);
                NavView.SelectedItem = UserTab;
            }
            else if (e.Parameter is string tab && tab == "user")
            {
                NavView.SelectedItem = UserTab;
            }
        }

        private void LoadEwsSettings()
        {
            EwsEmailTextBox.Text = string.IsNullOrEmpty(ConfigLoader.EwsEmail)
                ? $"{ConfigLoader.CurrentUser}@vinhtan4tpp.evn.vn"
                : ConfigLoader.EwsEmail;
            EwsPasswordBox.Password = ConfigLoader.EwsPass;
            EwsUrlTextBox.Text = ConfigLoader.EwsUrl;
            EwsManagerTextBox.Text = ConfigLoader.EwsManagerEmails;

            if (!string.IsNullOrEmpty(ConfigLoader.EwsFolder))
            {
                EwsFolderCombo.Items.Clear();
                EwsFolderCombo.Items.Add(new ComboBoxItem { Content = "📥 Inbox (Hộp thư đến)", IsSelected = ConfigLoader.EwsFolder.Equals("Inbox", StringComparison.OrdinalIgnoreCase) });
                EwsFolderCombo.Items.Add(new ComboBoxItem { Content = $"📁 {ConfigLoader.EwsFolder}", IsSelected = true });
                EwsFolderCombo.Visibility = Visibility.Visible;
            }
        }

        private async void OnTestEwsClick(object sender, RoutedEventArgs e)
        {
            string email = EwsEmailTextBox.Text.Trim();
            string pass = EwsPasswordBox.Password.Trim();
            string url = EwsUrlTextBox.Text.Trim();

            if (string.IsNullOrEmpty(email) || string.IsNullOrEmpty(pass) || string.IsNullOrEmpty(url))
            {
                EwsStatusText.Text = "⚠️ Vui lòng nhập đủ Email, Mật khẩu và EWS URL trước khi kiểm tra.";
                EwsStatusText.Visibility = Visibility.Visible;
                return;
            }

            TestEwsButton.IsEnabled = false;
            EwsTestRing.Visibility = Visibility.Visible;
            EwsTestRing.IsActive = true;
            EwsStatusText.Visibility = Visibility.Collapsed;

            var (success, msg) = await EmailAssignmentService.TestConnectionAsync(email, pass, url);

            EwsStatusText.Text = msg;
            EwsStatusText.Visibility = Visibility.Visible;
            EwsTestRing.IsActive = false;
            EwsTestRing.Visibility = Visibility.Collapsed;
            TestEwsButton.IsEnabled = true;

            if (success)
            {
                var folders = await EmailAssignmentService.GetSubfoldersAsync(email, pass, url);
                EwsFolderCombo.Items.Clear();
                EwsFolderCombo.Items.Add(new ComboBoxItem { Content = "📥 Inbox (Hộp thư đến)", IsSelected = true });
                foreach (var f in folders)
                    EwsFolderCombo.Items.Add(new ComboBoxItem { Content = $"📁 {f}" });
                EwsFolderCombo.Visibility = Visibility.Visible;
            }
        }

        private void SetDbStatusDot(bool configured)
        {
            DbStatusDot.Fill = configured
                ? new Microsoft.UI.Xaml.Media.SolidColorBrush(Microsoft.UI.Colors.LimeGreen)
                : new Microsoft.UI.Xaml.Media.SolidColorBrush(Microsoft.UI.Colors.Gray);
            DbStatusDot.Opacity = configured ? 1.0 : 0.4;
        }

        private bool IsMongoBackend => DbBackendCombo.SelectedItem is ComboBoxItem item && item.Tag?.ToString() == "mongo";

        private void OnDbBackendSelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (DbConnectionLabel == null) return; // XAML chưa load xong
            bool isMongo = IsMongoBackend;
            DbConnectionLabel.Text = isMongo
                ? "Connection String (MongoDB Atlas)"
                : "Connection String (Neon PostgreSQL)";
            DbPasswordBox.PlaceholderText = isMongo
                ? "mongodb+srv://user:pass@cluster.xxxxx.mongodb.net/taskapp"
                : "Host=...;Database=...;Username=...;Password=...;sslmode=require";

            // Lưu lựa chọn backend
            LeaderDbSelector.Save(isMongo ? LeaderDbSelector.MongoKey : LeaderDbSelector.NeonKey);

            // Load saved connection string for selected backend
            string? saved = isMongo
                ? CredentialHelper.GetMongoConnectionString()
                : CredentialHelper.GetNeonConnectionString();
            DbPasswordBox.Password = saved ?? "";
            SetDbStatusDot(!string.IsNullOrEmpty(saved));
        }

        private async void OnSaveDbConnectionClick(object sender, RoutedEventArgs e)
        {
            string connStr = DbPasswordBox.Password.Trim();
            if (string.IsNullOrEmpty(connStr))
            {
                DbStatusText.Text = "⚠️ Vui lòng nhập connection string trước khi lưu.";
                DbStatusText.Visibility = Visibility.Visible;
                return;
            }

            try
            {
                if (IsMongoBackend)
                {
                    CredentialHelper.SaveMongoConnectionString(connStr);
                    var mongoService = App.Services.GetService(typeof(MongoLeaderService)) as MongoLeaderService;
                    if (mongoService != null)
                    {
                        bool ok = await mongoService.ReinitializeAsync();
                        SetDbStatusDot(ok);
                        DbStatusText.Text = ok
                            ? "✅ Đã lưu và kết nối MongoDB thành công!"
                            : $"✅ Đã lưu nhưng kết nối thất bại: {mongoService.LastError}";
                    }
                    else
                    {
                        SetDbStatusDot(true);
                        DbStatusText.Text = "✅ Đã lưu MongoDB connection string vào Credential Manager.";
                    }
                }
                else
                {
                    CredentialHelper.SaveNeonConnectionString(connStr);
                    var dbService = App.Services.GetService(typeof(IDatabaseService)) as IDatabaseService;
                    if (dbService != null)
                    {
                        bool ok = await dbService.ReinitializeAsync();
                        SetDbStatusDot(ok);
                        DbStatusText.Text = ok
                            ? "✅ Đã lưu và kết nối Neon thành công!"
                            : $"✅ Đã lưu nhưng kết nối thất bại: {dbService.LastError}";
                    }
                    else
                    {
                        SetDbStatusDot(true);
                        DbStatusText.Text = "✅ Đã lưu Neon connection string vào Credential Manager.";
                    }
                }
                DbStatusText.Visibility = Visibility.Visible;
            }
            catch (Exception ex)
            {
                DbStatusText.Text = $"❌ Lỗi lưu credential: {ex.Message}";
                DbStatusText.Visibility = Visibility.Visible;
            }
        }

        private async void OnTestDbConnectionClick(object sender, RoutedEventArgs e)
        {
            string connStr = DbPasswordBox.Password.Trim();
            if (string.IsNullOrEmpty(connStr))
            {
                DbStatusText.Text = "⚠️ Vui lòng nhập connection string trước khi kiểm tra.";
                DbStatusText.Visibility = Visibility.Visible;
                return;
            }

            TestDbConnectionButton.IsEnabled = false;
            DbTestRing.Visibility = Visibility.Visible;
            DbTestRing.IsActive = true;
            DbStatusText.Visibility = Visibility.Collapsed;

            try
            {
                if (IsMongoBackend)
                {
                    CredentialHelper.SaveMongoConnectionString(connStr);
                    var mongoService = App.Services.GetService(typeof(MongoLeaderService)) as MongoLeaderService;
                    if (mongoService == null)
                    {
                        DbStatusText.Text = "❌ Lỗi: MongoLeaderService không khả dụng.";
                    }
                    else
                    {
                        bool ok = await mongoService.ReinitializeAsync();
                        SetDbStatusDot(ok);
                        DbStatusText.Text = ok
                            ? "✅ Kết nối MongoDB thành công! Bấm 'Lưu vào Credential Manager' để ghi nhớ."
                            : $"❌ Kết nối thất bại. {mongoService.LastError}";
                    }
                }
                else
                {
                    CredentialHelper.SaveNeonConnectionString(connStr);
                    var dbService = App.Services.GetService(typeof(IDatabaseService)) as IDatabaseService;
                    if (dbService == null)
                    {
                        DbStatusText.Text = "❌ Lỗi: DatabaseService không khả dụng.";
                    }
                    else
                    {
                        bool ok = await dbService.ReinitializeAsync();
                        SetDbStatusDot(ok);
                        DbStatusText.Text = ok
                            ? "✅ Kết nối Neon thành công! Bấm 'Lưu vào Credential Manager' để ghi nhớ."
                            : $"❌ Kết nối thất bại. {dbService.LastError}";
                    }
                }
            }
            catch (Exception ex)
            {
                DbStatusText.Text = $"❌ Lỗi kết nối: {ex.Message}";
            }

            DbStatusText.Visibility = Visibility.Visible;
            DbTestRing.IsActive = false;
            DbTestRing.Visibility = Visibility.Collapsed;
            TestDbConnectionButton.IsEnabled = true;
        }

        private async void OnClearDbConnectionClick(object sender, RoutedEventArgs e)
        {
            try
            {
                if (IsMongoBackend)
                {
                    CredentialHelper.DeleteMongoConnectionString();
                }
                else
                {
                    CredentialHelper.DeleteNeonConnectionString();
                }
                SetDbStatusDot(false);
                DbPasswordBox.Password = "";
                DbStatusText.Text = "🗑️ Đã xóa connection string khỏi Credential Manager.";
                DbStatusText.Visibility = Visibility.Visible;
            }
            catch (Exception ex)
            {
                DbStatusText.Text = $"❌ Lỗi xóa credential: {ex.Message}";
                DbStatusText.Visibility = Visibility.Visible;
            }
        }

        private void SaveEwsSettings()
        {
            ConfigLoader.EwsUrl = EwsUrlTextBox.Text.Trim();
            ConfigLoader.EwsManagerEmails = EwsManagerTextBox.Text.Trim();
            ConfigLoader.EwsEmail = EwsEmailTextBox.Text.Trim();
            ConfigLoader.EwsPass = EwsPasswordBox.Password.Trim();

            if (EwsFolderCombo.Visibility == Visibility.Visible && EwsFolderCombo.SelectedIndex > 0)
            {
                string selected = (EwsFolderCombo.SelectedItem as ComboBoxItem)?.Content?.ToString() ?? "";
                if (selected.StartsWith("📁 "))
                    selected = selected[2..];
                ConfigLoader.EwsFolder = selected.Trim();
            }
            else
            {
                ConfigLoader.EwsFolder = "";
            }

            ConfigLoader.SaveConfig();
        }

        private void LoadSavedSettings()
        {
            try
            {
                var (admin, user) = SettingsService.LoadSettings();

                // Load DB connection string từ Credential Manager
                try
                {
                    string? neonCs = CredentialHelper.GetNeonConnectionString();
                    string? mongoCs = CredentialHelper.GetMongoConnectionString();

                    if (!string.IsNullOrEmpty(neonCs))
                    {
                        DbBackendCombo.SelectedIndex = 0; // Neon
                        DbPasswordBox.Password = neonCs;
                        SetDbStatusDot(true);
                    }
                    else if (!string.IsNullOrEmpty(mongoCs))
                    {
                        DbBackendCombo.SelectedIndex = 1; // MongoDB
                        DbPasswordBox.Password = mongoCs;
                        SetDbStatusDot(true);
                    }
                    else
                    {
                        DbBackendCombo.SelectedIndex = 0;
                        SetDbStatusDot(false);
                    }
                }
                catch
                {
                    SetDbStatusDot(false);
                }

                string envTenantId = Environment.GetEnvironmentVariable("TENANT_ID") ?? string.Empty;
                TenantIdTextBox.Text = !string.IsNullOrEmpty(envTenantId) ? envTenantId : admin.TenantId;

                string envClientId = Environment.GetEnvironmentVariable("CLIENT_ID") ?? string.Empty;
                ClientIdTextBox.Text = !string.IsNullOrEmpty(envClientId) ? envClientId : admin.ClientId;

                FolderUrlTextBox.Text = admin.FolderUrl;
                PrivateFolderUrlTextBox.Text = ConfigLoader.PrivateFolderUrl;
                SiteIdTextBox.Text = admin.SiteId;
                ListIdTextBox.Text = admin.ListId;
                ListNameTextBox.Text = string.IsNullOrEmpty(admin.ListName) ? "TaskApp_Database" : admin.ListName;

                AnchorIpTextBox.Text = ConfigLoader.AnchorIp;
                ApiPortTextBox.Text = ConfigLoader.ApiPort.ToString();

                UserEmailTextBox.Text = user.UserEmail;
                LocalPathTextBox.Text = user.LocalRootPath;
                PrivatePathTextBox.Text = user.PrivateRootPath;
                UserPrivateFolderUrlTextBox.Text = ConfigLoader.PrivateFolderUrl;
                DuToanDeadlineBox.Value = user.DefaultDeadlineDuToan;
                KhacDeadlineBox.Value = user.DefaultDeadlineKhac;
                EmailPrivateCheckBox.IsChecked = user.EmailTaskIsPrivate;
                DefaultPrivateCheckBox.IsChecked = user.DefaultTaskIsPrivate;
                UpdateAdminUI();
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
                    DiagnosticsPanel.Visibility = Visibility.Collapsed;
                }
                else if (tag == "user")
                {
                    AdminPanel.Visibility = Visibility.Collapsed;
                    UserPanel.Visibility = Visibility.Visible;
                    DiagnosticsPanel.Visibility = Visibility.Collapsed;
                }
                else if (tag == "diagnostics")
                {
                    AdminPanel.Visibility = Visibility.Collapsed;
                    UserPanel.Visibility = Visibility.Collapsed;
                    DiagnosticsPanel.Visibility = Visibility.Visible;
                    LoadDiagnosticsData();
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

        private async void OnTestResolvePrivateUrlClick(object sender, RoutedEventArgs e)
        {
            TestResolvePrivateUrlBtn.IsEnabled = false;
            TestResolvePrivateUrlRing.IsActive = true;
            TestResolvePrivateUrlRing.Visibility = Visibility.Visible;
            TestResolvePrivateUrlResult.Visibility = Visibility.Collapsed;

            try
            {
                string? userName = ConfigLoader.CurrentUser;
                string? privateName = ConfigLoader.GetPrivateNameForUser(userName);

                var sb = new StringBuilder();
                sb.AppendLine($"User hiện tại: {userName}");
                sb.AppendLine($"PrivateName: {privateName ?? "(null)"}");

                if (string.IsNullOrEmpty(privateName))
                {
                    // Thử tất cả user
                    sb.AppendLine();
                    sb.AppendLine("Không tìm thấy PrivateName cho user hiện tại.");
                    sb.AppendLine("Thử từng user có trong cấu hình:");

                    var graphApi = new GraphApiService();
                    foreach (string user in ConfigLoader.GetAllUsernames())
                    {
                        string? pn = ConfigLoader.GetPrivateNameForUser(user);
                        if (string.IsNullOrEmpty(pn)) continue;

                        sb.AppendLine();
                        sb.AppendLine($"  User: {user} → PrivateName: \"{pn}\"");
                        try
                        {
                            string? url = await graphApi.ResolvePrivateFolderUrlFromSharedAsync(pn);
                            if (!string.IsNullOrEmpty(url))
                                sb.AppendLine($"  ✅ Tìm thấy: {url}");
                            else
                                sb.AppendLine($"  ❌ Không tìm thấy folder \"{pn}\" của Hoàng");
                        }
                        catch (Exception ex)
                        {
                            sb.AppendLine($"  ❌ Lỗi API: {ex.Message}");
                        }
                    }
                }
                else
                {
                    sb.AppendLine();
                    sb.AppendLine($"Đang tìm folder \"{privateName}\" của Hoàng từ insights/shared...");

                    var graphApi = new GraphApiService();
                    string? url = await graphApi.ResolvePrivateFolderUrlFromSharedAsync(privateName);

                    if (!string.IsNullOrEmpty(url))
                    {
                        sb.AppendLine($"✅ THÀNH CÔNG!");
                        sb.AppendLine($"URL: {url}");
                        sb.AppendLine();
                        sb.AppendLine("Gợi ý: Nếu URL này đúng, copy vào ô PrivateFolderUrl ở tab Admin.");
                    }
                    else
                    {
                        sb.AppendLine($"❌ KHÔNG TÌM THẤY folder \"{privateName}\" của Hoàng.");
                        sb.AppendLine();
                        sb.AppendLine("Nguyên nhân có thể:");
                        sb.AppendLine("  1. Folder chưa được share với bạn");
                        sb.AppendLine("  2. Bạn chưa đăng nhập tài khoản OneDrive tương ứng");
                        sb.AppendLine("  3. Tên folder trên OneDrive khác với UserPrivateNames");
                    }
                }

                TestResolvePrivateUrlResult.Text = sb.ToString();
            }
            catch (Exception ex)
            {
                TestResolvePrivateUrlResult.Text = $"LỖI: {ex.Message}\n{ex}";
            }

            TestResolvePrivateUrlResult.Visibility = Visibility.Visible;
            TestResolvePrivateUrlBtn.IsEnabled = true;
            TestResolvePrivateUrlRing.IsActive = false;
            TestResolvePrivateUrlRing.Visibility = Visibility.Collapsed;
        }

        private async void OnAutoResolvePrivateUrlClick(object sender, RoutedEventArgs e)
        {
            AutoResolvePrivateUrlBtn.IsEnabled = false;
            AutoResolvePrivateUrlBtn.Content = new ProgressRing
            {
                IsActive = true,
                Width = 16,
                Height = 16
            };

            try
            {
                string? targetName = ConfigLoader.GetPrivatePathForUser(ConfigLoader.CurrentUser);
                if (string.IsNullOrEmpty(targetName))
                {
                    // Fallback: lấy giá trị của user đầu tiên
                    targetName = ConfigLoader.GetAllUsernames()
                        .Select(u => ConfigLoader.GetPrivatePathForUser(u))
                        .FirstOrDefault(p => !string.IsNullOrEmpty(p));
                }

                if (string.IsNullOrEmpty(targetName))
                {
                    await ShowMessageDialog("Không tìm thấy cấu hình",
                        "Không có tên folder mục tiêu nào trong cấu hình. Vui lòng kiểm tra UserPrivatePaths trong config.json.");
                    return;
                }

                var graphApi = new GraphApiService();
                string? url = await graphApi.ResolvePrivateFolderUrlFromSharedAsync(targetName);

                if (!string.IsNullOrEmpty(url))
                {
                    PrivateFolderUrlTextBox.Text = url;
                    ConfigLoader.SetPrivateFolderUrl(url);
                    SavePrivateConfigOnly();

                    await ShowMessageDialog("Thành công",
                        $"Đã tìm thấy URL cho folder \"{targetName}\" và tự động lưu.");
                }
                else
                {
                    await ShowMessageDialog("Không tìm thấy",
                        $"Không tìm thấy folder \"{targetName}\" trong OneDrive shared với bạn.\n\n" +
                        "Kiểm tra:\n" +
                        "1. Folder đã được share với bạn chưa?\n" +
                        "2. Bạn đã đăng nhập tài khoản OneDrive tương ứng chưa?\n" +
                        "3. Hoặc nhập URL thủ công.");
                }
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"[SettingsPage] Lỗi auto-resolve: {ex.Message}");
                await ShowMessageDialog("Lỗi", $"Không thể truy vấn OneDrive: {ex.Message}");
            }
            finally
            {
                AutoResolvePrivateUrlBtn.IsEnabled = true;
                AutoResolvePrivateUrlBtn.Content = new FontIcon { Glyph = "\uE72C", FontSize = 14 };
            }
        }

        private async void OnUserAutoResolvePrivateUrlClick(object sender, RoutedEventArgs e)
        {
            UserAutoResolvePrivateBtn.IsEnabled = false;
            UserAutoResolvePrivateBtn.Content = new ProgressRing
            {
                IsActive = true,
                Width = 16,
                Height = 16
            };

            try
            {
                string? privateName = ConfigLoader.GetPrivateNameForUser(ConfigLoader.CurrentUser);
                if (string.IsNullOrEmpty(privateName))
                {
                    await ShowMessageDialog("Không tìm thấy cấu hình",
                        "Không có tên thư mục riêng nào trong cấu hình. Vui lòng kiểm tra UserPrivatePaths trong config.json.");
                    return;
                }

                var graphApi = new GraphApiService();
                string? url = await graphApi.ResolvePrivateFolderUrlFromSharedAsync(privateName);

                if (!string.IsNullOrEmpty(url))
                {
                    UserPrivateFolderUrlTextBox.Text = url;
                    ConfigLoader.SetPrivateFolderUrl(url);
                    ConfigLoader.SaveConfig();

                    await ShowMessageDialog("Thành công",
                        $"Đã tìm thấy URL cho folder \"{privateName}\" và tự động lưu.");
                }
                else
                {
                    await ShowMessageDialog("Không tìm thấy",
                        $"Không tìm thấy folder \"{privateName}\" trong OneDrive shared với bạn.\n\n" +
                        "Kiểm tra:\n" +
                        "1. Folder đã được share với bạn chưa?\n" +
                        "2. Bạn đã đăng nhập tài khoản OneDrive tương ứng chưa?\n" +
                        "3. Hoặc nhập URL thủ công.");
                }
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"[SettingsPage] Lỗi user auto-resolve: {ex.Message}");
                await ShowMessageDialog("Lỗi", $"Không thể truy vấn OneDrive: {ex.Message}");
            }
            finally
            {
                UserAutoResolvePrivateBtn.IsEnabled = true;
                UserAutoResolvePrivateBtn.Content = new FontIcon { Glyph = "\uE72C", FontSize = 14 };
            }
        }

        /// <summary>
        /// Lưu riêng PrivateFolderUrl vào config.json (không save toàn bộ settings)
        /// </summary>
        private void SavePrivateConfigOnly()
        {
            ConfigLoader.SaveConfig();
        }

        private async void OnSaveClick(object sender, RoutedEventArgs e)
        {
            var (oldAdmin, oldUser) = SettingsService.LoadSettings();
            string oldLocalRoot = oldUser.LocalRootPath;

            string inputTenantId = TenantIdTextBox.Text.Trim();
            string inputClientId = ClientIdTextBox.Text.Trim();
            string inputFolderUrl = FolderUrlTextBox.Text.Trim();
            string inputPrivateFolderUrl = PrivateFolderUrlTextBox.Text.Trim();
            string inputSiteId = SiteIdTextBox.Text.Trim();
            string inputListId = ListIdTextBox.Text.Trim();
            string inputListName = ListNameTextBox.Text.Trim();

            string inputUserEmail = UserEmailTextBox.Text.Trim();
            string inputLocalRootPath = LocalPathTextBox.Text.Trim();
            string inputPrivatePath = PrivatePathTextBox.Text.Trim();

            string envTenantId = Environment.GetEnvironmentVariable("TENANT_ID") ?? string.Empty;
            string tenantId = string.IsNullOrEmpty(inputTenantId)
                ? (!string.IsNullOrEmpty(envTenantId) ? envTenantId : (!string.IsNullOrEmpty(oldAdmin.TenantId) ? oldAdmin.TenantId : SettingsService.DefaultTenantId))
                : inputTenantId;

            string envClientId = Environment.GetEnvironmentVariable("CLIENT_ID") ?? string.Empty;
            string clientId = string.IsNullOrEmpty(inputClientId)
                ? (!string.IsNullOrEmpty(envClientId) ? envClientId : (!string.IsNullOrEmpty(oldAdmin.ClientId) ? oldAdmin.ClientId : SettingsService.DefaultClientId))
                : inputClientId;

            string folderUrl = string.IsNullOrEmpty(inputFolderUrl) ? oldAdmin.FolderUrl : inputFolderUrl;
            string siteId = string.IsNullOrEmpty(inputSiteId) ? oldAdmin.SiteId : inputSiteId;
            string listId = string.IsNullOrEmpty(inputListId) ? oldAdmin.ListId : inputListId;
            string listName = string.IsNullOrEmpty(inputListName) ? (string.IsNullOrEmpty(oldAdmin.ListName) ? "TaskApp_Database" : oldAdmin.ListName) : inputListName;

            string userEmail = string.IsNullOrEmpty(inputUserEmail) ? oldUser.UserEmail : inputUserEmail;
            string localRootPath = string.IsNullOrEmpty(inputLocalRootPath) ? oldUser.LocalRootPath : inputLocalRootPath;

            bool hasAdminConfig = !string.IsNullOrEmpty(tenantId) && !string.IsNullOrEmpty(clientId);
            bool hasUserConfig = !string.IsNullOrEmpty(userEmail) && !string.IsNullOrEmpty(localRootPath);

            if (!hasAdminConfig && !hasUserConfig)
            {
                await ShowMessageDialog("Thông báo", "Vui lòng nhập cấu hình Admin hoặc User để thực hiện lưu.");
                return;
            }

            SetControlsEnabledState(false);
            ProgressText.Text = "Đang lưu cấu hình...";

            try
            {
                var admin = new AdminSettings
                {
                    TenantId = tenantId,
                    ClientId = clientId,
                    DriveId = "",
                    RootFolderId = "",
                    FolderUrl = folderUrl,
                    SiteId = siteId,
                    ListId = listId,
                    ListName = listName
                };

                var user = new UserSettings
                {
                    UserEmail = userEmail,
                    LocalRootPath = localRootPath,
                    PrivateRootPath = inputPrivatePath,
                    DefaultDeadlineDuToan = (int)(DuToanDeadlineBox.Value),
                    DefaultDeadlineKhac = (int)(KhacDeadlineBox.Value),
                    EmailTaskIsPrivate = EmailPrivateCheckBox.IsChecked == true,
                    DefaultTaskIsPrivate = DefaultPrivateCheckBox.IsChecked == true
                };

                SettingsService.SaveSettings(admin, user);

                // Save PrivateFolderUrl to config.json
                string userPrivateFolderUrl = UserPrivateFolderUrlTextBox.Text.Trim();
                string effectivePrivateFolderUrl = string.IsNullOrEmpty(userPrivateFolderUrl) ? inputPrivateFolderUrl : userPrivateFolderUrl;
                ConfigLoader.SetPrivateFolderUrl(effectivePrivateFolderUrl);
                ConfigLoader.AnchorIp = AnchorIpTextBox.Text.Trim();
                if (int.TryParse(ApiPortTextBox.Text.Trim(), out int apiPort) && apiPort > 0)
                    ConfigLoader.ApiPort = apiPort;
                ConfigLoader.SaveConfig();
                ConfigLoader.ReloadConfig();

                var folderPaths = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                if (!string.IsNullOrEmpty(localRootPath) && Directory.Exists(localRootPath))
                {
                    foreach (string yearDir in Directory.GetDirectories(localRootPath))
                    {
                        string yearName = Path.GetFileName(yearDir);
                        if (!yearName.StartsWith("Năm ", StringComparison.OrdinalIgnoreCase))
                            continue;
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

                SaveEwsSettings();

                NavigateBack();
            }
            catch (Exception ex)
            {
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
            AnchorIpTextBox.IsEnabled = enabled;
            ApiPortTextBox.IsEnabled = enabled;
            FolderUrlTextBox.IsEnabled = enabled;
            PrivateFolderUrlTextBox.IsEnabled = enabled;
            SiteIdTextBox.IsEnabled = enabled;
            ListIdTextBox.IsEnabled = enabled;
            ListNameTextBox.IsEnabled = enabled;
            UserEmailTextBox.IsEnabled = enabled;
            LocalPathTextBox.IsEnabled = enabled;
            PrivatePathTextBox.IsEnabled = enabled;
            UserPrivateFolderUrlTextBox.IsEnabled = enabled;
            UserAutoResolvePrivateBtn.IsEnabled = enabled;
            BrowseFolderButton.IsEnabled = enabled;
            BrowsePrivateFolderButton.IsEnabled = enabled;
            EwsEmailTextBox.IsEnabled = enabled;
            EwsPasswordBox.IsEnabled = enabled;
            EwsUrlTextBox.IsEnabled = enabled;
            EwsManagerTextBox.IsEnabled = enabled;
            TestEwsButton.IsEnabled = enabled;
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

        // ─── Diagnostics Data Loading & Connection Health Checks ─────────────
        private void LoadDiagnosticsData()
        {
            try
            {
                var (admin, user) = SettingsService.LoadSettings();
                string? oneDriveRoot = ConfigLoader.GetPathForCurrentUser();
                int currentYear = DateTime.Now.Year;

                // 1. User Profile
                DiagUserTextBox.Text = ConfigLoader.CurrentUser;
                DiagEmailTextBox.Text = user.UserEmail;

                // 2. OneDrive Paths
                DiagOneDriveRootTextBox.Text = string.IsNullOrEmpty(oneDriveRoot) ? "Chưa nhận diện" : oneDriveRoot;
                DiagPrivateRootTextBox.Text = string.IsNullOrEmpty(user.PrivateRootPath) ? "Chưa cấu hình" : user.PrivateRootPath;

                // 3. Database Paths
                string localAppData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
                string dbPath = Path.Combine(localAppData, "TaskApp", $"tasks_{currentYear}.db");
                bool dbExists = File.Exists(dbPath);
                DiagDatabasePathTextBox.Text = dbExists
                    ? $"{dbPath} — Đã tồn tại (ngoài OneDrive, chỉ Host dùng)"
                    : $"{dbPath} — Chưa có file (chỉ Host tự động tạo)";

                // 4. API Port & Anchor IP
                DiagApiPortTextBox.Text = ConfigLoader.ApiPort.ToString();
                DiagAnchorIpTextBox.Text = ConfigLoader.AnchorIp;

                // 5. Check if OneDrive process is running
                bool oneDriveRunning = Process.GetProcessesByName("OneDrive").Any();
                DiagOneDriveStatusTextBox.Text = oneDriveRunning ? "Đang hoạt động (Running)" : "Đang đóng (Not running)";

                // 6a. DB Connection status
                string? neonCs = null, mongoCs = null;
                try { neonCs = CredentialHelper.GetNeonConnectionString(); } catch { }
                try { mongoCs = CredentialHelper.GetMongoConnectionString(); } catch { }
                bool useMongo = string.Equals(LeaderDbSelector.ActiveBackend, LeaderDbSelector.MongoKey, StringComparison.OrdinalIgnoreCase);
                string? activeStr = useMongo ? mongoCs : neonCs;
                DiagDbStatusTextBox.Text = !string.IsNullOrEmpty(activeStr)
                    ? $"✅ Đã cấu hình ({(useMongo ? "MongoDB" : "Neon")} — Credential Manager)"
                    : "❌ Chưa cấu hình (thiếu connection string)";

                // 6. Check local Flask Server (Port 9876 hoặc ApiPort)
                int checkPort = ConfigLoader.ApiPort > 0 ? ConfigLoader.ApiPort : 9876;
                bool flaskPortListening = IsPortListening(checkPort);
                DiagFlaskStatusTextBox.Text = flaskPortListening ? $"Đang chạy (Listening on port {checkPort})" : "Đang đóng (Offline)";

                // 7. Check current LAN Mode from ApiService or Registry
                string modeStatus = "Đang kiểm tra...";
                if (!flaskPortListening)
                {
                    modeStatus = "Standalone Mode (Ngoại tuyến - Không có API Host)";
                }
                else
                {
                    modeStatus = "Đang kết nối LAN API...";
                }
                DiagLanModeTextBox.Text = modeStatus;
                DiagLanServerUrlTextBox.Text = $"http://{GetLocalIpAddress()}:{checkPort}";

                // Bắt đầu kiểm tra bất đồng bộ trạng thái LAN
                _ = CheckLanServerDetailsAsync(checkPort);

                // Tải file log tương ứng
                LoadSelectedLog();
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"[SettingsPage] Lỗi tải chẩn đoán: {ex.Message}");
            }
        }

        private bool IsPortListening(int port)
        {
            try
            {
                var properties = System.Net.NetworkInformation.IPGlobalProperties.GetIPGlobalProperties();
                var listeners = properties.GetActiveTcpListeners();
                return listeners.Any(ep => ep.Port == port);
            }
            catch { return false; }
        }

        private async Task CheckLanServerDetailsAsync(int port)
        {
            try
            {
                using var client = new System.Net.Http.HttpClient { Timeout = TimeSpan.FromSeconds(2) };
                client.DefaultRequestHeaders.Add("X-User-Name", ConfigLoader.CurrentUser);
                string pingUrl = $"http://127.0.0.1:{port}/api/ping";
                var response = await client.GetAsync(pingUrl);
                if (response.IsSuccessStatusCode)
                {
                    string responseBody = await response.Content.ReadAsStringAsync();
                    using var doc = JsonDocument.Parse(responseBody);
                    string hostUser = doc.RootElement.TryGetProperty("host_user", out var prop) ? (prop.GetString() ?? string.Empty) : string.Empty;
                    
                    DispatcherQueue.TryEnqueue(() =>
                    {
                        if (hostUser.Equals(ConfigLoader.CurrentUser, StringComparison.OrdinalIgnoreCase))
                        {
                            DiagLanModeTextBox.Text = $"Host Mode (Máy này là máy chủ LAN)";
                        }
                        else
                        {
                            DiagLanModeTextBox.Text = $"Client Mode (Đang kết nối máy chủ: {hostUser})";
                        }
                        DiagFlaskStatusTextBox.Text = $"Đang chạy tốt (Phản hồi HTTP 200 từ /api/ping)";
                    });
                }
                else
                {
                    DispatcherQueue.TryEnqueue(() =>
                    {
                        DiagLanModeTextBox.Text = "Không xác định (Phản hồi lỗi API)";
                        DiagFlaskStatusTextBox.Text = $"Lỗi kết nối (HTTP {(int)response.StatusCode})";
                    });
                }
            }
            catch
            {
                DispatcherQueue.TryEnqueue(() =>
                {
                    bool listening = IsPortListening(port);
                    if (listening)
                    {
                        DiagLanModeTextBox.Text = "Tranh chấp cổng";
                        DiagFlaskStatusTextBox.Text = $"Cổng {port} bị chiếm dụng bởi tiến trình khác (không phải Flask API)";
                    }
                    else
                    {
                        DiagLanModeTextBox.Text = "Standalone Mode (Ngoại tuyến - Không có API Host)";
                        DiagFlaskStatusTextBox.Text = "Đang đóng (Offline)";
                    }
                });
            }
        }

        private string GetLocalIpAddress()
        {
            try
            {
                using var socket = new System.Net.Sockets.Socket(System.Net.Sockets.AddressFamily.InterNetwork, System.Net.Sockets.SocketType.Dgram, 0);
                socket.Connect("8.8.8.8", 1);
                var ep = socket.LocalEndPoint as System.Net.IPEndPoint;
                return ep?.Address.ToString() ?? "127.0.0.1";
            }
            catch
            {
                return "127.0.0.1";
            }
        }

        private void OnRefreshDiagClick(object sender, RoutedEventArgs e)
        {
            LoadDiagnosticsData();
        }

        // ─── Logs Viewer Actions & Helpers ───────────────────────────────────
        private string ReadLogFileSafely(string filePath)
        {
            if (!File.Exists(filePath))
                return $"[THÔNG BÁO] File nhật ký chưa được tạo tại: {filePath}";

            try
            {
                using var fs = new FileStream(filePath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
                using var sr = new StreamReader(fs, System.Text.Encoding.UTF8);
                string text = sr.ReadToEnd();
                
                // Nếu file quá dài, chỉ lấy 1000 dòng cuối để tránh lag UI
                var lines = text.Split(new[] { '\r', '\n' }, StringSplitOptions.None);
                if (lines.Length > 1000)
                {
                    return "[TRUNCATED - Chỉ hiển thị 1000 dòng cuối cùng]\n" + 
                           string.Join(Environment.NewLine, lines.Skip(lines.Length - 1000));
                }
                return text;
            }
            catch (Exception ex)
            {
                return $"[LỖI] Không thể đọc file nhật ký: {ex.Message}";
            }
        }

        private string GetSelectedLogPath()
        {
            string logFolder = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "TaskApp");
            if (LogSourceComboBox != null && LogSourceComboBox.SelectedIndex == 1)
            {
                return Path.Combine(logFolder, "flask_server.log");
            }
            return Path.Combine(logFolder, "lan_service.log");
        }

        private void LoadSelectedLog()
        {
            if (DiagLogsTextBox == null) return;
            string path = GetSelectedLogPath();
            DiagLogsTextBox.Text = ReadLogFileSafely(path);
            
            // Tự động scroll xuống cuối cùng của TextBox
            DiagLogsTextBox.Focus(FocusState.Programmatic);
            DiagLogsTextBox.SelectionStart = DiagLogsTextBox.Text.Length;
            DiagLogsTextBox.SelectionLength = 0;
        }

        private void OnLogSourceSelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            LoadSelectedLog();
        }

        private void OnClearLogFileClick(object sender, RoutedEventArgs e)
        {
            string filePath = GetSelectedLogPath();
            try
            {
                if (File.Exists(filePath))
                {
                    // Truncate file thay vì delete vì file có thể đang bị khóa ghi
                    using var fs = new FileStream(filePath, FileMode.Create, FileAccess.Write, FileShare.ReadWrite);
                    fs.SetLength(0);
                }
                LoadSelectedLog();
            }
            catch (Exception ex)
            {
                DiagLogsTextBox.Text = $"[LỖI] Không thể xóa nội dung log: {ex.Message}";
            }
        }

        private void OnRefreshLogClick(object sender, RoutedEventArgs e)
        {
            LoadSelectedLog();
        }

        private void UpdateAdminUI()
        {
            bool isAdmin = _viewModel?.IsAdmin ?? IsCurrentUserAdmin(ConfigLoader.CurrentUser);
            AdminStatusText.Text = $"Admin: {(isAdmin ? "Có" : "Không")}";
            ElevateButton.Visibility = isAdmin ? Visibility.Collapsed : Visibility.Visible;
            OrphanScanButton.IsEnabled = _viewModel != null;
        }

        private static bool IsCurrentUserAdmin(string username)
        {
            if (string.IsNullOrEmpty(username)) return false;

            var defaultAdmins = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "hoangbh", "vt4" };
            if (defaultAdmins.Contains(username)) return true;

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
                System.Diagnostics.Debug.WriteLine($"[SettingsPage] Lỗi đọc admin_users config: {ex.Message}");
            }

            return false;
        }

        private async void OnElevateAdminClick(object sender, RoutedEventArgs e)
        {
            var passwordBox = new PasswordBox
            {
                PlaceholderText = "Nhập mật khẩu Admin",
                Width = 250,
                Margin = new Thickness(0, 10, 0, 0)
            };

            var dialog = new ContentDialog
            {
                Title = "Xác nhận nâng quyền Admin",
                Content = new StackPanel
                {
                    Children = {
                        new TextBlock { Text = "Vui lòng nhập mật khẩu quản trị để kích hoạt quyền Admin cho phiên làm việc này:" },
                        passwordBox
                    }
                },
                PrimaryButtonText = "Xác nhận",
                CloseButtonText = "Hủy",
                DefaultButton = ContentDialogButton.Primary,
                XamlRoot = this.XamlRoot
            };

            var result = await dialog.ShowAsync();
            if (result == ContentDialogResult.Primary)
            {
                string password = passwordBox.Password;
                if (_viewModel?.TaskService != null)
                {
                    bool ok = _viewModel.TaskService.ElevateToAdmin(password);
                    if (ok)
                    {
                        await _viewModel.LoadTasksAsync();
                        UpdateAdminUI();

                        var successDialog = new ContentDialog
                        {
                            Title = "Thành công",
                            Content = "Đã kích hoạt quyền Trưởng phòng (Admin) cho phiên chạy này.",
                            CloseButtonText = "Đóng",
                            XamlRoot = this.XamlRoot
                        };
                        await successDialog.ShowAsync();
                    }
                    else
                    {
                        var failDialog = new ContentDialog
                        {
                            Title = "Thất bại",
                            Content = "Mật khẩu Admin không chính xác. Nâng quyền thất bại.",
                            CloseButtonText = "Đóng",
                            XamlRoot = this.XamlRoot
                        };
                        await failDialog.ShowAsync();
                    }
                }
            }
        }

        private async void OnOrphanScanClick(object sender, RoutedEventArgs e)
        {
            if (_viewModel == null) return;

            await _viewModel.LoadTasksAsync();
            var healthService = new TaskHealthService();
            var allTasks = _viewModel.AllTasks.ToList();
            var orphans = healthService.FindOrphans(allTasks, _viewModel.IsAdmin);

            if (orphans.Count == 0)
            {
                var infoDialog = new ContentDialog
                {
                    Title = "Không có lỗi",
                    Content = "Không phát hiện hồ sơ lỗi nào.",
                    CloseButtonText = "Đóng",
                    XamlRoot = this.XamlRoot
                };
                await infoDialog.ShowAsync();
                return;
            }

            var orphanDialog = new OrphanTaskDialog(
                orphans,
                onRecycle: orphan =>
                {
                    string url = orphan.RecycleBinUrl;
                    if (string.IsNullOrEmpty(url))
                    {
                        url = ConfigLoader.SharedFolderUrl;
                        if (string.IsNullOrEmpty(url)) return;
                        var uri = new Uri(url);
                        string baseHost = $"{uri.Scheme}://{uri.Host}";
                        string sitePath = uri.AbsolutePath;
                        int idx = sitePath.IndexOf("/Shared Documents", StringComparison.OrdinalIgnoreCase);
                        if (idx >= 0)
                            sitePath = sitePath[..idx];
                        else
                        {
                            int docsIdx = sitePath.IndexOf("/Documents", StringComparison.OrdinalIgnoreCase);
                            if (docsIdx >= 0)
                                sitePath = sitePath[..docsIdx];
                        }
                        url = $"{baseHost}{sitePath}/_layouts/15/recyclebin.aspx";
                    }
                    System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo { FileName = url, UseShellExecute = true });
                },
                onRecreate: orphan =>
                {
                    TaskHealthService.RecreateFolder(orphan.FolderPath);
                },
                onDelete: async orphan =>
                {
                    if (_viewModel?.TaskService == null) return false;
                    if (orphan.IssueType == "orphan_folder")
                    {
                        try
                        {
                            if (System.IO.Directory.Exists(orphan.FolderPath))
                            {
                                await Task.Run(() => System.IO.Directory.Delete(orphan.FolderPath, true));
                            }
                            return true;
                        }
                        catch (Exception ex)
                        {
                            await ShowMessageDialog("Lỗi xóa thư mục", $"Không thể xóa thư mục trên đĩa: {ex.Message}");
                            return false;
                        }
                    }
                    var (success, _) = await _viewModel.TaskService.DeleteTaskAsync(orphan.Task, deleteFolderPermanently: true);
                    return success;
                },
                onRecreateTask: async orphan =>
                {
                    if (_viewModel?.TaskService == null) return false;
                    try
                    {
                        return await _viewModel.TaskService.RecreateTaskFromOrphanAsync(
                            orphan.Task.Year,
                            orphan.Task.Folder,
                            orphan.Task.IsPrivate,
                            orphan.Task.TargetUser ?? ""
                        );
                    }
                    catch (Exception ex)
                    {
                        await ShowMessageDialog("Lỗi khôi phục hồ sơ", $"Không thể khôi phục hồ sơ từ thư mục mồ côi: {ex.Message}");
                        return false;
                    }
                }
            );
            orphanDialog.XamlRoot = this.XamlRoot;
            await orphanDialog.ShowAsync();
        }
    }
}
