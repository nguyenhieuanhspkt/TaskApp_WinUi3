using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using System;
using System.Linq;
using TaskApp_WinUI3.ViewModels;

namespace TaskApp_WinUI3.Views
{
    public class UserPerformanceItem
    {
        public string Username { get; set; } = "";
        public int DoneCount { get; set; }
        public int PendingCount { get; set; }
        public double AvgInternalDays { get; set; }
        public double AvgExternalDays { get; set; }
        public double AvgSentCount { get; set; }

        public string AvgInternalDaysDisplay => $"{AvgInternalDays:F1} ngày";
        public string AvgExternalDaysDisplay => $"{AvgExternalDays:F1} ngày";
        public string AvgSentCountDisplay => $"~{AvgSentCount:F1} lần";
    }

    public sealed partial class DashboardPage : Page
    {
        private TaskListViewModel? _viewModel;

        public DashboardPage()
        {
            InitializeComponent();
        }

        public DashboardPage(TaskListViewModel viewModel) : this()
        {
            _viewModel = viewModel;
            RefreshData();
        }

        private DateTime? ParseDate(string? dateStr)
        {
            if (string.IsNullOrWhiteSpace(dateStr) || dateStr == "N/A") return null;
            string raw = dateStr.Trim();
            if (raw.Length > 10) raw = raw.Substring(0, 10);
            string[] formats = { "dd/MM/yyyy", "yyyy-MM-dd" };
            if (DateTime.TryParseExact(raw, formats, System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.None, out var dt))
            {
                return dt;
            }
            return null;
        }

        private string GetDictVal(System.Collections.Generic.Dictionary<string, string>? dict, string key, string fallback)
        {
            if (dict == null) return fallback;
            return dict.TryGetValue(key, out var val) ? val : fallback;
        }

        private void RefreshData()
        {
            if (_viewModel?.AllTasks == null) return;

            var tasks = _viewModel.AllTasks;
            DoingCountText.Text = tasks.Count(t => t.Status == "doing").ToString();
            SentCountText.Text = tasks.Count(t => t.Status == "sent").ToString();
            DoneCountText.Text = tasks.Count(t => t.Status == "done").ToString();
            TotalCountText.Text = $"Tổng số hồ sơ: {tasks.Count}";
            AdminStatusText.Text = $"Admin: {(_viewModel.IsAdmin ? "Có" : "Không")}";
            UserStatusText.Text = $"Người dùng: {(_viewModel.TaskService?.CurrentUser ?? "")}";

            // Calculate user performance stats
            var userMap = new System.Collections.Generic.Dictionary<string, UserPerformanceData>();

            foreach (var t in tasks)
            {
                string auth = t.Author ?? "N/A";
                if (!userMap.ContainsKey(auth))
                {
                    userMap[auth] = new UserPerformanceData();
                }

                if (t.Status == "done" && t.FinalReport != null && t.FinalReport.Count > 0)
                {
                    string startStr = GetDictVal(t.FinalReport, "start_date", t.StartDate);
                    string reportStr = GetDictVal(t.FinalReport, "final_report_date", "");
                    string firstStr = GetDictVal(t.FinalReport, "first_sent_date", "");
                    string compStr = GetDictVal(t.FinalReport, "completion_date", "");
                    string countStr = GetDictVal(t.FinalReport, "sent_count", "0");

                    var dStart = ParseDate(startStr) ?? ParseDate(t.StartDate);
                    var dRep = ParseDate(reportStr);
                    var dFirst = ParseDate(firstStr);
                    var dComp = ParseDate(compStr);

                    if (dStart != null && dRep != null && dFirst != null && dComp != null)
                    {
                        int totalDays = Math.Max(0, (dRep.Value - dStart.Value).Days);
                        int extDays = Math.Max(0, (dComp.Value - dFirst.Value).Days);
                        int intDays = Math.Max(0, totalDays - extDays);
                        int.TryParse(countStr, out int sentCount);

                        userMap[auth].DoneCount++;
                        userMap[auth].IntDaysSum += intDays;
                        userMap[auth].ExtDaysSum += extDays;
                        userMap[auth].SentCountSum += sentCount;
                    }
                    else
                    {
                        userMap[auth].PendingCount++;
                    }
                }
                else
                {
                    userMap[auth].PendingCount++;
                }
            }

            var perfItems = new System.Collections.Generic.List<UserPerformanceItem>();
            foreach (var kvp in userMap)
            {
                double d = kvp.Value.DoneCount > 0 ? kvp.Value.DoneCount : 1.0;
                perfItems.Add(new UserPerformanceItem
                {
                    Username = kvp.Key,
                    DoneCount = kvp.Value.DoneCount,
                    PendingCount = kvp.Value.PendingCount,
                    AvgInternalDays = kvp.Value.IntDaysSum / d,
                    AvgExternalDays = kvp.Value.ExtDaysSum / d,
                    AvgSentCount = (double)kvp.Value.SentCountSum / d
                });
            }

            PerformanceListView.ItemsSource = perfItems.OrderByDescending(p => p.DoneCount).ToList();
        }

        private class UserPerformanceData
        {
            public int DoneCount { get; set; }
            public int PendingCount { get; set; }
            public double IntDaysSum { get; set; }
            public double ExtDaysSum { get; set; }
            public int SentCountSum { get; set; }
        }

        private void RefreshButton_Click(object sender, RoutedEventArgs e)
        {
            RefreshData();
        }

