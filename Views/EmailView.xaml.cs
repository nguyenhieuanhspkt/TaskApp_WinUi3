using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Navigation;
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using TaskApp_WinUI3.Models;
using TaskApp_WinUI3.Services;
using TaskApp_WinUI3.ViewModels;

namespace TaskApp_WinUI3.Views
{
    public sealed partial class EmailView : Page
    {
        private TaskListViewModel? _viewModel;
        private readonly ObservableCollection<EmailAssignment> Emails = new();

        public EmailView()
        {
            this.InitializeComponent();
        }

        protected override async void OnNavigatedTo(NavigationEventArgs e)
        {
            base.OnNavigatedTo(e);
            if (e.Parameter is TaskListViewModel vm)
                _viewModel = vm;
            await LoadEmailsAsync();
        }

        private async Task LoadEmailsAsync()
        {
            LoadingRing.Visibility = Visibility.Visible;
            LoadingRing.IsActive = true;
            EmptyText.Visibility = Visibility.Collapsed;
            ConfigHint.Visibility = Visibility.Collapsed;

            try
            {
                if (!EmailAssignmentService.HasConfig())
                {
                    ConfigHint.Visibility = Visibility.Visible;
                    EmptyText.Visibility = Visibility.Collapsed;
                    return;
                }

                if (_viewModel != null)
                    await _viewModel.CheckEmailAssignmentsAsync();

                var items = _viewModel?.EmailAssignments
                    .OrderByDescending(a => a.ReceivedAt)
                    .ToList() ?? new List<EmailAssignment>();

                Emails.Clear();
                foreach (var email in items)
                    Emails.Add(email);

                EmptyText.Visibility = Emails.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
                int pending = items.Count(e => !e.IsTaskCreated);
                int done = items.Count(e => e.IsTaskCreated);
                SummaryText.Text = done > 0
                    ? $"Tổng: {items.Count} · {pending} chưa xử lý · {done} đã xử lý"
                    : $"Tổng: {items.Count} email · {pending} chưa xử lý";
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"[EmailView] Lỗi tải email: {ex.Message}");
                EmptyText.Visibility = Visibility.Visible;
                EmptyText.Text = "Lỗi kết nối email.";
            }
            finally
            {
                LoadingRing.Visibility = Visibility.Collapsed;
                LoadingRing.IsActive = false;
            }
        }

