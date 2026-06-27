using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using System.Threading.Tasks;
using TaskApp_WinUI3.Models;
using TaskApp_WinUI3.Services;

namespace TaskApp_WinUI3.Views
{
    public sealed partial class PermissionEditorDialog : ContentDialog
    {
        private readonly TaskItem _task;
        private readonly ApiService _apiService;
        private readonly GraphApiService _graphService;
        private readonly ObservableCollection<PermissionItem> _permissions = new();

        public PermissionEditorDialog(TaskItem task, ApiService apiService)
        {
            InitializeComponent();
            _task = task;
            _apiService = apiService;
            _graphService = new GraphApiService();

            TaskInfoText.Text = $"#{task.Id} - {task.Folder}";
            PermissionsList.ItemsSource = _permissions;

            Loaded += async (s, e) => await LoadPermissionsAsync();
        }

        private async Task LoadPermissionsAsync()
        {
            LoadingRing.IsActive = true;
            ErrorText.Visibility = Visibility.Collapsed;
            _permissions.Clear();

            try
            {
                var (admin, user) = SettingsService.LoadSettings();
                string? token = await _graphService.GetAccessTokenSilentAsync(admin.TenantId, admin.ClientId);

                if (string.IsNullOrEmpty(token))
                {
                    ErrorText.Text = "Chưa đăng nhập Microsoft 365. Vào Settings để đăng nhập.";
                    ErrorText.Visibility = Visibility.Visible;
                    return;
                }

                string? yearFolderId = await _graphService.GetYearFolderIdAsync(
                    token, admin.DriveId, admin.RootFolderId, _task.Year);

                if (string.IsNullOrEmpty(yearFolderId))
                {
                    ErrorText.Text = "Không tìm thấy thư mục năm trên OneDrive.";
                    ErrorText.Visibility = Visibility.Visible;
                    return;
                }

                string? folderItemId = await _graphService.FindFolderIdByNameAsync(
                    token, admin.DriveId, yearFolderId, _task.Folder);

                if (string.IsNullOrEmpty(folderItemId))
                {
                    ErrorText.Text = "Không tìm thấy thư mục hồ sơ trên OneDrive.";
                    ErrorText.Visibility = Visibility.Visible;
                    return;
                }

                var perms = await _graphService.GetFolderPermissionsAsync(
                    token, admin.DriveId, folderItemId);

                foreach (var p in perms)
                {
                    bool isCurrentUser = string.Equals(p.Value, user.UserEmail, StringComparison.OrdinalIgnoreCase);
                    _permissions.Add(new PermissionItem
                    {
                        PermissionId = p.Key,
                        Email = p.Value,
                        CanDelete = isCurrentUser ? Visibility.Collapsed : Visibility.Visible
                    });
                }

                SetupUserCombo(token, admin.DriveId, folderItemId);
            }
            catch (Exception ex)
            {
                ErrorText.Text = $"Lỗi: {ex.Message}";
                ErrorText.Visibility = Visibility.Visible;
            }
            finally
            {
                LoadingRing.IsActive = false;
            }
        }

        private async void SetupUserCombo(string token, string driveId, string folderItemId)
        {
            UserCombo.Items.Clear();
            try
            {
                var children = await _graphService.GetChildrenAsync(token, driveId, folderItemId);
                var existingEmails = _permissions.Select(p => p.Email.ToLower()).ToHashSet();

                foreach (var child in children)
                {
                    if (!string.IsNullOrEmpty(child.Name) && !existingEmails.Contains(child.Name.ToLower()))
                    {
                        UserCombo.Items.Add(child.Name);
                    }
                }
            }
            catch { }
        }

        private async void AddPermission_Click(object sender, RoutedEventArgs e)
        {
            if (UserCombo.SelectedItem is not string email) return;

            LoadingRing.IsActive = true;
            ErrorText.Visibility = Visibility.Collapsed;

            try
            {
                var (admin, user) = SettingsService.LoadSettings();
                string? token = await _graphService.GetAccessTokenSilentAsync(admin.TenantId, admin.ClientId);
                if (string.IsNullOrEmpty(token)) return;

                string? yearFolderId = await _graphService.GetYearFolderIdAsync(
                    token, admin.DriveId, admin.RootFolderId, _task.Year);
                if (string.IsNullOrEmpty(yearFolderId)) return;

                string? folderItemId = await _graphService.FindFolderIdByNameAsync(
                    token, admin.DriveId, yearFolderId, _task.Folder);
                if (string.IsNullOrEmpty(folderItemId)) return;

                bool ok = await _graphService.InviteUserToFolderAsync(
                    token, admin.DriveId, folderItemId, email, "write");

                if (ok)
                    await LoadPermissionsAsync();
                else
                    ErrorText.Text = "Không thể thêm quyền cho user này.";
            }
            catch (Exception ex)
            {
                ErrorText.Text = $"Lỗi: {ex.Message}";
                ErrorText.Visibility = Visibility.Visible;
            }
            finally
            {
                LoadingRing.IsActive = false;
            }
        }

        private async void DeletePermission_Click(object sender, RoutedEventArgs e)
        {
            if (sender is not Button btn || btn.Tag is not string permId) return;

            LoadingRing.IsActive = true;
            ErrorText.Visibility = Visibility.Collapsed;

            try
            {
                var (admin, user) = SettingsService.LoadSettings();
                string? token = await _graphService.GetAccessTokenSilentAsync(admin.TenantId, admin.ClientId);
                if (string.IsNullOrEmpty(token)) return;

                string? yearFolderId = await _graphService.GetYearFolderIdAsync(
                    token, admin.DriveId, admin.RootFolderId, _task.Year);
                if (string.IsNullOrEmpty(yearFolderId)) return;

                string? folderItemId = await _graphService.FindFolderIdByNameAsync(
                    token, admin.DriveId, yearFolderId, _task.Folder);
                if (string.IsNullOrEmpty(folderItemId)) return;

                bool ok = await _graphService.DeleteFolderPermissionAsync(
                    token, admin.DriveId, folderItemId, permId);

                if (ok)
                    await LoadPermissionsAsync();
                else
                    ErrorText.Text = "Không thể xóa quyền.";
            }
            catch (Exception ex)
            {
                ErrorText.Text = $"Lỗi: {ex.Message}";
                ErrorText.Visibility = Visibility.Visible;
            }
            finally
            {
                LoadingRing.IsActive = false;
            }
        }
    }

    public class PermissionItem
    {
        public string PermissionId { get; set; } = string.Empty;
        public string Email { get; set; } = string.Empty;
        public Visibility CanDelete { get; set; } = Visibility.Visible;
    }
}
