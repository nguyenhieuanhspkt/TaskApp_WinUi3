using System;
using Microsoft.UI.Xaml.Controls;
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

        private void OnActivityItemClick(object sender, ItemClickEventArgs e)
        {
            if (e.ClickedItem is ActivityModel activity)
            {
                ViewModel.OpenActivityFolder(activity);
            }
        }
    }
}
