using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using System;
using TaskApp_WinUI3.Views;

namespace TaskApp_WinUI3
{
    public sealed partial class MainWindow : Window
    {
        private static Microsoft.UI.Windowing.AppWindow? _appWindow;

        public static new MainWindow? Current { get; private set; }

        public void NavigateTo(Type pageType)
        {
            RootFrame?.Navigate(pageType);
        }

        public static void Maximize()
        {
            if (_appWindow?.Presenter is Microsoft.UI.Windowing.OverlappedPresenter presenter)
                presenter.Maximize();
        }

        public static void SetHalfScreen()
        {
            if (_appWindow != null)
            {
                try
                {
                    var displayArea = Microsoft.UI.Windowing.DisplayArea.GetFromWindowId(_appWindow.Id, Microsoft.UI.Windowing.DisplayAreaFallback.Primary);
                    var workArea = displayArea.WorkArea;
                    
                    int width = workArea.Width / 2;
                    int height = (int)(workArea.Height * 0.9); // 90% chiều cao màn hình làm việc
                    
                    int x = workArea.X + (workArea.Width - width) / 2; // Căn giữa màn hình
                    int y = workArea.Y + (workArea.Height - height) / 2;
                    
                    _appWindow.MoveAndResize(new Windows.Graphics.RectInt32(x, y, width, height));
                    
                    if (_appWindow.Presenter is Microsoft.UI.Windowing.OverlappedPresenter presenter)
                    {
                        presenter.Restore();
                    }
                }
                catch (Exception ex)
                {
                    System.Diagnostics.Debug.WriteLine($"[MainWindow] Lỗi đặt nửa màn hình: {ex.Message}");
                    if (_appWindow.Presenter is Microsoft.UI.Windowing.OverlappedPresenter presenter)
                        presenter.Maximize();
                }
            }
        }

        public MainWindow()
        {
            Current = this;
            this.InitializeComponent();
            this.SystemBackdrop = new Microsoft.UI.Xaml.Media.MicaBackdrop();
            this.Closed += MainWindow_Closed;

            if (this.Content is FrameworkElement root)
            {
                root.Loaded += (s, e) =>
                {
                    try
                    {
                        IntPtr hWnd = WinRT.Interop.WindowNative.GetWindowHandle(this);
                        Microsoft.UI.WindowId windowId;
                        windowId.Value = (ulong)hWnd;

                        _appWindow = Microsoft.UI.Windowing.AppWindow.GetFromWindowId(windowId);

                        if (_appWindow != null)
                        {
                            _appWindow.Resize(new Windows.Graphics.SizeInt32(800, 650));
                            _appWindow.SetIcon(System.IO.Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "logo.ico"));
                            var presenter = _appWindow.Presenter as Microsoft.UI.Windowing.OverlappedPresenter;
                            presenter?.Restore();
                        }
                    }
                    catch (Exception ex)
                    {
                        System.Diagnostics.Debug.WriteLine($"[MainWindow] Lỗi init window: {ex.Message}");
                    }
                };
            }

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