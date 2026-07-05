using Microsoft.Extensions.DependencyInjection;

namespace TaskApp_WinUI3.Services
{
    public static class AppServiceProvider
    {
        private static ServiceProvider? _provider;

        public static void Initialize()
        {
            var services = new ServiceCollection();

            services.AddSingleton<ApiService>();
            services.AddSingleton<DialogService>();
            services.AddSingleton<IEmailAssignmentService, EmailAssignmentService>();
            services.AddSingleton<LeaderElectionService>();
            services.AddSingleton<LanTransferService>();

            _provider = services.BuildServiceProvider();
        }

        public static T GetService<T>() where T : notnull
            => _provider!.GetRequiredService<T>();
    }
}
