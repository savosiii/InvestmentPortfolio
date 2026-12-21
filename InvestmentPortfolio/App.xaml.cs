// Назначение: Содержит настройки и метаданные «App.xaml».
using System.IO;
using System.Windows;
using InvestmentPortfolio.Data;
using InvestmentPortfolio.Services;
using InvestmentPortfolio.ViewModels;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace InvestmentPortfolio;

public partial class App : Application
{
    private ServiceProvider? _serviceProvider;

    protected override async void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        try
        {
            var databasePath = Environment.GetEnvironmentVariable("INVESTMENT_DB_PATH")
                ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                    "InvestmentPortfolio", "portfolio.db");
            Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(databasePath))!);

            var services = new ServiceCollection();
            services.AddDbContext<InvestmentDbContext>(
                options => options.UseSqlite($"Data Source={databasePath};Default Timeout=5"),
                contextLifetime: ServiceLifetime.Transient);
            services.AddSingleton<IDialogService, DialogService>();
            services.AddSingleton<IViewModelFactory, ViewModelFactory>();
            services.AddSingleton<UserSession>();
            services.AddTransient<IAuthenticationService, AuthenticationService>();
            services.AddTransient<ITradingService, TradingService>();
            services.AddTransient<IUserManagementService, UserManagementService>();
            services.AddTransient<LoginViewModel>();
            services.AddTransient<DashboardViewModel>();
            services.AddTransient<AssetsViewModel>();
            services.AddTransient<TransactionsViewModel>();
            services.AddTransient<TradingViewModel>();
            services.AddTransient<ProfileViewModel>();
            services.AddTransient<AdminViewModel>();
            services.AddSingleton<MainViewModel>();
            _serviceProvider = services.BuildServiceProvider();

            using (var context = _serviceProvider.GetRequiredService<InvestmentDbContext>())
            {
                await context.Database.MigrateAsync();
                await DatabaseSeeder.SeedAsync(context);
            }

            MainWindow = new MainWindow
            {
                DataContext = _serviceProvider.GetRequiredService<MainViewModel>()
            };
            MainWindow.Show();
        }
        catch (Exception exception)
        {
            MessageBox.Show($"Не удалось запустить приложение:\n{exception.Message}",
                "Ошибка запуска", MessageBoxButton.OK, MessageBoxImage.Error);
            Shutdown();
        }
    }

    protected override void OnExit(ExitEventArgs e)
    {
        if (MainWindow?.DataContext is IDisposable disposable)
        {
            disposable.Dispose();
        }

        _serviceProvider?.Dispose();
        base.OnExit(e);
    }
}
