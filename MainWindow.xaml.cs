using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using System;
using TaskApp_WinUI3.Views;

namespace TaskApp_WinUI3
{
    public sealed partial class MainWindow : Window
    {
        private readonly Microsoft.UI.Windowing.AppWindow? _appWindow;

        public MainWindow()
        {
            this.InitializeComponent();
            this.Closed += MainWindow_Closed;

            // 1. Lấy Handle (HWND) của cửa sổ hiện tại
            IntPtr hWnd = WinRT.Interop.WindowNative.GetWindowHandle(this);

            // 2. GIẢI PHÁP ĐỘC ĐẮC: Tự map thủ công cấu trúc ID thay vì gọi Win32Interop bị lỗi
            Microsoft.UI.WindowId windowId;
            windowId.Value = (ulong)hWnd; // Ép kiểu Handle thẳng vào Value chuẩn hệ thống Windows

            // 3. Lấy AppWindow điều khiển kích thước khung hình
            _appWindow = Microsoft.UI.Windowing.AppWindow.GetFromWindowId(windowId);

            if (_appWindow != null)
            {
                // ĐÃ SỬA: Tăng chiều rộng lên 500 để danh sách xổ xuống không bị bóp nghẹt, chiều cao 620 cho thoáng
                _appWindow.Resize(new Windows.Graphics.SizeInt32(500, 620));

                if (_appWindow.Presenter is Microsoft.UI.Windowing.OverlappedPresenter presenter)
                {
                    presenter.IsResizable = false;
                    presenter.IsMaximizable = false;
                }
            }

            // Gọi màn hình đăng nhập lên chạy đầu tiên
            RootFrame?.Navigate(typeof(LoginPage));
        }

        private void MainWindow_Closed(object sender, WindowEventArgs args)
        {
            try
            {
                this.Closed -= MainWindow_Closed;
                if (RootFrame != null) RootFrame.Content = null;
            }
            catch { }
        }
    }
}