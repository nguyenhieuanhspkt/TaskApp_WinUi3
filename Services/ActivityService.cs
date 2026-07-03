using System;
using System.Collections.Generic;
using System.Linq;
using System.Net.Http;
using System.Net.Http.Json;
using System.Threading.Tasks;
using TaskApp_WinUI3.Models;

namespace TaskApp_WinUI3.Services
{
    public class ActivityService : IActivityService
    {
        private readonly HttpClient _httpClient;

        private static readonly System.Collections.Generic.HashSet<string> AllowedExtensions = new(
            StringComparer.OrdinalIgnoreCase)
        {
            ".pdf", ".doc", ".docx", ".xls", ".xlsx", ".ppt", ".pptx",
            ".zip", ".rar", ".7z", ".tar", ".gz",
            ".jpg", ".jpeg", ".png", ".gif", ".bmp", ".tiff", ".webp",
            ".txt", ".csv", ".msg", ".eml",
            ".dwg", ".dxf"
        };

        public ActivityService()
        {
            _httpClient = new HttpClient();
            _httpClient.Timeout = TimeSpan.FromSeconds(10);
        }

        public async Task<(List<ActivityModel> Activities, bool IsOffline)> GetRecentActivitiesAsync(
            string hostBaseUrl,
            ApiMode mode,
            List<(string FolderName, int Year, string Author, bool IsPrivate, string TargetUser)> folders,
            GraphApiService? graphApiService = null)
        {
            if (folders == null || folders.Count == 0)
            {
                System.Diagnostics.Debug.WriteLine("[ActivityService] No folders to scan.");
                return (new List<ActivityModel>(), false);
            }

            // STANDALONE MODE → Graph API folder scan
            if (mode == ApiMode.Standalone || string.IsNullOrEmpty(hostBaseUrl))
            {
                System.Diagnostics.Debug.WriteLine($"[ActivityService] Standalone mode. Scanning {folders.Count} folders via Graph API...");

                if (graphApiService == null)
                {
                    System.Diagnostics.Debug.WriteLine("[ActivityService] GraphApiService is null. Fallback to Offline.");
                    return (new List<ActivityModel>(), true);
                }

                try
                {
                    var activities = await graphApiService.GetTaskFolderActivitiesAsync(folders);
                    System.Diagnostics.Debug.WriteLine($"[ActivityService] Graph API folder scan done. Activities: {activities.Count}");
                    return (activities, false);
                }
                catch (Exception ex)
                {
                    System.Diagnostics.Debug.WriteLine($"[ActivityService] Graph API folder scan failed: {ex.Message}. Fallback to Offline.");
                    return (new List<ActivityModel>(), true);
                }
            }

            // LAN HOST/CLIENT MODE → POST folders list to host
            try
            {
                string url = $"{hostBaseUrl.TrimEnd('/')}/api/activities";
                System.Diagnostics.Debug.WriteLine($"[ActivityService] POST to LAN Endpoint: {url} with {folders.Count} folders");

                var payload = folders.Select(f => new
                {
                    folder = f.FolderName,
                    year = f.Year,
                    author = f.Author,
                    is_private = f.IsPrivate,
                    target_user = f.TargetUser
                }).ToList();

                var response = await _httpClient.PostAsJsonAsync(url, payload);
                if (response.IsSuccessStatusCode)
                {
                    var list = await response.Content.ReadFromJsonAsync<List<ActivityModel>>();
                    System.Diagnostics.Debug.WriteLine($"[ActivityService] LAN Response OK. Activities count: {list?.Count ?? 0}");
                    return (list ?? new List<ActivityModel>(), false);
                }
                else
                {
                    System.Diagnostics.Debug.WriteLine($"[ActivityService] LAN Server returned error: {response.StatusCode}. Fallback to Offline.");
                    return (new List<ActivityModel>(), true);
                }
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"[ActivityService] LAN connection failed: {ex.Message}. Fallback to Offline.");
                return (new List<ActivityModel>(), true);
            }
        }

        public async Task<List<ActivityModel>> GetLocalActivitiesAsync(List<TaskItem> tasks)
        {
            var activities = new List<ActivityModel>();
            if (tasks == null || tasks.Count == 0) return activities;

            var limitDate = DateTime.Now.AddDays(-7);
            int currentYear = DateTime.Now.Year;

            await Task.Run(() =>
            {
                foreach (var task in tasks)
                {
                    if (string.IsNullOrEmpty(task.CalculatedLocalPath) || !System.IO.Directory.Exists(task.CalculatedLocalPath))
                        continue;
                    if (task.Status == "done")
                        continue;
                    if (task.Year != currentYear)
                        continue;
                    if (!string.IsNullOrEmpty(task.Folder) && task.Folder.EndsWith("_đã xóa", StringComparison.OrdinalIgnoreCase))
                        continue;

                    try
                    {
                        int fileCount = 0;
                        foreach (string file in System.IO.Directory.EnumerateFiles(
                            task.CalculatedLocalPath, "*.*", System.IO.SearchOption.TopDirectoryOnly))
                        {
                            if (fileCount >= 30) break;
                            fileCount++;

                            var fi = new System.IO.FileInfo(file);
                            if (fi.LastWriteTime < limitDate) continue;

                            string fileName = fi.Name;
                            string ext = System.IO.Path.GetExtension(fileName);
                            if (!AllowedExtensions.Contains(ext))
                                continue;
                            if (fileName.StartsWith("~$"))
                                continue;
                            if ((fi.Attributes & System.IO.FileAttributes.Hidden) != 0 ||
                                (fi.Attributes & System.IO.FileAttributes.System) != 0)
                                continue;

                            string folderName = task.Folder;
                            string relativePath = "";
                            try
                            {
                                string taskParentDir = System.IO.Path.GetDirectoryName(task.CalculatedLocalPath) ?? "";
                                relativePath = System.IO.Path.GetRelativePath(taskParentDir, file);
                            }
                            catch {}

                            string actionDesc = $"đã cập nhật \"{fileName}\"";

                            string currentUser = Helpers.ConfigLoader.CurrentUser;
                            string displayName = Helpers.ConfigLoader.GetDisplayNameForUser(currentUser) ?? currentUser;
                            string initials = Helpers.ConfigLoader.GetInitialsForUser(currentUser) ?? currentUser[..2].ToUpperInvariant();

                            activities.Add(new ActivityModel
                            {
                                Id = fi.FullName,
                                UserName = displayName,
                                UserAvatar = initials,
                                ActionDescription = actionDesc,
                                Timestamp = fi.LastWriteTime,
                                FolderName = folderName,
                                RelativePath = relativePath,
                                FileName = fileName
                            });
                        }
                    }
                    catch (Exception ex)
                    {
                        System.Diagnostics.Debug.WriteLine($"[ActivityService] Lỗi quét thư mục local {task.CalculatedLocalPath}: {ex.Message}");
                    }
                }
            });

            return activities;
        }
    }
}
