using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using System;
using System.Linq;
using TaskApp_WinUI3.Helpers;
using TaskApp_WinUI3.Models;
using TaskApp_WinUI3.Services;

namespace TaskApp_WinUI3.Views
{
    public sealed partial class ApproveRequestsDialog : ContentDialog
    {
        private readonly PermissionRequestService _service;
        private readonly GraphApiService _graphApi;

        public ApproveRequestsDialog(IntPtr hWnd)
        {
            InitializeComponent();
            _service = new PermissionRequestService(ConfigLoader.CurrentUser);
            _graphApi = new GraphApiService(hWnd);
            LoadRequests();
        }

        private void LoadRequests()
        {
            var pending = _service.GetPending();
            if (pending.Count == 0)
            {
                EmptyText.Visibility = Visibility.Visible;
                RequestListView.Visibility = Visibility.Collapsed;
            }
            else
            {
                EmptyText.Visibility = Visibility.Collapsed;
                RequestListView.Visibility = Visibility.Visible;
                RequestListView.ItemsSource = pending;
            }
        }

        private async void OnApproveClick(object sender, RoutedEventArgs e)
        {
            if (sender is not Button btn || btn.Tag is not string reqId) return;

            btn.IsEnabled = false;
            try
            {
                var all = _service.GetAll();
                var req = all.FirstOrDefault(r => r.Id == reqId);
                if (req == null) return;

                string? email = ConfigLoader.GetEmailForUser(req.Requester);
                if (string.IsNullOrEmpty(email))
                {
                    ShowStatus("Không tìm thấy email của người yêu cầu.", InfoBarSeverity.Error);
                    return;
                }

                bool success = await _graphApi.InviteUserAsync(
                    req.TaskFolder, req.TaskYear, email, "write", req.IsPrivate, req.Requester);

                if (success)
                {
                    _service.Approve(reqId);
                    ShowStatus($"Đã cấp quyền cho {req.Requester}.", InfoBarSeverity.Success);
                }
                else
                {
                    ShowStatus("Lỗi từ Graph API khi cấp quyền. Thử lại sau.", InfoBarSeverity.Error);
                }

                LoadRequests();
            }
            catch (Exception ex)
            {
                HandleException(ex);
            }
            finally
            {
                btn.IsEnabled = true;
            }
        }

        private void OnDenyClick(object sender, RoutedEventArgs e)
        {
            if (sender is not Button btn || btn.Tag is not string reqId) return;

            btn.IsEnabled = false;
            try
            {
                _service.Deny(reqId);
                ShowStatus("Đã từ chối yêu cầu.", InfoBarSeverity.Warning);
                LoadRequests();
            }
            catch (Exception ex)
            {
                ShowStatus($"Lỗi: {ex.Message}", InfoBarSeverity.Error);
            }
            finally
            {
                btn.IsEnabled = true;
            }
        }

        private void OnRefreshClick(object sender, RoutedEventArgs e)
        {
            LoadRequests();
        }

        private void ShowStatus(string message, InfoBarSeverity severity)
        {
            StatusBar.Message = message;
            StatusBar.Severity = severity;
            StatusBar.IsOpen = true;
        }

        private void HandleException(Exception ex)
        {
            ShowStatus($"Lỗi: {ex.Message}", InfoBarSeverity.Error);
            if (ex is InvalidOperationException && ex.Message.Contains("Chưa cấu hình"))
            {
                this.Hide();
                MainWindow.Current?.NavigateTo(typeof(SettingsPage));
            }
        }
    }
}
