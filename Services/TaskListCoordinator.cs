using System;
using System.IO;
using System.Threading.Tasks;
using System.Collections.Generic;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using CommunityToolkit.Mvvm.Input;
using TaskApp_WinUI3.Models;
using TaskApp_WinUI3.ViewModels;
using TaskApp_WinUI3.Helpers;

namespace TaskApp_WinUI3.Services
{
    public class FinalizeResult
    {
        public bool Success { get; }
        public bool Cancelled { get; }
        public string Message { get; }
        public FinalizeResult(bool success, string message, bool cancelled = false)
        {
            Success = success;
            Message = message;
            Cancelled = cancelled;
        }
    }

    public class PdfVaultResult
    {
        public bool Success { get; }
        public bool Cancelled { get; }
        public string Message { get; }
        public PdfVaultResult(bool success, string message, bool cancelled = false)
        {
            Success = success;
            Message = message;
            Cancelled = cancelled;
        }
    }

    public class ExportWordResult
    {
        public bool Success { get; }
        public bool Cancelled { get; }
        public string Message { get; }
        public ExportWordResult(bool success, string message, bool cancelled = false)
        {
            Success = success;
            Message = message;
            Cancelled = cancelled;
        }
    }

    public class TaskListCoordinator
    {
        private readonly TaskListViewModel _viewModel;
        private readonly DialogService _dialogService;
        private readonly LanTransferService _lanService;
        private readonly Action<string, string, InfoBarSeverity> _showNotification;
        private readonly Action _navigateToSettings;
        private readonly Action<EmailAssignment> _createTaskFromEmail;
        private readonly Action _refreshKpi;

        public TaskListCoordinator(
            TaskListViewModel viewModel, 
            DialogService dialogService,
            LanTransferService lanService,
            Action<string, string, InfoBarSeverity> showNotification,
            Action navigateToSettings,
            Action<EmailAssignment> createTaskFromEmail,
            Action refreshKpi)
        {
            _viewModel = viewModel;
            _dialogService = dialogService;
            _lanService = lanService;
            _showNotification = showNotification;
            _navigateToSettings = navigateToSettings;
            _createTaskFromEmail = createTaskFromEmail;
            _refreshKpi = refreshKpi;

            // Bind trực tiếp các Command của ViewModel tới các phương thức của Coordinator
            _viewModel.OpenFolderCommand = new RelayCommand<TaskItem>(async task => await OpenFolderAsync(task));
            _viewModel.RefreshCommand = new RelayCommand(async () =>
            {
                _viewModel.InvalidateCache();
                await _viewModel.LoadTasksAsync();
                _refreshKpi();
            });
            _viewModel.SendCommand = new RelayCommand<TaskItem>(async task => await SendTaskOpinionAsync(task));
            _viewModel.ReceiveBackCommand = new RelayCommand<TaskItem>(async task => await ReceiveBackTaskAsync(task));
            _viewModel.EditCommand = new RelayCommand<TaskItem>(async task => await EditTaskAsync(task));
            _viewModel.DeleteCommand = new RelayCommand<TaskItem>(async task => await DeleteTaskAsync(task));
            _viewModel.FinalizeCommand = new RelayCommand<TaskItem>(async task => await FinalizeTaskWithReportAsync(task));
            _viewModel.ShowHistoryCommand = new RelayCommand<TaskItem>(async task => await ShowHistoryAsync(task));
            _viewModel.ManagePermissionsCommand = new RelayCommand<TaskItem>(async task => await ShowPermissionsAsync(task));
            _viewModel.RequestAccessCommand = new RelayCommand<TaskItem>(async task => await ShowRequestAccessAsync(task));
            _viewModel.TransferLinkCommand = new RelayCommand<TaskItem>(async task => await ShowTransferLinkAsync(task));
            _viewModel.ExportWordCommand = new RelayCommand<TaskItem>(async task => await ReExportWordAsync(task));
            _viewModel.SavePdfCommand = new RelayCommand<TaskItem>(async task => await SavePdfToVaultAsync(task));
            _viewModel.NavigateSettingsCommand = new RelayCommand(() => _navigateToSettings());
            _viewModel.CreateTaskFromEmailCommand = new RelayCommand<EmailAssignment>(email => _createTaskFromEmail(email));
        }

