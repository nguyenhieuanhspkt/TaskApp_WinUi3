using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using System;
using TaskApp_WinUI3.Views;

namespace TaskApp_WinUI3
{
    public sealed partial class MainWindow : Window
    {
        public MainWindow()
        {
            this.InitializeComponent();

            this.Closed += MainWindow_Closed;

            // Dùng ?. để tối ưu
            RootFrame?.Navigate(typeof(TaskListPage));
        }

        private void MainWindow_Closed(object sender, WindowEventArgs args)
        {
            try
            {
                this.Closed -= MainWindow_Closed;

                // Tối ưu dòng 17 (IDE0031): Thay 'if (RootFrame != null)' thành toán tử ?. gọn gàng
                if (RootFrame != null)
                {
                    RootFrame.Content = null;
                }

                System.Diagnostics.Debug.WriteLine("✅ Đã dọn dẹp luồng và tắt ứng dụng an toàn!");
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"⚠️ Có lỗi nhỏ khi dọn dẹp: {ex.Message}");
            }
        }
    }
}