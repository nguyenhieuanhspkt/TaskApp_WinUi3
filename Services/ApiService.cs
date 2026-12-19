using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using TaskApp_WinUI3.Helpers;
using TaskApp_WinUI3.Models;

namespace TaskApp_WinUI3.Services
{
    public class ApiService
    {
        private readonly NasDataService _nas;

        private List<TaskItem>? _tasksCache;
        private DateTime _cacheTimestamp = DateTime.MinValue;
        private static readonly TimeSpan CacheDuration = TimeSpan.FromSeconds(30);
        private readonly Dictionary<int, int> _maxIdCache = new(); // year → maxId

        public NasSource CurrentNasSource { get; private set; } = NasSource.None;
        public string DataSourceLabel { get; private set; } = string.Empty;
        public string? LastFolderError { get; set; }

        public ApiService(NasDataService nas)
        {
            _nas = nas;
        }

        public void ClearFolderError()
        {
            LastFolderError = null;
        }

        public void InvalidateCache()
        {
            _tasksCache = null;
            _cacheTimestamp = DateTime.MinValue;
        }

        public int[] GetAvailableYears()
        {
            if (_tasksCache != null && _tasksCache.Count > 0)
            {
                return _tasksCache.Select(t => t.Year).Where(y => y > 0).Distinct().OrderByDescending(y => y).ToArray();
            }

            string? root = GetOneDriveRootPath();
            if (string.IsNullOrEmpty(root) || !Directory.Exists(root))
                return [DateTime.Now.Year];

            var years = new List<int>();
            foreach (string dir in Directory.GetDirectories(root))
            {
                string name = Path.GetFileName(dir);
                var match = Regex.Match(name, @"^Năm (\d{4})$");
                if (match.Success && int.TryParse(match.Groups[1].Value, out int year))
                    years.Add(year);
            }
            return years.OrderByDescending(y => y).ToArray();
        }

        /// <summary>Nạp danh sách hồ sơ từ NAS Relay hoặc NAS dự phòng.</summary>
        public async Task<List<TaskItem>> GetTasksAsync()
        {
            if (_tasksCache != null && DateTime.UtcNow - _cacheTimestamp < CacheDuration)
            {
                return _tasksCache;
            }

            if (!_nas.IsConfigured)
            {
                CurrentNasSource = NasSource.None;
                DataSourceLabel = "Chưa cấu hình NAS";
                System.Diagnostics.Debug.WriteLine("[ApiService] Chưa cấu hình NasSharePath / NasBackupPath.");
                return [];
            }

            var result = await _nas.LoadTasksAsync();
            CurrentNasSource = result.Source;
            if (result.Source == NasSource.None)
            {
                DataSourceLabel = "Không có dữ liệu NAS";
                System.Diagnostics.Debug.WriteLine($"[ApiService] NAS không khả dụng: {result.Message}");
                return [];
            }

            foreach (var t in result.Tasks)
            {
                if (t.Id > _maxIdCache.GetValueOrDefault(t.Year, 0))
                    _maxIdCache[t.Year] = t.Id;
            }

            _tasksCache = result.Tasks;
            _cacheTimestamp = DateTime.UtcNow;
            DataSourceLabel = result.Message;
            System.Diagnostics.Debug.WriteLine($"[ApiService] Đã nạp {result.Tasks.Count} hồ sơ từ {result.Message}");
            return _tasksCache;
        }

        public async Task<bool> CreateTaskAsync(TaskItem task)
        {
            try
            {
                bool ok = await _nas.InsertTaskAsync(task);
                if (ok) InvalidateCache();
                return ok;
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"[ApiService] Lỗi tạo Task qua NAS Relay: {ex.Message}");
                return false;
            }
        }

