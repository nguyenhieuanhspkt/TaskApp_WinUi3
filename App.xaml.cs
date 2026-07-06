using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;
using Microsoft.UI.Xaml.Data;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Navigation;
using Microsoft.UI.Xaml.Shapes;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices.WindowsRuntime;
using System.Threading.Tasks;
using Microsoft.Extensions.DependencyInjection;
using TaskApp_WinUI3.Helpers;
using TaskApp_WinUI3.Services;
using TaskApp_WinUI3.ViewModels;
using Windows.ApplicationModel;
using Windows.ApplicationModel.Activation;
using Windows.Foundation;
using Windows.Foundation.Collections;

// To learn more about WinUI, the WinUI project structure,
// and more about our project templates, see: http://aka.ms/winui-project-info.

namespace TaskApp_WinUI3
{
    /// <summary>
    /// Provides application-specific behavior to supplement the default Application class.
    /// </summary>
    public partial class App : Application
    {
        private Window? _window;

        public static IServiceProvider Services { get; private set; } = null!;

        public App()
        {
            this.InitializeComponent();
            this.UnhandledException += App_UnhandledException;
            AppDomain.CurrentDomain.UnhandledException += CurrentDomain_UnhandledException;
            TaskScheduler.UnobservedTaskException += TaskScheduler_UnobservedTaskException;
            TaskApp_WinUI3.Helpers.ConfigLoader.Initialize();
            TaskApp_WinUI3.Helpers.LeaderDbSelector.Load();

            // Khởi tạo DI Container
            Services = ConfigureServices();

        }

        private static IServiceProvider ConfigureServices()
        {
            var services = new ServiceCollection();

            // Đăng ký dịch vụ (Singleton)
            services.AddSingleton<IDatabaseService, DatabaseService>();
            services.AddSingleton<NeonLeaderDbService>();
            services.AddSingleton<MongoLeaderService>();
            services.AddSingleton<ILeaderElectionDb>(sp =>
            {
                bool useMongo = string.Equals(
                    Helpers.LeaderDbSelector.ActiveBackend,
                    Helpers.LeaderDbSelector.MongoKey,
                    StringComparison.OrdinalIgnoreCase);
                return useMongo
                    ? sp.GetRequiredService<MongoLeaderService>() as ILeaderElectionDb
                    : sp.GetRequiredService<NeonLeaderDbService>();
            });
            services.AddSingleton<ApiService>();
            services.AddSingleton<DialogService>();
            services.AddSingleton<IEmailAssignmentService, EmailAssignmentService>();
            services.AddSingleton<LeaderElectionService>();
            services.AddSingleton<LanTransferService>();

            // Đăng ký ViewModels (Transient)
            services.AddTransient<TaskListViewModel>();

            return services.BuildServiceProvider();
        }


        private void App_UnhandledException(object sender, Microsoft.UI.Xaml.UnhandledExceptionEventArgs e)
        {
            System.IO.File.AppendAllText(
                System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "TaskApp_WinUI3", "crash.log"),
                $"[{DateTime.Now:yyyy-MM-dd HH:mm:ss}] App_UnhandledException: {e.Exception}\r\n");
            e.Handled = true;
        }

        private void CurrentDomain_UnhandledException(object sender, System.UnhandledExceptionEventArgs e)
        {
            System.IO.File.AppendAllText(
                System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "TaskApp_WinUI3", "crash.log"),
                $"[{DateTime.Now:yyyy-MM-dd HH:mm:ss}] CurrentDomain_UnhandledException: {e.ExceptionObject}\r\n");
        }

        private void TaskScheduler_UnobservedTaskException(object? sender, UnobservedTaskExceptionEventArgs e)
        {
            System.IO.File.AppendAllText(
                System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "TaskApp_WinUI3", "crash.log"),
                $"[{DateTime.Now:yyyy-MM-dd HH:mm:ss}] UnobservedTaskException: {e.Exception}\r\n");
            e.SetObserved();
        }

        protected override void OnLaunched(Microsoft.UI.Xaml.LaunchActivatedEventArgs args)
        {
            _window = new MainWindow();
            _window.Closed += OnWindowClosed;
            _window.Activate();
        }

        private async void OnWindowClosed(object sender, WindowEventArgs args)
        {
            try
            {
                var leaderService = Services.GetService<LeaderElectionService>();
                if (leaderService != null)
                {
                    await leaderService.PrepareShutdownAsync();
                }
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"[App] Lỗi shutdown hook: {ex.Message}");
            }
        }
    }
}
