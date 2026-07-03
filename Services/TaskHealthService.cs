using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using TaskApp_WinUI3.Helpers;
using TaskApp_WinUI3.Models;

namespace TaskApp_WinUI3.Services
{
    public class TaskHealthService
    {
        public List<OrphanTaskInfo> FindOrphans(List<TaskItem> allTasks, bool isAdmin)
        {
            var orphans = new List<OrphanTaskInfo>();

            // Lấy localRootPath và privateRootPath tự động từ SettingsService
            string? localRootPath = null;
            string? privateRootPath = null;
            try
            {
                var (_, userSettings) = SettingsService.LoadSettings();
                localRootPath = userSettings.LocalRootPath;
                privateRootPath = userSettings.PrivateRootPath;
            }
            catch { }

            // 1. Quét lỗi từ phía danh sách Task (Thiếu folder vật lý)
            foreach (var task in allTasks)
            {
                // Nếu là hồ sơ mật, chỉ kiểm tra lỗi folder nếu nó thuộc về chính người dùng hiện tại
                if (task.IsPrivate)
                {
                    string currentUser = ConfigLoader.CurrentUser;
                    string userSuffix = ConfigLoader.GetFolderSuffix(currentUser);
                    bool isMine = string.Equals(task.Author, userSuffix, StringComparison.OrdinalIgnoreCase) ||
                                  string.Equals(task.TargetUser, userSuffix, StringComparison.OrdinalIgnoreCase) ||
                                  string.Equals(task.Author, currentUser, StringComparison.OrdinalIgnoreCase) ||
                                  string.Equals(task.TargetUser, currentUser, StringComparison.OrdinalIgnoreCase);

                    if (!isMine)
                        continue;
                }

                string path = task.CalculatedLocalPath ?? "";

                if (string.IsNullOrEmpty(path))
                {
                    orphans.Add(new OrphanTaskInfo
                    {
                        Task = task,
                        IssueType = "no_access",
                        IssueLabel = "Không có quyền truy cập",
                        FolderPath = ""
                    });
                    continue;
                }

                if (!Directory.Exists(path))
                {
                    string parentUrl = BuildParentFolderUrl(task);
                    orphans.Add(new OrphanTaskInfo
                    {
                        Task = task,
                        IssueType = "missing_folder",
                        IssueLabel = $"Thiếu thư mục: {path}",
                        FolderPath = path,
                        RecycleBinUrl = parentUrl
                    });
                }
            }

            // 2. Quét lỗi từ phía ổ đĩa (Có folder thường nhưng không có Task)
            if (isAdmin && !string.IsNullOrEmpty(localRootPath) && Directory.Exists(localRootPath))
            {
                try
                {
                    // Quét các thư mục con có tên bắt đầu bằng "Năm "
                    var yearDirs = Directory.GetDirectories(localRootPath)
                        .Where(d => Path.GetFileName(d).StartsWith("Năm ", StringComparison.OrdinalIgnoreCase));

                    foreach (var yearDir in yearDirs)
                    {
                        string yearName = Path.GetFileName(yearDir);
                        int year = 0;
                        var match = Regex.Match(yearName, @"\d+");
                        if (match.Success)
                        {
                            int.TryParse(match.Value, out year);
                        }
                        if (year == 0) continue;

                        // Lấy danh sách các thư mục gói thầu con
                        var taskDirs = Directory.GetDirectories(yearDir);
                        foreach (var taskDir in taskDirs)
                        {
                            string folderName = Path.GetFileName(taskDir);

                            // Bỏ qua folder hệ thống "TaskApp" và các thư mục xóa mềm "_đã xóa"
                            if (folderName.Equals("TaskApp", StringComparison.OrdinalIgnoreCase) ||
                                folderName.EndsWith("_đã xóa", StringComparison.OrdinalIgnoreCase))
                            {
                                continue;
                            }

                            // Kiểm tra xem folderName có tương ứng với trường folder của Task nào trong cùng năm đó không
                            bool hasTask = allTasks.Any(t => t.Year == year && !t.IsPrivate && string.Equals(t.Folder, folderName, StringComparison.OrdinalIgnoreCase));
                            if (!hasTask)
                            {
                                bool isEmpty = IsFolderEmptyLocal(taskDir);
                                string label = isEmpty 
                                    ? $"Thư mục trống thừa trên đĩa (không có hồ sơ liên kết): {taskDir}"
                                    : $"Thư mục CÓ DỮ LIỆU thừa trên đĩa (không có hồ sơ liên kết trong database): {taskDir}";

                                var dummyTask = new TaskItem
                                {
                                    Id = -1,
                                    Year = year,
                                    Title = $"[Thư mục mồ côi trên đĩa] {folderName}",
                                    Folder = folderName,
                                    Author = "Hệ thống",
                                    IsPrivate = false
                                };

                                orphans.Add(new OrphanTaskInfo
                                {
                                    Task = dummyTask,
                                    IssueType = "orphan_folder",
                                    IssueLabel = label,
                                    FolderPath = taskDir,
                                    IsFolderEmpty = isEmpty
                                });
                            }
                        }
                    }
                }
                catch (Exception ex)
                {
                    System.Diagnostics.Debug.WriteLine($"[TaskHealthService] Lỗi quét thư mục mồ côi thường: {ex.Message}");
                }
            }

            // 3. Quét lỗi từ phía ổ đĩa mật (Có folder mật nhưng không có Task mật)
            if (isAdmin && !string.IsNullOrEmpty(privateRootPath) && Directory.Exists(privateRootPath))
            {
                try
                {
                    var privateYearDirs = Directory.GetDirectories(privateRootPath)
                        .Where(d => Path.GetFileName(d).StartsWith("Năm ", StringComparison.OrdinalIgnoreCase));

                    foreach (var yearDir in privateYearDirs)
                    {
                        string yearName = Path.GetFileName(yearDir);
                        int year = 0;
                        var match = Regex.Match(yearName, @"\d+");
                        if (match.Success)
                        {
                            int.TryParse(match.Value, out year);
                        }
                        if (year == 0) continue;

                        // Lấy danh sách các thư mục chuyên viên con (như kietnht, Chinvn, hieuna)
                        var userDirs = Directory.GetDirectories(yearDir);
                        foreach (var userDir in userDirs)
                        {
                            string privateName = Path.GetFileName(userDir);

                            // Lấy danh sách các thư mục gói thầu mật của chuyên viên đó
                            var taskDirs = Directory.GetDirectories(userDir);
                            foreach (var taskDir in taskDirs)
                            {
                                string folderName = Path.GetFileName(taskDir);

                                // Bỏ qua folder hệ thống và folder xóa mềm
                                if (folderName.Equals("TaskApp", StringComparison.OrdinalIgnoreCase) ||
                                    folderName.EndsWith("_đã xóa", StringComparison.OrdinalIgnoreCase))
                                {
                                    continue;
                                }

                                // Kiểm tra xem folderName có tương ứng với Task mật nào trong database cùng năm không
                                bool hasTask = allTasks.Any(t => t.Year == year && t.IsPrivate && string.Equals(t.Folder, folderName, StringComparison.OrdinalIgnoreCase));
                                if (!hasTask)
                                {
                                    bool isEmpty = IsFolderEmptyLocal(taskDir);
                                    string label = isEmpty 
                                        ? $"Thư mục mật trống thừa trên đĩa (không có hồ sơ liên kết): {taskDir}"
                                        : $"Thư mục mật CÓ DỮ LIỆU thừa trên đĩa (không có hồ sơ liên kết trong database): {taskDir}";

                                    var dummyTask = new TaskItem
                                    {
                                        Id = -1,
                                        Year = year,
                                        Title = $"[Thư mục mồ côi MẬT] {folderName} (User: {privateName})",
                                        Folder = folderName,
                                        Author = "Hệ thống",
                                        IsPrivate = true,
                                        TargetUser = privateName
                                    };

                                    orphans.Add(new OrphanTaskInfo
                                    {
                                        Task = dummyTask,
                                        IssueType = "orphan_folder",
                                        IssueLabel = label,
                                        FolderPath = taskDir,
                                        IsFolderEmpty = isEmpty
                                    });
                                }
                            }
                        }
                    }
                }
                catch (Exception ex)
                {
                    System.Diagnostics.Debug.WriteLine($"[TaskHealthService] Lỗi quét thư mục mồ côi mật: {ex.Message}");
                }
            }

            return orphans;
        }

