using System;
using System.Windows;
using Microsoft.Extensions.DependencyInjection;
using MatrX.ViewModels;

namespace MatrX
{
    /// <summary>
    /// Interaction logic for App.xaml
    /// </summary>
    public partial class App : Application
    {
        private readonly ServiceProvider _serviceProvider;
        
        /// <summary>
        /// Initializes a new instance of the App class
        /// </summary>
        public App()
        {
            ServiceCollection services = new ServiceCollection();
            ConfigureServices(services);
            _serviceProvider = services.BuildServiceProvider();
        }
        
        /// <summary>
        /// Configures the services for the application
        /// </summary>
        /// <param name="services">The service collection to configure</param>
        private void ConfigureServices(ServiceCollection services)
        {
            // Register view models
            services.AddTransient<DashboardViewModel>();
            services.AddTransient<CalendarViewModel>();
            services.AddTransient<ContactsViewModel>();
            services.AddTransient<TasksViewModel>();
            
            // Register services (to be implemented)
        }
        
        /// <summary>
        /// Gets the registered service of the specified type
        /// </summary>
        /// <typeparam name="T">The type of service to retrieve</typeparam>
        /// <returns>The registered service</returns>
        public static T GetService<T>()
            where T : class
        {
            return ((App)Current)._serviceProvider.GetService<T>();
        }
        
        /// <summary>
        /// Handles the application startup event
        /// </summary>
        /// <param name="e">Startup event arguments</param>
        protected override void OnStartup(StartupEventArgs e)
        {
            base.OnStartup(e);
            
            // Application startup logic
            
            // Handle unhandled exceptions
            AppDomain.CurrentDomain.UnhandledException += (sender, args) =>
            {
                Exception ex = (Exception)args.ExceptionObject;
                HandleUnhandledException(ex, "AppDomain.CurrentDomain.UnhandledException");
            };
            
            DispatcherUnhandledException += (sender, args) =>
            {
                HandleUnhandledException(args.Exception, "Application.Current.DispatcherUnhandledException");
                args.Handled = true;
            };
        }
        
        /// <summary>
        /// Handles an unhandled exception
        /// </summary>
        /// <param name="ex">The exception to handle</param>
        /// <param name="source">The source of the exception</param>
        private void HandleUnhandledException(Exception ex, string source)
        {
            // Log the exception
            Console.WriteLine($"Unhandled exception ({source}): {ex}");
            
            // Show error message to user
            MessageBox.Show(
                $"An unexpected error occurred. The application needs to close.\n\nError details: {ex.Message}", 
                "Application Error", 
                MessageBoxButton.OK, 
                MessageBoxImage.Error);
            
            // Shutdown the application
            Current.Shutdown();
        }
    }
}
