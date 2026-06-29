using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using System.Threading.Tasks;
using TaskApp_WinUI3.Helpers;
using TaskApp_WinUI3.Models;
using TaskApp_WinUI3.Services;
using Windows.UI;

namespace TaskApp_WinUI3.Views
{
    public sealed partial class PermissionEditorDialog : ContentDialog
    {
        private readonly TaskItem _task;
        private readonly GraphApiService _graphApi;
        private readonly ObservableCollection<UserPermissionViewModel> _permissions = [];
        private readonly List<UserOption> _allUsers = [];
        private bool _isBusy;
        private System.Threading.Tasks.TaskCompletionSource<bool>? _confirmTcs;

        public PermissionEditorDialog(TaskItem task, IntPtr parentWindowHandle = default)
        {
            InitializeComponent();
            _task = task;
            _graphApi = new GraphApiService(parentWindowHandle);

            Title = $"Quản lý quyền - {task.Title}";
            FolderInfoText.Text = $"Năm {task.Year} / {task.Folder}";

            if (task.IsActuallyPrivate)
            {
                RoleComboBox.IsEnabled = false;
                RoleComboBox.ItemsSource = new List<string> { "read" };
                RoleComboBox.SelectedIndex = 0;
            }

            PermissionsListView.ItemsSource = _permissions;
            LoadUsers();
            _ = LoadPermissionsAsync();
        }

        private void LoadUsers()
        {
            var source = ConfigLoader.UserEmails.Count > 0 
                ? ConfigLoader.UserEmails 
                : new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
                {
                    ["hieuna_3"] = "hieuna.vinhtan4tpp@evn.com.vn",
                    ["Chinvn"] = "Chinvn.vinhtan4tpp@evn.com.vn",
                    ["Hoangbh"] = "Hoangbh.vinhtan4tpp@evn.com.vn",
                    ["Kietnht"] = "Kietnht.vinhtan4tpp@evn.com.vn",
                    ["tuank"] = "tuank.vinhtan4tpp@evn.com.vn",
                    ["vt4"] = "vt4.vinhtan4tpp@evn.com.vn",
                    ["admin"] = "admin.vinhtan4tpp@evn.com.vn",
                };

            foreach (var kvp in source)
            {
                _allUsers.Add(new UserOption(kvp.Key, kvp.Value));
            }
            UserComboBox.ItemsSource = _allUsers;
        }

        private async Task LoadPermissionsAsync()
        {
            SetBusy(true);
            try
            {
                var perms = await _graphApi.ListPermissionsAsync(
                    _task.Folder, _task.Year, _task.IsActuallyPrivate, _task.TargetUser);
                _permissions.Clear();
                foreach (var p in perms)
                {
                    var vm = new UserPermissionViewModel(p, OnRevokeRequested);
                    _permissions.Add(vm);
                }
                ShowInfoBar(InfoBarSeverity.Success, $"{_permissions.Count} quyền được tìm thấy.");
            }
            catch (Exception ex)
            {
                ShowInfoBar(InfoBarSeverity.Error, $"Lỗi tải danh sách: {ex.Message}");
            }
            finally
            {
                SetBusy(false);
            }
        }

        private async Task<bool> OnRevokeRequested(string permissionId, string displayName)
        {
            // Bước 2: Khóa trạng thái giao diện (UI Lock)
            SetBusy(true);

            try
            {
                // Bước 3: Xác thực hành động qua Custom Confirmation Overlay
                _confirmTcs = new System.Threading.Tasks.TaskCompletionSource<bool>();
                ConfirmMessageText.Text = $"Bạn chắc chắn muốn thu hồi quyền của \"{displayName}\"? Quyền này sẽ bị xóa ngay lập tức.";
                ConfirmOverlay.Visibility = Visibility.Visible;

                bool confirmed = await _confirmTcs.Task;
                ConfirmOverlay.Visibility = Visibility.Collapsed;

                if (!confirmed)
                {
                    return false;
                }

                // Bước 4: Gọi tiến trình xóa bất đồng bộ (Non-blocking Async Delete)
                ShowInfoBar(InfoBarSeverity.Informational, $"Đang thu hồi quyền của {displayName}...");
                bool success = await _graphApi.RevokePermissionAsync(
                    _task.Folder, _task.Year, permissionId, _task.IsActuallyPrivate, _task.TargetUser);

                // Bước 5: Đồng bộ trạng thái (State Synchronization)
                if (success)
                {
                    ShowInfoBar(InfoBarSeverity.Success, $"Đã thu hồi quyền của {displayName}.");
                    await LoadPermissionsAsync();
                    return true;
                }
                else
                {
                    ShowInfoBar(InfoBarSeverity.Error, $"Lỗi khi thu hồi quyền của {displayName}.");
                    return false;
                }
            }
            catch (Exception ex)
            {
                ShowInfoBar(InfoBarSeverity.Error, $"Lỗi: {ex.Message}");
                return false;
            }
            finally
            {
                // Luôn giải phóng giao diện
                SetBusy(false);
            }
        }

        private void OnConfirmYesClick(object sender, RoutedEventArgs e)
        {
            _confirmTcs?.TrySetResult(true);
        }

        private void OnConfirmNoClick(object sender, RoutedEventArgs e)
        {
            _confirmTcs?.TrySetResult(false);
        }

        private void OnUserSelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            ValidateInvite();
        }