        private void OnCreateTaskClick(object sender, RoutedEventArgs e)
        {
            if (sender is Button btn && btn.Tag is EmailAssignment email && _viewModel != null)
            {
                if (email.IsTaskCreated) return;
                var form = new NewTaskForm();
                form.TitleInput.Text = email.Subject;
                form.ReceiveDateInput.Date = DateTimeOffset.Now;
                string defaultCat = MapCategoryFromUI(form.CategoryInput);
                form.DeadlineInput.Date = DateTimeOffset.Now.AddDays(SettingsService.GetDefaultDeadlineDays(defaultCat));

                form.CategoryInput.SelectionChanged += (_, _) =>
                {
                    string cat = MapCategoryFromUI(form.CategoryInput);
                    form.DeadlineInput.Date = DateTimeOffset.Now.AddDays(SettingsService.GetDefaultDeadlineDays(cat));
                };

                ContentDialog dialog = new()
                {
                    Title = "Thêm hồ sơ từ email",
                    PrimaryButtonText = "Lưu hồ sơ",
                    CloseButtonText = "Hủy",
                    DefaultButton = ContentDialogButton.Primary,
                    Content = form,
                    XamlRoot = this.XamlRoot
                };

                dialog.PrimaryButtonClick += async (s, args) =>
                {
                    args.Cancel = true;
                    form.ErrorText.Visibility = Visibility.Collapsed;

                    if (string.IsNullOrWhiteSpace(form.TitleInput.Text))
                    {
                        form.ErrorText.Text = "Tên hồ sơ không được để trống.";
                        form.ErrorText.Visibility = Visibility.Visible;
                        return;
                    }

                    string category = MapCategoryFromUI(form.CategoryInput);
                    string groupId = form.GroupCodeInput.Text?.Trim() ?? string.Empty;

                    if ((category == "dau_thau" || category == "tham_tra") && string.IsNullOrEmpty(groupId))
                    {
                        form.ErrorText.Text = "Loại hồ sơ này bắt buộc nhập Mã nhóm.";
                        form.ErrorText.Visibility = Visibility.Visible;
                        return;
                    }

                    DateTime receiveDate = form.ReceiveDateInput.Date?.DateTime ?? DateTime.Today;
                    DateTime dueDate = receiveDate.AddDays(1);
                    string cat = MapCategoryFromUI(form.CategoryInput);
                    DateTime deadline = form.DeadlineInput.Date?.DateTime ?? receiveDate.AddDays(SettingsService.GetDefaultDeadlineDays(cat));

                    dialog.IsPrimaryButtonEnabled = false;

                    try
                    {
                        var (success, error) = await _viewModel.CreateTaskAsync(
                            form.TitleInput.Text.Trim(), category, groupId,
                            receiveDate.ToString("dd/MM/yyyy"),
                            dueDate.ToString("dd/MM/yyyy"),
                            deadline.ToString("dd/MM/yyyy"));

                        if (success)
                        {
                            _viewModel.MarkTaskCreatedFromEmail(email, form.TitleInput.Text.Trim());
                            if (email.HasAttachments)
                            {
                                string taskFolder = Path.Combine(
                                    Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                                    "TaskApp", "Attachments", form.TitleInput.Text.Trim());
                                await EmailAssignmentService.SaveAttachmentsAsync(email.MessageId, taskFolder);
                            }
                            dialog.Hide();
                            await LoadEmailsAsync();
                        }
                        else
                        {
                            form.ErrorText.Text = error ?? "Không thể lưu hồ sơ mới.";
                            form.ErrorText.Visibility = Visibility.Visible;
                            dialog.IsPrimaryButtonEnabled = true;
                        }
                    }
                    catch (Exception ex)
                    {
                        form.ErrorText.Text = $"Lỗi: {ex.Message}";
                        form.ErrorText.Visibility = Visibility.Visible;
                        dialog.IsPrimaryButtonEnabled = true;
                    }
                };

                _ = dialog.ShowAsync();
            }
        }

        private void OnDismissClick(object sender, RoutedEventArgs e)
        {
            if (sender is Button btn && btn.Tag is EmailAssignment email && _viewModel != null)
            {
                _viewModel.MarkManualTaskCreated(email);
                // Cập nhật lại để badge/opacity thay đổi trong UI
                var idx = Emails.IndexOf(email);
                if (idx >= 0)
                {
                    Emails.RemoveAt(idx);
                    Emails.Insert(idx, email);
                }
                SummaryText.Text = $"{Emails.Count(e => !e.IsTaskCreated)} chưa xử lý · {Emails.Count(e => e.IsTaskCreated)} đã xử lý";
            }
        }

        private async void OnRefreshClick(object sender, RoutedEventArgs e)
        {
            await LoadEmailsAsync();
        }

        private void OnSwitchToActivityClick(object sender, RoutedEventArgs e)
        {
            if (this.Frame != null)
            {
                if (this.Frame.CanGoBack)
                    this.Frame.GoBack();
                else
                    this.Frame.Navigate(typeof(RecentActivityView), _viewModel);
            }
        }

        private static string MapCategoryFromUI(ComboBox comboBox)
        {
            string display = (comboBox.SelectedItem as ComboBoxItem)?.Content?.ToString() ?? "Khác";
            return display switch
            {
                "Dự toán" => "du_toan",
                "Đấu thầu" => "dau_thau",
                "Thẩm tra" => "tham_tra",
                _ => "khac"
            };
        }

        private void OnGoToSettingsClick(object sender, RoutedEventArgs e)
        {
            this.Frame?.Navigate(typeof(SettingsPage), "user");
        }
    }
}
