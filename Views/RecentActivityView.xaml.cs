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
                IntPtr hWnd = System.Diagnostics.Process.GetCurrentProcess().MainWindowHandle;
                _graphApi = new GraphApiService(hWnd);
                ViewModel.Initialize(mainViewModel.ApiService, _graphApi);
            }
        }

        private void OnActivityItemTapped(object sender, TappedRoutedEventArgs e)
        {
            // Bỏ qua nếu tap từ Button (Button Click đã xử lý riêng)
            if (e.OriginalSource is Button) return;

            if (sender is FrameworkElement element && element.DataContext is ActivityModel activity)
            {
                _ = ViewModel.OpenActivityFolderAsync(activity);
                e.Handled = true;
            }
        }

        private void OnOpenFolderClick(object sender, RoutedEventArgs e)
        {
            if (sender is FrameworkElement element && element.DataContext is ActivityModel activity)
            {
                _ = ViewModel.OpenActivityFolderAsync(activity);
            }
        }
    }
}