        private static string BuildParentFolderUrl(TaskItem task)
        {
            try
            {
                string? sharedUrl = ConfigLoader.SharedFolderUrl;
                if (string.IsNullOrEmpty(sharedUrl)) return "";
                var uri = new Uri(sharedUrl);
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

                return $"{baseHost}{sitePath}/_layouts/15/recyclebin.aspx";
            }
            catch
            {
                return "";
            }
        }

        public static void RecreateFolder(string path)
        {
            if (!string.IsNullOrEmpty(path))
                Directory.CreateDirectory(path);
        }

        private static bool IsFolderEmptyLocal(string path)
        {
            if (string.IsNullOrEmpty(path) || !Directory.Exists(path)) return true;
            try
            {
                var files = Directory.GetFiles(path)
                    .Select(Path.GetFileName)
                    .Where(f => f != ".DS_Store" && f != "Thumbs.db" && f != "desktop.ini" && !f.StartsWith("~$"));
                if (files.Any()) return false;

                var dirs = Directory.GetDirectories(path);
                foreach (var dir in dirs)
                {
                    var dirInfo = new DirectoryInfo(dir);
                    if ((dirInfo.Attributes & FileAttributes.Hidden) != 0 || (dirInfo.Attributes & FileAttributes.System) != 0)
                        continue;

                    if (!IsFolderEmptyLocal(dir))
                        return false;
                }
                return true;
            }
            catch
            {
                return false;
            }
        }
    }
}
