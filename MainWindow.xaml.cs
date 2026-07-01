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