using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using System.Linq;
using TaskApp_WinUI3.ViewModels;

namespace TaskApp_WinUI3.Views
{
    public sealed partial class DashboardPage : Page
    {
        private TaskListViewModel? _viewModel;

        public DashboardPage()
        {
            InitializeComponent();
        }

        public DashboardPage(TaskListViewModel viewModel) : this()
        {
            _viewModel = viewModel;
            RefreshData();
        }

        private void RefreshData()
        {
            if (_viewModel?.AllTasks == null) return;

            var tasks = _viewModel.AllTasks;
            DoingCountText.Text = tasks.Count(t => t.Status == "doing").ToString();
            SentCountText.Text = tasks.Count(t => t.Status == "sent").ToString();
            DoneCountText.Text = tasks.Count(t => t.Status == "done").ToString();
            TotalCountText.Text = $"Tổng số hồ sơ: {tasks.Count}";
            AdminStatusText.Text = $"Admin: {(_viewModel.IsAdmin ? "Có" : "Không")}";
            UserStatusText.Text = $"Người dùng: {(_viewModel.TaskService?.CurrentUser ?? "")}";
        }

        private void RefreshButton_Click(object sender, RoutedEventArgs e)
        {
            RefreshData();
        }
    }
}
