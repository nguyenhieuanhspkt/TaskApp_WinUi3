using System;
using System.Collections.Generic;
using System.Net.Http;
using System.Net.Http.Json; // Giữ nguyên thư viện mở rộng
using System.Text.Json;     // Thêm thư viện này để cấu hình Đọc Json
using System.Threading.Tasks;
using TaskApp_WinUI3.Models;

namespace TaskApp_WinUI3.Services
{
    public class ApiService
    {
        private static readonly HttpClient _httpClient = new HttpClient();
        private const string BaseUrl = "http://localhost:8000/api/tasks";

        public async Task<List<TaskItem>> GetTasksAsync()
        {
            try
            {
                // CẤU HÌNH GỐC: Ép hệ thống đọc Json thông minh, tự động map từ snake_case (Python) sang PascalCase (C#)
                var options = new JsonSerializerOptions
                {
                    PropertyNameCaseInsensitive = true, // Không phân biệt chữ Hoa - chữ Thường
                    PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower // Ép đọc chuẩn gạch dưới chữ thường của Python!
                };

                // Gọi API truyền kèm bộ cấu hình thông minh vào cuối hàm
                var response = await _httpClient.GetFromJsonAsync<List<TaskItem>>(BaseUrl, options);
                return response ?? new List<TaskItem>();
            }
            catch (Exception)
            {
                // Nếu server FastAPI chưa bật, trả về danh sách rỗng để tránh sập app trạm
                return new List<TaskItem>();
            }
        }
    }
}