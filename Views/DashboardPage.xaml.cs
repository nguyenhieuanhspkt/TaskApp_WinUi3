using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Windows.UI;
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using TaskApp_WinUI3.Helpers;
using TaskApp_WinUI3.Models;
using TaskApp_WinUI3.Services;
using TaskApp_WinUI3.ViewModels;
using ClosedXML.Excel;
using System.Text.RegularExpressions;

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

        // Trend properties
        public int PrevDoneCount { get; set; }
        public string TrendText { get; set; } = "▬";
        public SolidColorBrush TrendColor { get; set; } = new SolidColorBrush(Microsoft.UI.Colors.Gray);
    }

    public sealed partial class DashboardPage : Page
    {
        private TaskListViewModel? _viewModel;
        private bool _isFilterByWeek = false; // Mặc định lọc theo tháng
        private List<OrphanTaskInfo> _orphans = new();
        private TaskHealthService _healthService = new();

        public DashboardPage()
        {
            InitializeComponent();
        }

        public DashboardPage(TaskListViewModel viewModel) : this()
        {
            _viewModel = viewModel;
            _isFilterByWeek = false; // Mặc định tháng
            // Cần dùng Loaded event để đảm bảo UI elements đã được render hoàn tất trước khi gán Style
            this.Loaded += (s, e) =>
            {
                UpdateFilterButtons();
                RefreshData();
            };
        }

        protected override void OnNavigatedTo(Microsoft.UI.Xaml.Navigation.NavigationEventArgs e)
        {
            base.OnNavigatedTo(e);
            if (e.Parameter is TaskListViewModel viewModel)
            {
                _viewModel = viewModel;
                _isFilterByWeek = false;
                this.Loaded += (s, ev) =>
                {
                    UpdateFilterButtons();
                    RefreshData();
                };
            }
        }

        private void UpdateFilterButtons()
        {
            if (WeekFilterButton == null || MonthFilterButton == null) return;

            if (_isFilterByWeek)
            {
                WeekFilterButton.Style = (Style)Application.Current.Resources["AccentButtonStyle"];
                MonthFilterButton.Style = (Style)Application.Current.Resources["DefaultButtonStyle"];
            }
            else
            {
                WeekFilterButton.Style = (Style)Application.Current.Resources["DefaultButtonStyle"];
                MonthFilterButton.Style = (Style)Application.Current.Resources["AccentButtonStyle"];
            }
        }

        private void OnWeekFilterClick(object sender, RoutedEventArgs e)
        {
            _isFilterByWeek = true;
            UpdateFilterButtons();
            RefreshData();
        }

        private void OnMonthFilterClick(object sender, RoutedEventArgs e)
        {
            _isFilterByWeek = false;
            UpdateFilterButtons();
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

        private string? GetMappedDisplayName(string author)
        {
            if (string.IsNullOrWhiteSpace(author)) return null;

            string raw = author.Trim().ToLower();

            // 1. Loại bỏ/Không thể hiện VT4 / hoangbh theo yêu cầu
            if (raw == "vt4" || raw == "hoangbh")
                return null;

            // 2. Map các case đặc biệt theo yêu cầu
            if (raw == "tuank" || raw == "kietnht")
                return "Kiệt";
            if (raw == "hieuna_3" || raw == "hieuna" || raw == "admin")
                return "Hiếu";
            if (raw == "admins" || raw == "chinvn")
                return "Chi";

            // 3. Tra cứu động từ ConfigLoader nếu có thêm cấu hình mới
            foreach (string username in ConfigLoader.GetAllUsernames())
            {
                string suffix = ConfigLoader.GetFolderSuffix(username).ToLower();
                if (username.ToLower() == raw || suffix == raw)
                {
                    string? name = ConfigLoader.GetPrivateNameForUser(username);
                    if (!string.IsNullOrEmpty(name))
                    {
                        if (username.Equals("hoangbh", StringComparison.OrdinalIgnoreCase))
                            return null;
                        return name;
                    }
                }
            }

            if (raw == "n/a" || raw == "unknown") return "Không xác định";
            return System.Globalization.CultureInfo.CurrentCulture.TextInfo.ToTitleCase(raw);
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
            ElevateButton.Visibility = _viewModel.IsAdmin ? Visibility.Collapsed : Visibility.Visible;

            // Calculate date ranges
            DateTime today = DateTime.Today;
            DateTime currentStart, currentEnd, prevStart, prevEnd;

            if (_isFilterByWeek)
            {
                int daysToMonday = (int)today.DayOfWeek - (int)DayOfWeek.Monday;
                if (daysToMonday < 0) daysToMonday += 7;
                currentStart = today.AddDays(-daysToMonday);
                currentEnd = today;

                prevStart = currentStart.AddDays(-7);
                prevEnd = today.AddDays(-7);
            }
            else
            {
                currentStart = new DateTime(today.Year, today.Month, 1);
                currentEnd = today;

                prevStart = currentStart.AddMonths(-1);
                int daysInPrevMonth = DateTime.DaysInMonth(prevStart.Year, prevStart.Month);
                int prevEndDay = Math.Min(today.Day, daysInPrevMonth);
                prevEnd = new DateTime(prevStart.Year, prevStart.Month, prevEndDay);
            }

            // Calculate user performance stats
            var userMap = new System.Collections.Generic.Dictionary<string, UserPerformanceData>();

            foreach (var t in tasks)
            {
                string rawAuth = t.Author ?? "N/A";
                string? auth = GetMappedDisplayName(rawAuth);

                // Loại bỏ VT4 hoặc các tác giả không thể hiện
                if (auth == null) continue;

                if (!userMap.ContainsKey(auth))
                {
                    userMap[auth] = new UserPerformanceData();
                }

                if (t.Status == "done")
                {
                    if (t.FinalReport != null && t.FinalReport.Count > 0)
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

                        if (dComp != null)
                        {
                            DateTime compDate = dComp.Value;
                            if (compDate >= currentStart && compDate <= currentEnd)
                            {
                                userMap[auth].DoneCount++;

                                if (dStart != null && dRep != null && dFirst != null)
                                {
                                    int totalDays = Math.Max(0, (dRep.Value - dStart.Value).Days);
                                    int extDays = Math.Max(0, (dComp.Value - dFirst.Value).Days);
                                    int intDays = Math.Max(0, totalDays - extDays);
                                    int.TryParse(countStr, out int sentCount);

                                    userMap[auth].IntDaysSum += intDays;
                                    userMap[auth].ExtDaysSum += extDays;
                                    userMap[auth].SentCountSum += sentCount;
                                    userMap[auth].DoneWithReportCount++;
                                }
                            }
                            else if (compDate >= prevStart && compDate <= prevEnd)
                            {
                                userMap[auth].PrevDoneCount++;
                            }
                        }
                    }
                }
                else
                {
                    // Chỉ tăng tồn nếu trạng thái thực sự chưa hoàn thành (doing hoặc sent)
                    userMap[auth].PendingCount++;
                }
            }

            var perfItems = new System.Collections.Generic.List<UserPerformanceItem>();
            foreach (var kvp in userMap)
            {
                int currentDone = kvp.Value.DoneCount;
                int prevDone = kvp.Value.PrevDoneCount;
                int diff = currentDone - prevDone;

                string trendText;
                SolidColorBrush trendColor;

                if (diff > 0)
                {
                    trendText = $"▲ +{diff}";
                    trendColor = new SolidColorBrush(Color.FromArgb(255, 34, 197, 94)); // Green
                }
                else if (diff < 0)
                {
                    trendText = $"▼ {diff}";
                    trendColor = new SolidColorBrush(Color.FromArgb(255, 239, 68, 68)); // Red
                }
                else
                {
                    trendText = "▬";
                    trendColor = new SolidColorBrush(Color.FromArgb(255, 120, 120, 120)); // Gray
                }

                double d = kvp.Value.DoneWithReportCount > 0 ? kvp.Value.DoneWithReportCount : 1.0;
                perfItems.Add(new UserPerformanceItem
                {
                    Username = kvp.Key,
                    DoneCount = currentDone,
                    PendingCount = kvp.Value.PendingCount,
                    AvgInternalDays = kvp.Value.DoneWithReportCount > 0 ? (kvp.Value.IntDaysSum / d) : 0,
                    AvgExternalDays = kvp.Value.DoneWithReportCount > 0 ? (kvp.Value.ExtDaysSum / d) : 0,
                    AvgSentCount = kvp.Value.DoneWithReportCount > 0 ? ((double)kvp.Value.SentCountSum / d) : 0,
                    PrevDoneCount = prevDone,
                    TrendText = trendText,
                    TrendColor = trendColor
                });
            }

            PerformanceListView.ItemsSource = perfItems.OrderByDescending(p => p.DoneCount).ToList();

            // Scan orphans
            _orphans = _healthService.FindOrphans(tasks, _viewModel.IsAdmin);
            int missingCount = _orphans.Count(o => o.IssueType == "missing_folder" || o.IssueType == "orphan_folder");
            if (missingCount > 0 && _viewModel.IsAdmin)
            {
                OrphanButton.Visibility = Visibility.Visible;
                OrphanButtonText.Text = $"Hồ sơ lỗi ({missingCount})";
            }
            else
            {
                OrphanButton.Visibility = Visibility.Collapsed;
            }
        }

        private class UserPerformanceData
        {
            public int DoneCount { get; set; }
            public int PrevDoneCount { get; set; }
            public int PendingCount { get; set; }
            public double IntDaysSum { get; set; }
            public double ExtDaysSum { get; set; }
            public int SentCountSum { get; set; }
            public int DoneWithReportCount { get; set; }
        }

        private async void OnOrphanButtonClick(object sender, RoutedEventArgs e)
        {
            if (_viewModel == null) return;

            var dialog = new OrphanTaskDialog(
                _orphans,
                onRecycle: orphan => OpenRecycleBin(orphan),
                onRecreate: orphan => RecreateFolder(orphan),
                onDelete: async orphan => await DeleteOrphanTask(orphan),
                onRecreateTask: async orphan => await RecreateOrphanTask(orphan)
            );
            dialog.XamlRoot = this.XamlRoot;
            await dialog.ShowAsync();
            RefreshData();
        }

        private void OpenRecycleBin(OrphanTaskInfo orphan)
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
            Process.Start(new ProcessStartInfo { FileName = url, UseShellExecute = true });
        }

        private void RecreateFolder(OrphanTaskInfo orphan)
        {
            TaskHealthService.RecreateFolder(orphan.FolderPath);
            RefreshData();
        }
        private async Task<bool> DeleteOrphanTask(OrphanTaskInfo orphan)
        {
            if (_viewModel?.TaskService == null) return false;

            if (orphan.IssueType == "orphan_folder")
            {
                try
                {
                    if (Directory.Exists(orphan.FolderPath))
                    {
                        await Task.Run(() => Directory.Delete(orphan.FolderPath, true));
                    }
                    return true;
                }
                catch (Exception ex)
                {
                    await ShowErrorDialog("Lỗi xóa thư mục", $"Không thể xóa thư mục trên đĩa: {ex.Message}");
                    return false;
                }
            }

            var (success, _) = await _viewModel.TaskService.DeleteTaskAsync(orphan.Task, deleteFolderPermanently: true);
            return success;
        }

        private async Task<bool> RecreateOrphanTask(OrphanTaskInfo orphan)
        {
            if (_viewModel?.TaskService == null) return false;

            try
            {
                bool success = await _viewModel.TaskService.RecreateTaskFromOrphanAsync(
                    orphan.Task.Year,
                    orphan.Task.Folder,
                    orphan.Task.IsPrivate,
                    orphan.Task.TargetUser ?? ""
                );
                return success;
            }
            catch (Exception ex)
            {
                await ShowErrorDialog("Lỗi khôi phục hồ sơ", $"Không thể khôi phục hồ sơ từ thư mục mồ côi: {ex.Message}");
                return false;
            }
        }

        private void RefreshButton_Click(object sender, RoutedEventArgs e)
        {
            RefreshData();
        }

        private bool _isExportingWeekly = false;

        private async void ExportWeeklyReportButton_Click(object sender, RoutedEventArgs e)
        {
            if (_viewModel?.TaskService == null) return;
            if (_isExportingWeekly) return;

            var button = sender as Button;
            if (button != null) button.IsEnabled = false;
            _isExportingWeekly = true;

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

                // Đọc và deserialize tasks.json
                List<TaskItem> allTasks;
                try
                {
                    string jsonString = await System.IO.File.ReadAllTextAsync(jsonPath);
                    var options = new System.Text.Json.JsonSerializerOptions
                    {
                        PropertyNameCaseInsensitive = true,
                        NumberHandling = System.Text.Json.Serialization.JsonNumberHandling.AllowReadingFromString
                    };
                    allTasks = System.Text.Json.JsonSerializer.Deserialize<List<TaskItem>>(jsonString, options) ?? new List<TaskItem>();
                }
                catch (Exception ex)
                {
                    await ShowErrorDialog("Lỗi đọc dữ liệu", $"Không thể đọc dữ liệu từ tasks.json:\n{ex.Message}");
                    return;
                }

                // Tính ngày bắt đầu tuần này (Thứ Hai)
                DateTime today = DateTime.Today;
                int diffToMonday = (7 + (today.DayOfWeek - DayOfWeek.Monday)) % 7;
                DateTime startWeek = today.AddDays(-diffToMonday).Date;

                // Hàm check active tuần này tương tự Python
                bool IsActiveThisWeek(TaskItem task)
                {
                    if (task.FinalReport != null && task.FinalReport.Count > 0)
                    {
                        task.FinalReport.TryGetValue("final_report_date", out var repStr);
                        task.FinalReport.TryGetValue("completion_date", out var compStr);

                        var reportDate = ParseDate(repStr);
                        var completionDate = ParseDate(compStr);

                        if ((reportDate != null && reportDate.Value.Date >= startWeek) ||
                            (completionDate != null && completionDate.Value.Date >= startWeek))
                        {
                            return true;
                        }
                        return false;
                    }

                    var sd = ParseDate(task.StartDate);
                    if (sd != null && sd.Value.Date >= startWeek) return true;
                    if (task.Status == "doing" || task.Status == "sent") return true;

                    return false;
                }

                var weeklyTasks = allTasks.Where(IsActiveThisWeek).ToList();
                if (weeklyTasks.Count == 0)
                {
                    await ShowErrorDialog("Thông báo", "Không có hồ sơ nào hoạt động trong tuần này để xuất báo cáo.");
                    return;
                }

                // Sắp xếp tương tự Python: Nhóm theo Lĩnh vực (Dự toán -> Đấu thầu -> Thẩm tra) rồi đến ID giảm dần
                int GetCategoryWeight(string? category)
                {
                    if (category == "du_toan") return 1;
                    if (category == "dau_thau") return 2;
                    return 3; // "tham_tra" hoặc mặc định khác
                }

                weeklyTasks = weeklyTasks
                    .OrderBy(t => GetCategoryWeight(t.Category))
                    .ThenByDescending(t => t.Id)
                    .ToList();

                string outputFilename = System.IO.Path.Combine(rootFolder, $"Năm {currentYear}", "TaskApp", "reportTuan.xlsx");

                // Thử xóa file cũ trước
                if (System.IO.File.Exists(outputFilename))
                {
                    try
                    {
                        System.IO.File.Delete(outputFilename);
                    }
                    catch (IOException)
                    {
                        await ShowErrorDialog("FAIL", "File reportTuan.xlsx đang được mở bởi ứng dụng khác (Excel). Vui lòng đóng lại trước khi xuất.");
                        return;
                    }
                }

                // Xuất file Excel bằng ClosedXML (chạy ngầm)
                await Task.Run(() =>
                {
                    using var workbook = new XLWorkbook();
                    var sheet = workbook.Worksheets.Add("Báo cáo chi tiết");

                    // Định nghĩa style cho Header
                    var headerStyle = sheet.Row(1).Style;
                    headerStyle.Font.Bold = true;
                    headerStyle.Font.FontColor = XLColor.White;
                    headerStyle.Fill.BackgroundColor = XLColor.FromHtml("#1F4E78");
                    headerStyle.Alignment.Horizontal = XLAlignmentHorizontalValues.Center;
                    headerStyle.Alignment.Vertical = XLAlignmentVerticalValues.Center;
                    headerStyle.Border.OutsideBorder = XLBorderStyleValues.Thin;
                    headerStyle.Border.InsideBorder = XLBorderStyleValues.Thin;

                    string[] headers = { "STT", "Lĩnh vực", "Chuyên viên", "Nội dung hồ sơ", "Ngày bắt đầu", "Ngày xong", "Đánh giá", "Giải trình tiến độ", "Link Folder" };
                    for (int i = 0; i < headers.Length; i++)
                    {
                        var cell = sheet.Cell(1, i + 1);
                        cell.Value = headers[i];
                        cell.Style.Border.OutsideBorder = XLBorderStyleValues.Thin;
                    }
                    sheet.Row(1).Height = 25;

                    var catMap = new Dictionary<string, string>
                    {
                        { "du_toan", "Dự toán" },
                        { "dau_thau", "Đấu thầu" },
                        { "tham_tra", "Thẩm tra và Khác" }
                    };

                    int row = 2;
                    foreach (var t in weeklyTasks)
                    {
                        var (evalText, explanation, evalBgColor) = CalculateEfficiency(t, today);
                        string catKey = t.Category ?? "tham_tra";
                        catMap.TryGetValue(catKey, out var catName);
                        catName ??= "Thẩm tra và Khác";

                        // Thiết lập màu nền dòng (tô màu xanh nhạt cho nhóm Thẩm tra, nhóm khác nền trắng)
                        string rowBgColor = (catKey == "tham_tra") ? "#E2EFDA" : "#FFFFFF";

                        // Ghi dữ liệu vào ô và định dạng
                        sheet.Cell(row, 1).Value = row - 1;
                        sheet.Cell(row, 2).Value = catName;
                        sheet.Cell(row, 3).Value = GetAuthorDisplayName(t.Author ?? "");
                        sheet.Cell(row, 4).Value = CleanTaskTitle(t.Title ?? "");

                        var dStart = ParseDate(t.StartDate);
                        string? dEndStr = null;
                        if (t.FinalReport != null)
                        {
                            t.FinalReport.TryGetValue("completion_date", out dEndStr);
                        }
                        var dEnd = ParseDate(dEndStr);

                        sheet.Cell(row, 5).Value = dStart != null ? dStart.Value.ToString("dd/MM/yyyy") : "-";
                        sheet.Cell(row, 6).Value = dEnd != null ? dEnd.Value.ToString("dd/MM/yyyy") : "-";

                        // Cột Đánh giá tô màu riêng
                        var evalCell = sheet.Cell(row, 7);
                        evalCell.Value = evalText;
                        evalCell.Style.Font.Bold = true;
                        evalCell.Style.Fill.BackgroundColor = XLColor.FromHtml(evalBgColor);

                        sheet.Cell(row, 8).Value = explanation;

                        // Tạo Link Folder mở Windows Explorer
                        string baseYearPath = System.IO.Path.Combine(rootFolder, $"Năm {currentYear}");
                        string folderName = t.Folder ?? "";
                        if (!string.IsNullOrEmpty(folderName))
                        {
                            string fullLink = System.IO.Path.Combine(baseYearPath, folderName);
                            var linkCell = sheet.Cell(row, 9);
                            linkCell.Value = "Mở thư mục";
                            linkCell.SetHyperlink(new XLHyperlink(fullLink));
                            linkCell.Style.Font.FontColor = XLColor.Blue;
                            linkCell.Style.Font.Underline = XLFontUnderlineValues.Single;
                        }
                        else
                        {
                            sheet.Cell(row, 9).Value = "Không có link";
                        }

                        // Định dạng style chung cho toàn bộ dòng dữ liệu đó
                        for (int col = 1; col <= 9; col++)
                        {
                            var cell = sheet.Cell(row, col);
                            cell.Style.Border.OutsideBorder = XLBorderStyleValues.Thin;
                            cell.Style.Alignment.Vertical = XLAlignmentVerticalValues.Center;
                            cell.Style.Alignment.WrapText = true;
                            if (col != 7) // Tránh đè màu của cột đánh giá
                            {
                                cell.Style.Fill.BackgroundColor = XLColor.FromHtml(rowBgColor);
                            }
                        }

                        sheet.Row(row).Height = 22;
                        row++;
                    }

                    // Căn chỉnh độ rộng cột tương tự python
                    sheet.Column(1).Width = 5;
                    sheet.Column(2).Width = 18;
                    sheet.Column(3).Width = 15;
                    sheet.Column(4).Width = 50;
                    sheet.Column(5).Width = 13;
                    sheet.Column(6).Width = 13;
                    sheet.Column(7).Width = 22;
                    sheet.Column(8).Width = 40;
                    sheet.Column(9).Width = 15;

                    workbook.SaveAs(outputFilename);
                });

                // Hiển thị dialog báo thành công và đề xuất mở file
                ContentDialog successDialog = new()
                {
                    Title = "Xuất thành công",
                    Content = $"Đã xuất báo cáo tuần thành công tại:\n{outputFilename}\nBạn có muốn mở file này không?",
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
                            FileName = outputFilename,
                            UseShellExecute = true
                        });
                    }
                    catch (Exception ex)
                    {
                        await Task.Delay(400);
                        await ShowErrorDialog("Lỗi mở file", ex.Message);
                    }
                }
            }
            catch (Exception ex)
            {
                await ShowErrorDialog("Lỗi hệ thống", ex.Message);
            }
            finally
            {
                _isExportingWeekly = false;
                if (button != null) button.IsEnabled = true;
            }
        }

        private async System.Threading.Tasks.Task ShowErrorDialog(string title, string content)
        {
            var tcs = new System.Threading.Tasks.TaskCompletionSource<bool>();
            this.DispatcherQueue.TryEnqueue(async () =>
            {
                try
                {
                    ContentDialog dialog = new()
                    {
                        Title = title,
                        Content = content,
                        CloseButtonText = "Đóng",
                        XamlRoot = this.XamlRoot
                    };
                    await dialog.ShowAsync();
                    tcs.SetResult(true);
                }
                catch (Exception ex)
                {
                    System.Diagnostics.Debug.WriteLine($"[DashboardPage] ShowErrorDialog Error: {ex.Message}");
                    tcs.SetException(ex);
                }
            });
            await tcs.Task;
        }

        private (string EvalText, string Explanation, string BgColorHtml) CalculateEfficiency(TaskItem task, DateTime today)
        {
            if (task.Status != "done")
            {
                return ("Đang xử lý", "Đang trong tiến độ thực hiện.", "#FFFFFF");
            }

            if (task.FinalReport == null)
            {
                return ("Thiếu dữ liệu", "Chưa xác định ngày bắt đầu.", "#FFFFFF");
            }

            task.FinalReport.TryGetValue("start_date", out var sdStr);
            if (string.IsNullOrEmpty(sdStr)) sdStr = task.StartDate;

            DateTime? sd = ParseDate(sdStr);
            if (sd == null)
            {
                return ("Thiếu dữ liệu", "Chưa xác định ngày bắt đầu.", "#FFFFFF");
            }

            task.FinalReport.TryGetValue("first_sent_date", out var fsdStr);
            task.FinalReport.TryGetValue("completion_date", out var cpdStr);

            DateTime? fsd = ParseDate(fsdStr);
            DateTime? cpd = ParseDate(cpdStr);
            DateTime ed = cpd ?? today;

            int actualDelta = (ed.Date - sd.Value.Date).Days;
            string resText = "Hoàn thành đúng hạn";
            string resColor = "#E2EFDA";
            string explanation = "Hoàn thành trong thời gian quy định.";

            if (actualDelta > 3)
            {
                if (fsd != null && (fsd.Value.Date - sd.Value.Date).Days + 1 <= 3)
                {
                    explanation = "Thời gian xử lý thực tế phù hợp (có chờ bổ sung hồ sơ).";
                }
                else
                {
                    resText = $"Trễ hạn ({actualDelta - 3} ngày)";
                    resColor = "#FFC7CE";
                    explanation = "Hồ sơ phức tạp, cần nhiều thời gian đối chiếu quy chuẩn kỹ thuật.";
                }
            }

            return (resText, explanation, resColor);
        }

        private string CleanTaskTitle(string text)
        {
            if (string.IsNullOrWhiteSpace(text)) return "";
            text = text.Replace("\n", " ").Replace("\r", "").Trim();

            var replacements = new Dictionary<string, string>
            {
                { @"\bKQLCNT\b", "kết quả lựa chọn nhà thầu" },
                { @"\bKHLCNT\b", "kế hoạch lựa chọn nhà thầu" },
                { @"\bKQLC\b", "kết quả lựa chọn nhà thầu" },
                { @"\bE-HSMT\b", "hồ sơ mời thầu qua mạng" },
                { @"\bHSMT\b", "hồ sơ mời thầu" },
                { @"\bQTMT\b", "quan trắc môi trường" },
                { @"\bATTT\b", "an toàn thông tin" },
                { @"\bSCTD\b", "sự cố tràn dầu" },
                { @"\bSCMT\b", "sự cố môi trường" },
                { @"\bTHC\b", "thu hồi chì" },
                { @"\bTD\b", "tràn dầu" },
                { @"\bBCNCKT\b", "báo cáo nghiên cứu khả thi" },
                { @"\bSCL\b", "sửa chữa lớn" },
                { @"\bSCTX\b", "sửa chữa thường xuyên" },
                { @"\bCBCNV\b", "cán bộ công nhân viên" },
                { @"\bNM\b", "nhà máy" },
                { @"\bNMNĐ\b", "nhà máy nhiệt điện" },
                { @"\bVTSCTX\b", "vật tư sửa chữa thường xuyên" }
            };

            foreach (var r in replacements)
            {
                text = Regex.Replace(text, r.Key, r.Value, RegexOptions.IgnoreCase);
            }

            text = Regex.Replace(text, @"^(Re:\s*|V/v\s*)", "", RegexOptions.IgnoreCase).Trim();

            string checkPrefix = text.ToLower();
            string[] allowedPrefixes = { "thẩm định", "thẩm tra", "thực hiện" };
            bool hasAllowed = false;
            foreach (var prefix in allowedPrefixes)
            {
                if (checkPrefix.StartsWith(prefix))
                {
                    hasAllowed = true;
                    break;
                }
            }

            if (!hasAllowed)
            {
                text = "Thẩm định " + text;
            }

            if (text.Length > 0)
            {
                text = char.ToUpper(text[0]) + text.Substring(1);
            }

            return text;
        }

        private string GetAuthorDisplayName(string author)
        {
            if (string.IsNullOrWhiteSpace(author)) return "";
            var map = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
            {
                { "Admins", "Chị Chi" },
                { "hieuna_3", "Anh Hiếu" },
                { "tuank", "Tuấn Kiệt" }
            };
            return map.TryGetValue(author, out var displayName) ? displayName : author;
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
                        // Nạp lại toàn bộ dữ liệu để tính toán lại CalculatedLocalPath dưới vai trò Admin
                        await _viewModel.LoadTasksAsync();

                        var successDialog = new ContentDialog
                        {
                            Title = "Thành công",
                            Content = "Đã kích hoạt quyền Trưởng phòng (Admin) cho phiên chạy này.",
                            CloseButtonText = "Đóng",
                            XamlRoot = this.XamlRoot
                        };
                        await successDialog.ShowAsync();
                        RefreshData();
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
    }
}
