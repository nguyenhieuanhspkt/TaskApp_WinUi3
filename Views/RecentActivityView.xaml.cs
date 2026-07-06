using System;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using TaskApp_WinUI3.ViewModels;
using TaskApp_WinUI3.Services;
using TaskApp_WinUI3.Models;

namespace TaskApp_WinUI3.Views
{
    public sealed partial class RecentActivityView : Page
    {
        public RecentActivityViewModel ViewModel { get; }
        private GraphApiService? _graphApi;
        private TaskListViewModel? _mainViewModel;

        public RecentActivityView()
        {
            this.InitializeComponent();
            ViewModel = new RecentActivityViewModel();
        }

        protected override void OnNavigatedTo(Microsoft.UI.Xaml.Navigation.NavigationEventArgs e)
        {
            base.OnNavigatedTo(e);
            if (e.Parameter is TaskListViewModel mainViewModel)
            {
                _mainViewModel = mainViewModel;
                IntPtr hWnd = System.Diagnostics.Process.GetCurrentProcess().MainWindowHandle;
                _graphApi = new GraphApiService(hWnd);
                ViewModel.Initialize(mainViewModel.ApiService, _graphApi);

                // Gán callback báo trạng thái lên status bar của page chính
                ViewModel.ReportStatus = (text, busy) => _mainViewModel?.SetStatus(text, busy);

                // Gán callback hiển thị lỗi từ code-behind (có UI context)
                ViewModel.ShowErrorAsync = async (title, message) =>
                {
                    var dialog = new ContentDialog
                    {
                        Title = title,
                        Content = message,
                        CloseButtonText = "Đóng",
                        XamlRoot = this.XamlRoot
                    };
                    await dialog.ShowAsync();
                };
            }
        }

        private void OnActivityItemTapped(object sender, TappedRoutedEventArgs e)
        {
            if (sender is Border border && border.Tag is ActivityModel activity)
            {
                _ = ViewModel.OpenActivityFolderAsync(activity);
                e.Handled = true;
            }
        }

        private void OnOpenFolderClick(object sender, RoutedEventArgs e)
        {
            if (sender is Button button && button.Tag is ActivityModel activity)
            {
                _ = ViewModel.OpenActivityFolderAsync(activity);
            }
        }

        private void OnSwitchToEmailClick(object sender, RoutedEventArgs e)
        {
            if (this.Frame != null)
                this.Frame.Navigate(typeof(EmailView), _mainViewModel);
        }
    }
}
