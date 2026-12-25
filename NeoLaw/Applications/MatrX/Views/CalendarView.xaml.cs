using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Windows;
using System.Windows.Controls;

using MatrX.ViewModels;

namespace MatrX.Views
{
    /// <summary>
    /// Interaction logic for CalendarView.xaml
    /// </summary>
    public partial class CalendarView : UserControl
    {
        private CalendarViewModel _viewModel;
        
        public CalendarView()
        {
            InitializeComponent();
            
            // Get the ViewModel from the DI container or create a new instance if not available
            _viewModel = App.GetService<CalendarViewModel>() ?? new CalendarViewModel();
            this.DataContext = _viewModel;
            
            // Perform initial setup
            SetupCalendarView();
        }
        
        /// <summary>
        /// Sets up the calendar view with initial data and event handlers
        /// </summary>
        private void SetupCalendarView()
        {
            // Subscribe to events if needed
            
            // Optional: Add any additional setup code here
        }
    }
}
