using Microsoft.UI.Xaml.Controls;
using TaskApp_WinUI3.ViewModels;

namespace TaskApp_WinUI3.Views
{
    public sealed partial class RecentActivityView : Page
    {
        public RecentActivityViewModel ViewModel { get; }

        public RecentActivityView()
        {
            this.InitializeComponent();
            ViewModel = new RecentActivityViewModel();
        }
    }
}
