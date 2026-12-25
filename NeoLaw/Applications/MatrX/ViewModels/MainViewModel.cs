using System.Linq;
using System.Runtime.CompilerServices;
using System.ComponentModel;
using System.Collections.Generic;
using System;
using System.Windows;
using System.Windows.Input;
using MatrX.Commands;
using MatrX.Models;
using MatrX.Services;

namespace MatrX.ViewModels
{
    public class MainViewModel : ViewModelBase
    {
        private readonly IUserService _userService;
        private ViewModelBase? _currentPageViewModel;
        private string _pageTitle = "Dashboard";
        private UserSession? _userSession;
        
        public ViewModelBase? CurrentPageViewModel
        {
            get => _currentPageViewModel;
            set => SetProperty(ref _currentPageViewModel, value);
        }
        
        public string PageTitle
        {
            get => _pageTitle;
            set => SetProperty(ref _pageTitle, value);
        }
        
        public UserSession? UserSession
        {
            get => _userSession;
            set => SetProperty(ref _userSession, value);
        }
        
        public ICommand NavigateCommand { get; }
        public ICommand LogoutCommand { get; }
        public ICommand CreateTaskCommand { get; }
        public ICommand CreateMatterCommand { get; }
        
        public MainViewModel(IUserService userService)
        {
            _userService = userService ?? throw new ArgumentNullException(nameof(userService));
            
            // Create commands - explicitly define implementation for each command
            NavigateCommand = new RelayCommand(ExecuteNavigate);
            LogoutCommand = new RelayCommand(ExecuteLogout);
            CreateTaskCommand = new RelayCommand(ExecuteCreateTask);
            CreateMatterCommand = new RelayCommand(ExecuteCreateMatter);
            
            // Set initial page
            NavigateToDashboard();
            
            // Load user session
            LoadUserSession();
        }
        
        private async void LoadUserSession()
        {
            var user = await _userService.GetCurrentUserAsync();
            if (user != null)
            {
                UserSession = new UserSession
                {
                    UserId = user.Id,
                    Username = user.Username,
                    DisplayName = $"{user.FirstName} {user.LastName}",
                    Role = user.Role,
                    LoginTime = DateTime.Now
                };
            }
        }
        
        private void ExecuteNavigate(object parameter)
        {
            if (parameter is string pageName)
            {
                switch (pageName.ToLower())
                {
                    case "dashboard":
                        NavigateToDashboard();
                        break;
                    case "calendar":
                        NavigateToCalendar();
                        break;
                    case "tasks":
                        NavigateToTasks();
                        break;
                    case "clients":
                        NavigateToClients();
                        break;
                    case "matters":
                        NavigateToMatters();
                        break;
                    case "settings":
                        NavigateToSettings();
                        break;
                }
            }
        }
        
        private void ExecuteCreateTask(object parameter)
        {
            // In a real app, this would show a dialog or navigate to a task creation view
            MessageBox.Show("Create Task feature coming soon", "Information", MessageBoxButton.OK, MessageBoxImage.Information);
        }
        
        private void ExecuteCreateMatter(object parameter)
        {
            // In a real app, this would show a dialog or navigate to a matter creation view
            MessageBox.Show("Create Matter feature coming soon", "Information", MessageBoxButton.OK, MessageBoxImage.Information);
        }
        
        private void NavigateToDashboard()
        {
            PageTitle = "Dashboard";
            CurrentPageViewModel = App.GetService<DashboardViewModel>();
        }
        
        private void NavigateToCalendar()
        {
            PageTitle = "Calendar";
            CurrentPageViewModel = new PlaceholderViewModel("Calendar View");
        }
        
        private void NavigateToTasks()
        {
            PageTitle = "Tasks";
            CurrentPageViewModel = App.GetService<TasksViewModel>();
        }
        
        private void NavigateToClients()
        {
            PageTitle = "Clients";
            CurrentPageViewModel = new PlaceholderViewModel("Clients View");
        }
        
        private void NavigateToMatters()
        {
            PageTitle = "Matters";
            CurrentPageViewModel = new PlaceholderViewModel("Matters View");
        }
        
        private void NavigateToSettings()
        {
            PageTitle = "Settings";
            CurrentPageViewModel = new PlaceholderViewModel("Settings View");
        }
        
        private async void ExecuteLogout(object parameter)
        {
            // Log the user out
            await _userService.LogoutAsync();
            
            // Show login window
            var loginWindow = new Views.LoginView();
            loginWindow.Show();
            
            // Close the main window
            if (parameter is Window window)
            {
                window.Close();
            }
        }
    }
}
