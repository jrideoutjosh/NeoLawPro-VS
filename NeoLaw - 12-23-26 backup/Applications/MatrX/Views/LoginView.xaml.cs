using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Windows;

using MatrX.Services;

namespace MatrX.Views
{
    /// <summary>
    /// Interaction logic for LoginView.xaml
    /// </summary>
    public partial class LoginView : Window
    {
        public LoginView()
        {
            InitializeComponent();
            
            // Set focus to the username textbox
            Loaded += (s, e) => UsernameTextBox.Focus();
        }
        
        private async void LoginButton_Click(object sender, RoutedEventArgs e)
        {
            string username = UsernameTextBox.Text;
            string password = PasswordBox.Password;
            
            if (string.IsNullOrWhiteSpace(username) || string.IsNullOrWhiteSpace(password))
            {
                ErrorMessageTextBlock.Text = "Please enter both username and password.";
                ErrorMessageTextBlock.Visibility = Visibility.Visible;
                return;
            }
            
            try
            {
                // Get the user service
                var userService = App.GetService<IUserService>() ?? new MockUserService();
                
                // Attempt login
                bool success = await userService.LoginAsync(username, password);
                
                if (success)
                {
                    // Show main window
                    var mainView = new MainView();
                    mainView.Show();
                    
                    // Close this window
                    this.Close();
                }
                else
                {
                    ErrorMessageTextBlock.Text = "Invalid username or password. Please try again.";
                    ErrorMessageTextBlock.Visibility = Visibility.Visible;
                    PasswordBox.Password = string.Empty;
                    PasswordBox.Focus();
                }
            }
            catch (System.Exception ex)
            {
                ErrorMessageTextBlock.Text = $"An error occurred: {ex.Message}";
                ErrorMessageTextBlock.Visibility = Visibility.Visible;
            }
        }
    }
}
