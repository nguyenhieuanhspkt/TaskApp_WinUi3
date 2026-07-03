using Microsoft.UI.Xaml.Controls;
using TaskApp_WinUI3.Helpers;
using TaskApp_WinUI3.Models;
using TaskApp_WinUI3.Services;

namespace TaskApp_WinUI3.Views
{
    public sealed partial class RequestAccessDialog : ContentDialog
    {
        private readonly PermissionRequestService _service;
        private readonly string _taskFolder;
        private readonly int _taskYear;
        private readonly bool _isPrivate;

        public RequestAccessDialog(TaskItem task)
        {
            InitializeComponent();

            _taskFolder = task.Folder;
            _taskYear = task.Year;
            _isPrivate = task.IsActuallyPrivate;
            _service = new PermissionRequestService(ConfigLoader.CurrentUser);

            FolderText.Text = $"📁 {task.Folder} (Năm {task.Year})";
            TypeText.Text = $"Loại: {(task.IsActuallyPrivate ? "Riêng tư" : "Công khai")}";

            string ownerName = task.IsActuallyPrivate ? "hoangbh" : "hieuna";
            string owner = ConfigLoader.GetFolderSuffix(ownerName);
            string? email = ConfigLoader.GetEmailForUser(owner);
            OwnerText.Text = $"Chủ sở hữu: {owner} ({email ?? "N/A"})";
            PrimaryButtonClick += OnPrimaryButtonClick;
        }

        private async void OnPrimaryButtonClick(ContentDialog sender, ContentDialogButtonClickEventArgs args)
        {
            args.Cancel = true;
            _service.AddRequest(_taskFolder, _taskYear, _isPrivate);
            PrimaryButtonText = "Đã gửi ✓";
            IsPrimaryButtonEnabled = false;
            ResultText.Text = "Đã gửi yêu cầu, chờ chủ sở hữu phê duyệt.";
            ResultText.Visibility = Microsoft.UI.Xaml.Visibility.Visible;
            await System.Threading.Tasks.Task.Delay(1500);
            Hide();
        }
    }
}
