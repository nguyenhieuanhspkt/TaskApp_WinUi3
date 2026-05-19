using Microsoft.UI.Xaml;
using TaskApp_WinUI3.Views;

namespace TaskApp_WinUI3
{
    public sealed partial class MainWindow : Window
    {
        public MainWindow()
        {
            this.InitializeComponent();

            // Đăng ký sự kiện: Khi nào cửa sổ kích hoạt lên màn hình xong (Activated)
            // thì mới ra lệnh nạp trang danh sách gói thầu vào.
            this.Activated += MainWindow_Activated;
        }

        private void MainWindow_Activated(object sender, WindowActivatedEventArgs target)
        {
            // Hủy đăng ký ngay lập tức để hàm này chỉ chạy DUY NHẤT một lần khi mở app
            this.Activated -= MainWindow_Activated;

            // Tiến hành nạp trang TaskListPage lên một cách an toàn, không sợ bị crash luồng
            if (RootFrame != null)
            {
                RootFrame.Navigate(typeof(TaskListPage));
            }
        }
    }
}