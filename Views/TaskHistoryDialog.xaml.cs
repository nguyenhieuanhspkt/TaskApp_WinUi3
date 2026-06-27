using Microsoft.UI.Xaml.Controls;
using System.Collections.Generic;
using TaskApp_WinUI3.Models;

namespace TaskApp_WinUI3.Views
{
    public sealed partial class TaskHistoryDialog : ContentDialog
    {
        public TaskHistoryDialog(TaskItem task, List<string> history)
        {
            InitializeComponent();
            TitleText.Text = $"Lịch sử: {task.Title}";
            InfoText.Text = $"Hồ sơ #{task.Id} - {task.Folder} - {task.Author}";
            HistoryList.ItemsSource = history ?? new List<string>();
        }
    }
}