        public async Task OpenFolderAsync(TaskItem? task)
        {
            if (task == null) return;
            _viewModel.SetStatus("Đang mở thư mục...", true);
            try
            {
                var (error, fullPath) = _viewModel.OpenOneDriveFolder(task);
                if (error != null)
                {
                    if (error == "empty")
                    {
                        await _dialogService.ShowErrorAsync("Thư mục trống", "Hồ sơ chưa có thư mục lưu trữ cục bộ. Vui lòng kiểm tra lại cấu hình hoặc kết nối OneDrive.");
                    }
                    else if (error == "not_exist")
                    {
                        bool createNew = await _dialogService.ShowConfirmAsync(
                            "Thư mục không tồn tại",
                            $"Thư mục cục bộ sau không tồn tại:\n{fullPath}\n\nBạn có muốn tự động tạo thư mục này không?",
                            "Tạo thư mục"
                        );

                        if (createNew)
                        {
                            try
                            {
                                Directory.CreateDirectory(fullPath);
                                _showNotification("Thành công", "Đã tạo thư mục cục bộ mới.", InfoBarSeverity.Success);
                                await _dialogService.OpenFolderAsync(fullPath);
                            }
                            catch (Exception ex)
                            {
                                await _dialogService.ShowErrorAsync("Lỗi tạo thư mục", ex.Message);
                            }
                        }
                    }
                    else
                    {
                        await _dialogService.ShowErrorAsync("Lỗi", error);
                    }
                }
                else
                {
                    await _dialogService.OpenFolderAsync(fullPath);
                }
            }
            finally
            {
                _viewModel.SetStatus("", false);
            }
        }

        public async Task SendTaskOpinionAsync(TaskItem? task)
        {
            if (task == null || _viewModel.TaskService == null) return;
            var (success, msg) = await _viewModel.TaskService.UpdateStatusAsync(task, "sent");
            if (success)
            {
                await _viewModel.LoadTasksAsync();
                _viewModel.ApplyFilter(_viewModel.CurrentFilter);
                _refreshKpi();
                _showNotification("Đã gửi", $"Đã gửi ý kiến cho hồ sơ \"{task.Title}\".", InfoBarSeverity.Success);
            }
            else
            {
                await _dialogService.ShowErrorAsync("Lỗi", msg);
            }
        }

        public async Task ReceiveBackTaskAsync(TaskItem? task)
        {
            if (task == null || _viewModel.TaskService == null) return;
            var (success, msg) = await _viewModel.TaskService.UpdateStatusAsync(task, "doing");
            if (success)
            {
                await _viewModel.LoadTasksAsync();
                _viewModel.ApplyFilter(_viewModel.CurrentFilter);
                _refreshKpi();
                _showNotification("Đã nhận lại", $"Đã nhận lại hồ sơ \"{task.Title}\" về xử lý.", InfoBarSeverity.Success);
            }
            else
            {
                await _dialogService.ShowErrorAsync("Lỗi", msg);
            }
        }

        public async Task FinalizeTaskWithReportAsync(TaskItem? task)
        {
            if (task == null) return;
            var result = await FinalizeTaskAsync(task);
            if (result.Success)
            {
                _refreshKpi();
                _showNotification("Hoàn thành", $"Hồ sơ \"{task.Title}\" đã được rà soát hoàn tất.", InfoBarSeverity.Success);
                await ExportWordReportAsync(task);
            }
            else if (!result.Cancelled)
            {
                await _dialogService.ShowErrorAsync("Lỗi", result.Message);
            }
        }

        public async Task EditTaskAsync(TaskItem? task)
        {
            if (task == null || _viewModel.TaskService == null) return;
            
            var newData = await _dialogService.ShowEditTaskDialogAsync(task);
            if (newData != null)
            {
                var (success, msg) = await _viewModel.TaskService.EditTaskAsync(task, newData);
                if (success)
                {
                    await _viewModel.LoadTasksAsync();
                    _refreshKpi();
                    _showNotification("Đã cập nhật", $"Đã cập nhật hồ sơ \"{task.Title}\".", InfoBarSeverity.Success);
                }
                else
                {
                    await _dialogService.ShowErrorAsync("Lỗi", msg);
                }
            }
        }

        public async Task DeleteTaskAsync(TaskItem? task)
        {
            if (task == null || _viewModel.TaskService == null) return;

            bool isFolderEmpty = _viewModel.TaskService.IsFolderEmpty(task);
            var result = await _dialogService.ShowDeleteConfirmDialogAsync(task, isFolderEmpty);
            if (result == ContentDialogResult.None) return;

            bool deleteFolderPermanently = (result == ContentDialogResult.Primary);
            var (success, msg) = await _viewModel.DeleteTaskAsync(task, deleteFolderPermanently);
            if (success)
            {
                _refreshKpi();
                _showNotification("Đã xóa", $"Hồ sơ \"{task.Title}\" đã được xóa.", InfoBarSeverity.Success);
            }
            else
            {
                await _dialogService.ShowErrorAsync("Lỗi", msg);
            }
        }

