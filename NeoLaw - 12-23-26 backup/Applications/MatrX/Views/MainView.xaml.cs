using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Windows;

using MatrX.Services;
using MatrX.ViewModels;

namespace MatrX.Views
{
    /// <summary>
    /// Interaction logic for MainView.xaml
    /// </summary>
    public partial class MainView : Window
    {
        public MainView()
        {
            InitializeComponent();
        }
        
        private void Window_Loaded(object sender, RoutedEventArgs e)
        {
            // Get the user service
            var userService = App.GetService<IUserService>() ?? new MockUserService();
            
            // Create and set the view model
            DataContext = new MainViewModel(userService);
        }
    }
}
