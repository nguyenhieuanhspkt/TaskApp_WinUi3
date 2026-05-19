using System;

namespace TaskApp_WinUI3.Models
{
    public class TaskItem
    {
        public int Id { get; set; }
        public string TenGoiThau { get; set; } = string.Empty;
        public string DuAn { get; set; } = string.Empty;
        public string TrangThai { get; set; } = string.Empty;
        public string ThuMucCon { get; set; } = string.Empty; // Lưu cái đuôi dạng: \SCTX_2026\Dot_4_S3\
    }
}