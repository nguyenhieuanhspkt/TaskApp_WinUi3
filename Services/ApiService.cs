using System;
using System.Collections.Generic;
using System.Net.Http;
using System.Net.Http.Json;
using System.Threading.Tasks;
using TaskApp_WinUI3.Models;

namespace TaskApp_WinUI3.Services
{
    public class ApiService
    {
        private readonly HttpClient _httpClient;
        private const string BaseUrl = "http://127.0.0.1:8000";

        public ApiService()
        {
            _httpClient = new HttpClient();
        }

        /// <summary>
        /// Hàm bốc toàn bộ dữ liệu gói thầu Tổ Thẩm Định từ SQLite Backend
        /// </summary>
        public async Task<List<TaskItem>> GetTasksAsync()
        {
            try
            {
                string url = $"{BaseUrl}/api/tasks";

                var response = await _httpClient.GetFromJsonAsync<List<TaskItem>>(url);

                // Thay thế cụm rườm rà cũ bằng [] (Dòng 33)
                return response ?? [];
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"❌ Lỗi ApiService không gọi được Backend: {ex.Message}");
                // Thay thế cụm rườm rà cũ bằng [] (Dòng 39)
                return [];
            }
        }
    }
}