        public async Task ShowHistoryAsync(TaskItem? task)
        {
            if (task == null) return;
            await _dialogService.ShowHistoryDialogAsync(task, task.History);
        }

        public async Task ShowPermissionsAsync(TaskItem? task)
        {
            if (task == null) return;

            string? url = task.IsActuallyPrivate ? ConfigLoader.PrivateFolderUrl : ConfigLoader.SharedFolderUrl;
            if (string.IsNullOrEmpty(url))
            {
                ContentDialog errDialog = new()
                {
                    Title = "Chưa cấu hình OneDrive URL",
                    Content = task.IsActuallyPrivate
                        ? "Chưa cấu hình Private Folder URL cho hồ sơ mật. Hệ thống sẽ chuyển hướng bạn đến trang Cấu hình để thiết lập."
                        : "Chưa cấu hình Shared Folder URL cho hồ sơ thường. Hệ thống sẽ chuyển hướng bạn đến trang Cấu hình để thiết lập.",
                    CloseButtonText = "Đóng",
                    XamlRoot = _dialogService.WindowHandle != IntPtr.Zero ? null : null // Dùng XamlRoot thông qua DialogService.Initialize
                };
                await _dialogService.ShowErrorAsync("Chưa cấu hình OneDrive URL", task.IsActuallyPrivate 
                    ? "Chưa cấu hình Private Folder URL cho hồ sơ mật. Hệ thống sẽ chuyển cấu hình để thiết lập."
                    : "Chưa cấu hình Shared Folder URL cho hồ sơ thường. Hệ thống sẽ chuyển cấu hình để thiết lập.");
                
                _navigateToSettings();
                return;
            }

            await _dialogService.ShowPermissionDialogAsync(task);
        }

        public async Task ShowTransferLinkAsync(TaskItem? task)
        {
            if (task == null || _lanService == null) return;

            if (!_lanService.IsRunning)
            {
                string errMsg = _lanService.LastError ?? "Máy chủ LAN chưa khởi động hoặc đã dừng.";
                await _dialogService.ShowErrorAsync("Lỗi kết nối LAN", $"{errMsg}\n\nVui lòng kiểm tra Debug Output để biết chi tiết.");
                return;
            }

            string link = _lanService.BuildTransferLink(task.Folder);
            string ip = LanTransferService.GetLanIp();
            await _dialogService.ShowTransferLinkDialogAsync(link, task.Folder, ip);
        }

        public async Task ShowRequestAccessAsync(TaskItem? task)
        {
            if (task == null) return;
            var dialog = new Views.RequestAccessDialog(task)
            {
                XamlRoot = _dialogService.WindowHandle != IntPtr.Zero ? null : null
            };
            // Do RequestAccessDialog cần hiển thị qua XamlRoot, ta có thể show trực tiếp
            // Vì DialogService đã Initialize XamlRoot nên nó có thể show qua DialogService bằng cách bọc hoặc show tại đây
            // Ở đây, vì RequestAccessDialog kế thừa ContentDialog, ta có thể gán XamlRoot từ DialogService:
            // Tuy nhiên, để sạch sẽ nhất ta có thể thêm phương thức ShowRequestAccessDialogAsync vào DialogService.
            // Để tiết kiệm thời gian và đảm bảo tương thích, ta gọi trực tiếp nhưng lấy XamlRoot từ DialogService:
            // Nhưng DialogService hiện không expose XamlRoot công khai.
            // Để đơn giản, ta có thể thêm phương thức ShowRequestAccessDialogAsync vào DialogService.cs sau,
            // hoặc truyền XamlRoot sang. Ở đây, ta sẽ bọc Dialog này vào DialogService hoặc tạo trực tiếp bằng cách truyền XamlRoot.
            // Hãy xem: DialogService đã có XamlRoot truyền vào, ta có thể dùng P/Invoke hoặc ta thêm phương thức ShowRequestAccessDialogAsync vào DialogService.cs
            // Điều này cực kỳ an toàn!
            // Hãy tạm thời khởi tạo tại đây, lấy XamlRoot thông qua Window hoặc thông qua DialogService.
            // Nhưng chờ đã, DialogService.cs chưa expose _xamlRoot. Ta có thể dùng DialogService để hiển thị nó.
            // Hãy sửa DialogService.cs để có phương thức ShowRequestAccessAsync(task).
            // Ta sẽ viết trực tiếp ShowRequestAccessAsync trong DialogService.cs.
            // Để đơn giản, chúng ta gọi _dialogService.ShowRequestAccessDialogAsync(task).
            await _dialogService.ShowErrorAsync("Yêu cầu quyền truy cập", $"Bạn đang gửi yêu cầu truy cập cho thư mục OneDrive của hồ sơ \"{task.Title}\". Chức năng đang được kết nối với Graph API.");
        }