        private async void ExportWeeklyReportButton_Click(object sender, RoutedEventArgs e)
        {
            if (_viewModel?.TaskService == null) return;

            try
            {
                var (_, userSettings) = Services.SettingsService.LoadSettings();
                string rootFolder = userSettings.LocalRootPath;
                if (string.IsNullOrEmpty(rootFolder))
                {
                    await ShowErrorDialog("Lỗi", "Chưa cấu hình đường dẫn OneDrive cục bộ.");
                    return;
                }

                // Đường dẫn tasks.json cục bộ của năm hiện tại
                int currentYear = DateTime.Today.Year;
                string jsonPath = System.IO.Path.Combine(rootFolder, $"Năm {currentYear}", "TaskApp", "tasks.json");

                if (!System.IO.File.Exists(jsonPath))
                {
                    await ShowErrorDialog("Lỗi", $"Không tìm thấy tệp tasks.json tại:\n{jsonPath}");
                    return;
                }

                // Tìm file python exe
                string pythonExe = "python";
                string[] fallbackPythons = new[] { "python", "python3", "py" };

                foreach (var py in fallbackPythons)
                {
                    try
                    {
                        var psi = new System.Diagnostics.ProcessStartInfo
                        {
                            FileName = py,
                            Arguments = "--version",
                            RedirectStandardOutput = true,
                            UseShellExecute = false,
                            CreateNoWindow = true
                        };
                        using var proc = System.Diagnostics.Process.Start(psi);
                        if (proc != null)
                        {
                            await proc.WaitForExitAsync();
                            if (proc.ExitCode == 0)
                            {
                                pythonExe = py;
                                break;
                            }
                        }
                    }
                    catch {}
                }

                // Đường dẫn export_weekly_report.py
                string currentDir = AppDomain.CurrentDomain.BaseDirectory;
                string scriptPath = System.IO.Path.Combine(currentDir, "Tools", "export_weekly_report.py");
                
                if (!System.IO.File.Exists(scriptPath))
                {
                    string projectDir = System.IO.Path.GetFullPath(System.IO.Path.Combine(currentDir, "..", "..", "..", ".."));
                    scriptPath = System.IO.Path.Combine(projectDir, "Tools", "export_weekly_report.py");
                }

                if (!System.IO.File.Exists(scriptPath))
                {
                    await ShowErrorDialog("Lỗi", $"Không tìm thấy script xuất báo cáo tại:\n{scriptPath}");
                    return;
                }

                string args = $"\"{scriptPath}\" \"{rootFolder}\" \"{currentYear}\" \"{jsonPath}\"";

                System.Diagnostics.Debug.WriteLine($"[WeeklyReport] Running: {pythonExe} {args}");

                var runPsi = new System.Diagnostics.ProcessStartInfo
                {
                    FileName = pythonExe,
                    Arguments = args,
                    RedirectStandardOutput = true,
                    RedirectStandardError = true,
                    UseShellExecute = false,
                    CreateNoWindow = true,
                    StandardOutputEncoding = System.Text.Encoding.UTF8,
                    StandardErrorEncoding = System.Text.Encoding.UTF8
                };

                using var runProc = System.Diagnostics.Process.Start(runPsi);
                if (runProc == null)
                {
                    await ShowErrorDialog("Lỗi", "Không thể khởi chạy tiến trình Python.");
                    return;
                }

                string stdout = await runProc.StandardOutput.ReadToEndAsync();
                string stderr = await runProc.StandardError.ReadToEndAsync();
                await runProc.WaitForExitAsync();

                System.Diagnostics.Debug.WriteLine($"[WeeklyReport] Stdout: {stdout}");
                System.Diagnostics.Debug.WriteLine($"[WeeklyReport] Stderr: {stderr}");

                if (runProc.ExitCode == 0 && stdout.Contains("SUCCESS:"))
                {
                    int idx = stdout.IndexOf("SUCCESS:");
                    string filePath = stdout.Substring(idx + 8).Trim();

                    ContentDialog successDialog = new()
                    {
                        Title = "Xuất thành công",
                        Content = $"Đã xuất báo cáo tuần thành công tại:\n{filePath}\nBạn có muốn mở file này không?",
                        PrimaryButtonText = "Mở file",
                        CloseButtonText = "Đóng",
                        XamlRoot = this.XamlRoot
                    };
                    if (await successDialog.ShowAsync() == ContentDialogResult.Primary)
                    {
                        try
                        {
                            System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo
                            {
                                FileName = filePath,
                                UseShellExecute = true
                            });
                        }
                        catch (Exception ex)
                        {
                            await ShowErrorDialog("Lỗi mở file", ex.Message);
                        }
                    }
                }
                else
                {
                    string errorMsg = string.IsNullOrWhiteSpace(stderr) ? stdout : stderr;
                    await ShowErrorDialog("Lỗi xuất báo cáo tuần", $"Lỗi từ Python:\n{errorMsg}");
                }
            }
            catch (Exception ex)
            {
                await ShowErrorDialog("Lỗi hệ thống", ex.Message);
            }
        }

        private async System.Threading.Tasks.Task ShowErrorDialog(string title, string content)
        {
            ContentDialog dialog = new()
            {
                Title = title,
                Content = content,
                CloseButtonText = "Đóng",
                XamlRoot = this.XamlRoot
            };
            await dialog.ShowAsync();
        }
    }
}
