using System;
using System.Collections.Generic;
using System.IO;
using System.Net.Http;
using System.Net.Http.Json;
using System.Text.Json;
using System.Threading.Tasks;
using TaskApp_WinUI3.Models;
using TaskApp_WinUI3.Helpers;

namespace TaskApp_WinUI3.Services
{
    public class ApiService
    {
        private readonly HttpClient _httpClient;
        private const string BaseUrl = "http://127.0.0.1:8000";

        public bool IsOffline { get; private set; }

        public ApiService()
        {
            _httpClient = new HttpClient();
        }

        /// <summary>
        /// Hàm bốc toàn bộ dữ liệu gói thầu Tổ Thẩm Định từ SQLite Backend (Có tự động chuyển đổi sang Offline Mode nếu lỗi kết nối)
        /// </summary>
        public async Task<List<TaskItem>> GetTasksAsync()
        {
            try
            {
                string url = $"{BaseUrl}/api/tasks";

                var response = await _httpClient.GetFromJsonAsync<List<TaskItem>>(url);
                IsOffline = false;

                return response ?? [];
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"⚠️ Lỗi kết nối Backend: {ex.Message}. Tự động chuyển sang chế độ Offline (Load JSON cục bộ từ OneDrive)...");
                IsOffline = true;
                
                // Dự phòng Offline: Đọc dữ liệu trực tiếp từ các file JSON lưu trên OneDrive local
                return LoadTasksFromLocalJson();
            }
        }

        /// <summary>
        /// Đọc trực tiếp các file tasks.json cục bộ và merge dữ liệu (Offline Mode)
        /// </summary>
        private List<TaskItem> LoadTasksFromLocalJson()
        {
            var allTasks = new List<TaskItem>();
            try
            {
                string? oneDriveRoot = null;

                // 1. Thử lấy đường dẫn cục bộ từ SettingsService trước
                try
                {
                    var (_, userSettings) = SettingsService.LoadSettings();
                    if (!string.IsNullOrEmpty(userSettings.LocalRootPath) && Directory.Exists(userSettings.LocalRootPath))
                    {
                        oneDriveRoot = userSettings.LocalRootPath;
                    }
                }
                catch { }

                // 2. Nếu trống hoặc không tồn tại, fallback lấy từ ConfigLoader
                if (string.IsNullOrEmpty(oneDriveRoot))
                {
                    oneDriveRoot = ConfigLoader.GetPathForCurrentUser();
                }

                if (string.IsNullOrEmpty(oneDriveRoot) || !Directory.Exists(oneDriveRoot))
                {
                    System.Diagnostics.Debug.WriteLine("[Offline Mode] Không tìm thấy đường dẫn OneDrive cục bộ hợp lệ để load JSON.");
                    return [];
                }

                // Quét qua các năm
                int[] years = { 2025, 2026 };
                foreach (int year in years)
                {
                    string jsonPath = Path.Combine(oneDriveRoot, $"Năm {year}", "TaskApp", "tasks.json");
                    if (File.Exists(jsonPath))
                    {
                        try
                        {
                            System.Diagnostics.Debug.WriteLine($"[Offline Mode] Đang tải file JSON: {jsonPath}");
                            string jsonString = File.ReadAllText(jsonPath);
                            
                            var options = new JsonSerializerOptions 
                            { 
                                PropertyNameCaseInsensitive = true,
                                NumberHandling = System.Text.Json.Serialization.JsonNumberHandling.AllowReadingFromString
                            };
                            var tasks = JsonSerializer.Deserialize<List<TaskItem>>(jsonString, options);
                            
                            if (tasks != null)
                            {
                                foreach (var t in tasks)
                                {
                                    // Đảm bảo trường Year được gán chuẩn nếu file JSON thiếu
                                    if (t.Year == 0) t.Year = year;
                                }
                                allTasks.AddRange(tasks);
                            }
                        }
                        catch (Exception fileEx)
                        {
                            System.Diagnostics.Debug.WriteLine($"[Offline Mode] Lỗi đọc file JSON năm {year}: {fileEx.Message}");
                        }
                    }
                    else
                    {
                        System.Diagnostics.Debug.WriteLine($"[Offline Mode] Không tìm thấy file JSON tại: {jsonPath}");
                    }
                }

                // Sắp xếp danh sách giống cơ chế của Backend (Năm giảm dần, ID giảm dần)
                allTasks.Sort((a, b) =>
                {
                    int yearCompare = b.Year.CompareTo(a.Year);
                    if (yearCompare != 0) return yearCompare;
                    return b.Id.CompareTo(a.Id);
                });

                System.Diagnostics.Debug.WriteLine($"[Offline Mode] Đã nạp thành công {allTasks.Count} hồ sơ từ JSON cục bộ.");
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"[Offline Mode] Lỗi tổng thể khi load JSON: {ex.Message}");
            }

            return allTasks;
        }
    }
}