        public async Task<bool> UpdateTaskAsync(TaskItem task)
        {
            try
            {
                bool ok = await _nas.UpdateTaskAsync(task);
                if (ok) InvalidateCache();
                return ok;
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"[ApiService] Lỗi cập nhật Task qua NAS Relay: {ex.Message}");
                return false;
            }
        }

        public async Task<bool> DeleteTaskAsync(TaskItem task)
        {
            try
            {
                bool ok = await _nas.DeleteTaskAsync(task.Year, task.Id);
                if (ok) InvalidateCache();
                return ok;
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"[ApiService] Lỗi xóa Task qua NAS Relay: {ex.Message}");
                return false;
            }
        }

        private string? GetOneDriveRootPath()
        {
            string? oneDriveRoot = null;
            try
            {
                var (_, userSettings) = SettingsService.LoadSettings();
                if (!string.IsNullOrEmpty(userSettings.LocalRootPath) && Directory.Exists(userSettings.LocalRootPath))
                {
                    oneDriveRoot = userSettings.LocalRootPath;
                }
            }
            catch { }

            if (string.IsNullOrEmpty(oneDriveRoot))
            {
                oneDriveRoot = ConfigLoader.GetPathForCurrentUser();
            }
            return oneDriveRoot;
        }

        // ──────────────────────────────────────────────
        // Folder operations (physical local folders)
        // ──────────────────────────────────────────────

        public string CreateTaskFolder(string folderName, int year, string? customRoot = null)
        {
            string? root = customRoot ?? GetOneDriveRootPath();
            if (string.IsNullOrEmpty(root)) return string.Empty;

            string path = customRoot != null
                ? Path.Combine(customRoot, folderName)
                : Path.Combine(root, $"Năm {year}", folderName);
            Directory.CreateDirectory(path);
            System.Diagnostics.Debug.WriteLine($"[ApiService] Đã tạo thư mục: {path}");
            return path;
        }

        public string? GetRootPath() => GetOneDriveRootPath();

        public int GetNextTaskId(int year)
        {
            if (!_maxIdCache.TryGetValue(year, out int currentMax))
            {
                currentMax = ScanFoldersForMaxId(year);
                _maxIdCache[year] = currentMax;
            }
            int nextId = currentMax + 1;
            _maxIdCache[year] = nextId;
            return nextId;
        }

        private int ScanFoldersForMaxId(int year)
        {
            string? root = GetOneDriveRootPath();
            if (string.IsNullOrEmpty(root)) return 0;

            int maxId = 0;
            string basePath = Path.Combine(root, $"Năm {year}");
            if (Directory.Exists(basePath))
            {
                foreach (string dir in Directory.GetDirectories(basePath))
                {
                    string name = Path.GetFileName(dir);
                    var match = Regex.Match(name, @"Thẩm định (\d+)");
                    if (match.Success && int.TryParse(match.Groups[1].Value, out int id) && id > maxId)
                        maxId = id;
                }
            }

            var (_, userSettings) = SettingsService.LoadSettings();
            string? privateRoot = userSettings.PrivateRootPath;
            if (!string.IsNullOrEmpty(privateRoot))
            {
                if (ConfigLoader.IsPrivateRootOwner())
                {
                    foreach (string? privateName in ConfigLoader.AllPrivateNames)
                    {
                        string userYearPath = Path.Combine(privateRoot, privateName, $"Năm {year}");
                        if (Directory.Exists(userYearPath))
                        {
                            foreach (string dir in Directory.GetDirectories(userYearPath))
                            {
                                var m = Regex.Match(Path.GetFileName(dir), @"Thẩm định (\d+)");
                                if (m.Success && int.TryParse(m.Groups[1].Value, out int id) && id > maxId)
                                    maxId = id;
                            }
                        }
                    }
                }
                else
                {
                    string privateYearPath = Path.Combine(privateRoot, $"Năm {year}");
                    if (Directory.Exists(privateYearPath))
                    {
                        foreach (string dir in Directory.GetDirectories(privateYearPath))
                        {
                            var m = Regex.Match(Path.GetFileName(dir), @"Thẩm định (\d+)");
                            if (m.Success && int.TryParse(m.Groups[1].Value, out int id) && id > maxId)
                                maxId = id;
                        }
                    }
                }
            }

            return maxId;
        }

        public string ClaimDeletedFolder(int year, string? customRoot = null)
        {
            string? root = customRoot ?? GetOneDriveRootPath();
            if (string.IsNullOrEmpty(root)) return string.Empty;

            string basePath = customRoot != null ? customRoot : Path.Combine(root, $"Năm {year}");
            if (!Directory.Exists(basePath)) return string.Empty;

            foreach (string dir in Directory.GetDirectories(basePath))
            {
                string name = Path.GetFileName(dir);
                if (!name.EndsWith("_đã xóa", StringComparison.OrdinalIgnoreCase)) continue;

                if (!IsFolderReallyEmpty(dir)) continue;

                string cleanName = name.Replace("_đã xóa", "");
                try
                {
                    Directory.Move(dir, Path.Combine(basePath, cleanName));
                    System.Diagnostics.Debug.WriteLine($"[ApiService] Đã khôi phục folder '{name}' -> '{cleanName}'");
                    return cleanName;
                }
                catch (Exception ex)
                {
                    System.Diagnostics.Debug.WriteLine($"[ApiService] Lỗi khôi phục folder '{name}': {ex.Message}");
                }
            }
            return string.Empty;
        }

        public bool MarkFolderDeleted(TaskItem task)
        {
            string? root = GetOneDriveRootPath();
            if (string.IsNullOrEmpty(root))
            {
                LastFolderError = "Đường dẫn thư mục cục bộ trống hoặc chưa được cấu hình.";
                return false;
            }

            string oldPath;
            if (task.IsPrivate && !string.IsNullOrEmpty(task.TargetUser))
            {
                var (_, userSettings) = SettingsService.LoadSettings();
                string? privateRoot = userSettings.PrivateRootPath;
                if (string.IsNullOrEmpty(privateRoot))
                {
                    LastFolderError = "Không tìm thấy cấu hình thư mục Private cho hồ sơ mật.";
                    return false;
                }
                oldPath = ConfigLoader.BuildPrivateTaskPath(privateRoot, task.Year, task.Folder, task.TargetUser)
                          ?? Path.Combine(privateRoot, $"Năm {task.Year}", task.Folder);
            }
            else
            {
                oldPath = Path.Combine(root, $"Năm {task.Year}", task.Folder);
            }

            string deletedPath = oldPath + "_đã xóa";
            if (Directory.Exists(deletedPath)) return true;
            if (!Directory.Exists(oldPath))
            {
                LastFolderError = $"Không tìm thấy thư mục của hồ sơ trên ổ đĩa: {oldPath}";
                return false;
            }

            try
            {
                Directory.Move(oldPath, deletedPath);
                return true;
            }
            catch (Exception ex)
            {
                LastFolderError = ex.Message;
                return false;
            }
        }

        public bool DeleteFolderPermanently(TaskItem task)
        {
            string? root = GetOneDriveRootPath();
            if (string.IsNullOrEmpty(root))
            {
                LastFolderError = "Đường dẫn thư mục cục bộ trống hoặc chưa được cấu hình.";
                return false;
            }

            string oldPath;
            if (task.IsPrivate && !string.IsNullOrEmpty(task.TargetUser))
            {
                var (_, userSettings) = SettingsService.LoadSettings();
                string? privateRoot = userSettings.PrivateRootPath;
                if (string.IsNullOrEmpty(privateRoot))
                {
                    LastFolderError = "Không tìm thấy cấu hình thư mục Private cho hồ sơ mật.";
                    return false;
                }
                oldPath = ConfigLoader.BuildPrivateTaskPath(privateRoot, task.Year, task.Folder, task.TargetUser)
                          ?? Path.Combine(privateRoot, $"Năm {task.Year}", task.Folder);
            }
            else
            {
                oldPath = Path.Combine(root, $"Năm {task.Year}", task.Folder);
            }

            if (!Directory.Exists(oldPath)) return true;

            try
            {
                DeleteDirectoryRobust(oldPath);
                return true;
            }
            catch (Exception ex)
            {
                LastFolderError = ex.Message;
                return false;
            }
        }

        private static void DeleteDirectoryRobust(string targetDir)
        {
            if (!Directory.Exists(targetDir)) return;

            foreach (string file in Directory.GetFiles(targetDir))
            {
                File.SetAttributes(file, FileAttributes.Normal);
                File.Delete(file);
            }

            foreach (string dir in Directory.GetDirectories(targetDir))
            {
                DeleteDirectoryRobust(dir);
            }

            File.SetAttributes(targetDir, FileAttributes.Normal);

            int retries = 3;
            while (retries > 0)
            {
                try
                {
                    Directory.Delete(targetDir, false);
                    return;
                }
                catch (IOException)
                {
                    retries--;
                    if (retries == 0) throw;
                    System.Threading.Thread.Sleep(100);
                }
            }
        }

        private static bool IsFolderReallyEmpty(string folderPath)
        {
            if (!Directory.Exists(folderPath)) return true;
            var files = Directory.GetFiles(folderPath)
                .Select(Path.GetFileName)
                .Where(f => f != ".DS_Store" && f != "Thumbs.db" && f != "desktop.ini");
            var dirs = Directory.GetDirectories(folderPath).Select(Path.GetFileName);
            return !files.Any() && !dirs.Any();
        }
    }
}