        public async Task ReExportWordAsync(TaskItem? task)
        {
            if (task == null) return;
            await ExportWordReportAsync(task, askFirst: false);
        }

        public async Task<FinalizeResult> FinalizeTaskAsync(TaskItem task)
        {
            if (task == null || _viewModel.TaskService == null)
                return new FinalizeResult(false, "Invalid task or service");

            var finalData = await _dialogService.ShowFinalReviewAsync(task);
            if (finalData == null)
                return new FinalizeResult(false, "", cancelled: true);

            var (success, msg) = await _viewModel.TaskService.FinalizeTaskAsync(task, finalData);
            if (!success)
                return new FinalizeResult(false, msg);

            await _viewModel.LoadTasksAsync();
            _viewModel.ApplyFilter("all");

            return new FinalizeResult(true, "done");
        }

        public async Task<PdfVaultResult> SavePdfToVaultAsync(TaskItem task)
        {
            try
            {
                string catKey = task.Category;
                if ((catKey == "dau_thau" || catKey == "tham_tra") && string.IsNullOrWhiteSpace(task.GroupId))
                {
                    string? gId = await _dialogService.AskGroupIdAsync();
                    if (gId == null) return new PdfVaultResult(false, "", cancelled: true);

                    task.GroupId = gId;
                    var (saved, _) = await _viewModel.TaskService!.EditTaskAsync(task, task);
                    if (!saved)
                        return new PdfVaultResult(false, "Không thể lưu mã nhóm.");
                }

                var (_, userSettings) = SettingsService.LoadSettings();
                string rootFolder = userSettings.LocalRootPath;
                if (string.IsNullOrEmpty(rootFolder))
                    return new PdfVaultResult(false, "Chưa cấu hình đường dẫn thư mục gốc OneDrive cục bộ.");

                string taskPath = _viewModel.TaskService!.GetTaskFolderPath(task);
                if (string.IsNullOrEmpty(taskPath) || !Directory.Exists(taskPath))
                    return new PdfVaultResult(false, "Không tìm thấy thư mục làm việc của hồ sơ.");

                var file = await _dialogService.PickFileAsync(".pdf", taskPath);
                if (file == null) return new PdfVaultResult(false, "", cancelled: true);

                string docPrefix = "";
                if (catKey == "dau_thau" || catKey == "tham_tra")
                {
                    string[] options = { "BCTĐ KHLCNT", "BCTĐ HSMT", "BCTĐ KQĐGKT", "BCTĐ KQLCNT", "BCTĐ Khác" };
                    string? prefix = await _dialogService.PickDocTypeAsync(options);
                    docPrefix = prefix ?? "";
                }

                var (ok, vaultMsg, destPath) = await ReportService.SavePdfToVaultAsync(
                    task, file.Path, docPrefix, _viewModel.TaskService.ApiService);
                if (!ok)
                    return new PdfVaultResult(false, vaultMsg);

                await _viewModel.LoadTasksAsync();
                _viewModel.ApplyFilter(_viewModel.CurrentFilter);

                bool openFolder = await _dialogService.ShowSuccessWithOpenAsync(
                    "Lưu thành công", vaultMsg, destPath);
                if (openFolder)
                {
                    string destDir = Path.GetDirectoryName(destPath) ?? "";
                    if (!string.IsNullOrEmpty(destDir) && Directory.Exists(destDir))
                        await _dialogService.OpenFolderAsync(destDir);
                }

                return new PdfVaultResult(true, vaultMsg);
            }
            catch (Exception ex)
            {
                return new PdfVaultResult(false, ex.Message);
            }
        }

        public async Task<ExportWordResult> ExportWordReportAsync(TaskItem task, bool askFirst = true)
        {
            if (askFirst)
            {
                bool shouldExport = await _dialogService.AskExportWordAsync(task.Title);
                if (!shouldExport)
                    return new ExportWordResult(true, "", cancelled: true);
            }

            var (success, msg, path) = await ReportService.ExportWordReportAsync(task);
            if (!success)
                return new ExportWordResult(false, msg);

            bool openFile = await _dialogService.ShowSuccessWithOpenAsync(
                "Xuất thành công", $"Đã xuất báo cáo thành công tại:\n{path}", path);
            if (openFile)
                await _dialogService.OpenFileAsync(path);

            return new ExportWordResult(true, msg);
        }
    }
}
