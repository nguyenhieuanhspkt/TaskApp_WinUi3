using System;
using System.IO;
using System.Threading.Tasks;
using TaskApp_WinUI3.Models;
using TaskApp_WinUI3.ViewModels;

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

        public TaskListCoordinator(TaskListViewModel viewModel, DialogService dialogService)
        {
            _viewModel = viewModel;
            _dialogService = dialogService;
        }

        public TaskListCoordinator(TaskListViewModel viewModel)
            : this(viewModel, AppServiceProvider.GetService<DialogService>())
        {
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

                var file = await _dialogService.PickFileAsync(".pdf");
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
