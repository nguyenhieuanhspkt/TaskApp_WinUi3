using CommunityToolkit.Mvvm.Input;
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Input;
using TaskApp_WinUI3.Models;
using TaskApp_WinUI3.Services;

namespace TaskApp_WinUI3.ViewModels
{
    public class TaskListViewModel
    {
        private readonly ApiService _apiService = new();

        public List<TaskItem> AllTasks { get; private set; } = new();

        // Dùng { get; } để đảm bảo UI không thể thay thế cả list bằng list mới
        public ObservableCollection<TaskItem> Tasks { get; } = new();

        // Command an toàn hơn với biểu thức Lambda
        public ICommand OpenFolderCommand { get; }

        public TaskListViewModel()
        {
            // Khởi tạo Command với lambda để đảm bảo luôn nhận tham số TaskItem
            OpenFolderCommand = new RelayCommand<TaskItem>(task =>
            {
                if (task != null)
                    FolderService.OpenOneDriveFolder(task);
            });
        }

        public async Task LoadTasksAsync()
        {
            try
            {
                var data = await _apiService.GetTasksAsync();
                AllTasks = new List<TaskItem>(data ?? new List<TaskItem>());
                ApplyFilter("all");
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"[LỖI API] {ex.Message}");
            }
        }

        public void ApplyFilter(string filterType)
        {
            var filtered = filterType switch
            {
                "doing" => AllTasks.Where(t => t.Status == "doing"),
                "sent" => AllTasks.Where(t => t.Status == "sent"),
                "done" => AllTasks.Where(t => t.Status == "done"),
                _ => AllTasks
            };

            Tasks.Clear();
            foreach (var item in filtered)
            {
                Tasks.Add(item);
            }
        }

        // Logic cũ bạn vẫn dùng để gọi nhanh từ code-behind
        public void OpenOneDriveFolder(TaskItem task)
        {
            FolderService.OpenOneDriveFolder(task);
        }
    }
}