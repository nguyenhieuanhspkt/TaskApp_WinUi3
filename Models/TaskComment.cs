using System;
namespace TaskApp_WinUI3.Models
{
    public class TaskComment {
        public int Id { get; set; } 
        public int TaskId { get; set; }
        public string NoiDung { get; set; } = string.Empty;
        public DateTime CreatedAt { get; set; } 
    }
    
}