        private void ValidateInvite()
        {
            InviteButton.IsEnabled = !_isBusy && UserComboBox.SelectedItem is UserOption;
        }

        private async void OnInviteClick(object sender, RoutedEventArgs e)
        {
            if (UserComboBox.SelectedItem is not UserOption selected)
            {
                ShowInfoBar(InfoBarSeverity.Warning, "Vui lòng chọn người dùng từ danh sách.");
                return;
            }

            string role = RoleComboBox.SelectedItem?.ToString() ?? "read";
            SetBusy(true);
            ShowInfoBar(InfoBarSeverity.Informational, $"Đang mời {selected.Email}...");

            try
            {
                bool success = await _graphApi.InviteUserAsync(
                    _task.Folder, _task.Year, selected.Email, role, _task.IsActuallyPrivate, _task.TargetUser);
                if (success)
                {
                    ShowInfoBar(InfoBarSeverity.Success, $"Đã mời {selected.DisplayLabel} với quyền {(role == "read" ? "đọc" : "ghi")}.");
                    UserComboBox.SelectedItem = null;
                    await LoadPermissionsAsync();
                }
                else
                {
                    ShowInfoBar(InfoBarSeverity.Error, "Lỗi khi mời người dùng.");
                }
            }
            catch (Exception ex)
            {
                ShowInfoBar(InfoBarSeverity.Error, $"Lỗi: {ex.Message}");
            }
            finally
            {
                SetBusy(false);
            }
        }

        private void SetBusy(bool busy)
        {
            _isBusy = busy;
            InviteButton.IsEnabled = !busy && UserComboBox.SelectedItem is UserOption;
            UserComboBox.IsEnabled = !busy;
            RoleComboBox.IsEnabled = !busy && (!_task.IsActuallyPrivate || busy == false);

            if (busy)
            {
                StatusInfoBar.Content = new ProgressRing
                {
                    Width = 16,
                    Height = 16,
                    IsActive = true,
                    Margin = new Thickness(8, 0, 0, 0)
                };
            }
            else
            {
                StatusInfoBar.Content = null;
            }
        }

        private void ShowInfoBar(InfoBarSeverity severity, string message)
        {
            StatusInfoBar.Severity = severity;
            StatusInfoBar.Title = message;
            StatusInfoBar.IsOpen = true;
        }
    }

    public class UserOption
    {
        public string Username { get; }
        public string Email { get; }
        public string DisplayLabel => $"{Username} ({Email})";

        public UserOption(string username, string email)
        {
            Username = username;
            Email = email;
        }
    }

    public class UserPermissionViewModel : ObservableObject
    {
        private static readonly Dictionary<string, SolidColorBrush> _colorMap = new(StringComparer.OrdinalIgnoreCase)
        {
            ["Hoangbh"] = new SolidColorBrush(Color.FromArgb(255, 37, 99, 235)),
            ["Kietnht"] = new SolidColorBrush(Color.FromArgb(255, 217, 119, 6)),
            ["Chinvn"]  = new SolidColorBrush(Color.FromArgb(255, 5, 150, 105)),
            ["hieuna_3"] = new SolidColorBrush(Color.FromArgb(255, 124, 58, 237)),
            ["tuank"]   = new SolidColorBrush(Color.FromArgb(255, 220, 38, 38)),
            ["vt4"]     = new SolidColorBrush(Color.FromArgb(255, 8, 145, 178)),
        };

        public string Id { get; }
        public string Email { get; }
        public string DisplayName { get; }
        public string Role { get; }

        public string RoleDisplay => Role switch
        {
            "read" => "Đọc",
            "write" => "Ghi",
            _ => Role
        };

        public SolidColorBrush RoleBadgeBg => Role switch
        {
            "write" => new SolidColorBrush(Color.FromArgb(255, 219, 234, 254)),
            _       => new SolidColorBrush(Color.FromArgb(255, 243, 244, 246)),
        };

        public SolidColorBrush RoleBadgeFg => Role switch
        {
            "write" => new SolidColorBrush(Color.FromArgb(255, 29, 78, 216)),
            _       => new SolidColorBrush(Color.FromArgb(255, 107, 114, 128)),
        };

        public string AvatarInitial => !string.IsNullOrEmpty(DisplayName) && DisplayName.Length > 0
            ? DisplayName[..1].ToUpper()
            : "?";

        public SolidColorBrush AvatarColor
        {
            get
            {
                string key = Email.Split('@')[0];
                if (_colorMap.TryGetValue(key, out var brush))
                    return brush;
                foreach (var kvp in _colorMap)
                {
                    if (Email.StartsWith(kvp.Key, StringComparison.OrdinalIgnoreCase))
                        return kvp.Value;
                }
                return new SolidColorBrush(Color.FromArgb(255, 102, 102, 102));
            }
        }

        public IAsyncRelayCommand RevokeCommand { get; }

        public UserPermissionViewModel(PermissionInfo perm, Func<string, string, Task<bool>> revokeAction)
        {
            Id = perm.Id;
            Email = perm.Email;
            DisplayName = perm.DisplayName;
            Role = perm.Role;
            RevokeCommand = new AsyncRelayCommand(async () =>
            {
                await revokeAction(Id, !string.IsNullOrEmpty(DisplayName) ? DisplayName : Email);
            });
        }
    }
}
