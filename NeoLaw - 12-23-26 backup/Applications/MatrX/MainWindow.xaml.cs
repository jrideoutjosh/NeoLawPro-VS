using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using MatrX.ViewModels;

namespace MatrX
{
    /// <summary>
    /// Interaction logic for MainWindow.xaml
    /// </summary>
    public partial class MainWindow : Window
    {
        private DispatcherTimer _clockTimer;
        private DashboardViewModel _dashboardViewModel;
        private CalendarViewModel _calendarViewModel;
        private ContactsViewModel _contactsViewModel;
        private TasksViewModel _tasksViewModel;
        
        /// <summary>
        /// Initializes a new instance of the MainWindow class
        /// </summary>
        public MainWindow()
        {
            InitializeComponent();
            
            // Initialize view models
            _dashboardViewModel = App.GetService<DashboardViewModel>();
            _calendarViewModel = App.GetService<CalendarViewModel>();
            _contactsViewModel = App.GetService<ContactsViewModel>();
            _tasksViewModel = App.GetService<TasksViewModel>();
            
            // Set up clock timer
            _clockTimer = new DispatcherTimer
            {
                Interval = TimeSpan.FromSeconds(1)
            };
            _clockTimer.Tick += ClockTimer_Tick;
            _clockTimer.Start();
            
            // Update clock initially
            UpdateClock();
            
            // Select dashboard by default
            NavDashboard.IsSelected = true;
            
            // Set event handlers
            Loaded += MainWindow_Loaded;
            Closing += MainWindow_Closing;
        }
        
        /// <summary>
        /// Handles the window loaded event
        /// </summary>
        private void MainWindow_Loaded(object? sender, RoutedEventArgs e)
        {
            StatusText.Text = "Ready";
            
            // Initialize floating toolbar
            FloatingTools.DashboardClicked += (s, args) => NavDashboard.IsSelected = true;
            FloatingTools.CalendarClicked += (s, args) => NavCalendar.IsSelected = true;
            FloatingTools.ContactsClicked += (s, args) => NavContacts.IsSelected = true;
            FloatingTools.TasksClicked += (s, args) => NavTasks.IsSelected = true;
            FloatingTools.SettingsClicked += (s, args) => NavSettings.IsSelected = true;
        }
        
        /// <summary>
        /// Handles the window closing event
        /// </summary>
        private void MainWindow_Closing(object sender, System.ComponentModel.CancelEventArgs e)
        {
            _clockTimer.Stop();
        }
        
        /// <summary>
        /// Handles the navigation list selection changed event
        /// </summary>
        private void NavList_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (NavList.SelectedItem is ListViewItem selectedItem)
            {
                // Update status text
                StatusText.Text = $"Viewing {selectedItem.Tag}";
                
                // Navigate to the selected view
                switch (selectedItem.Tag.ToString())
                {
                    case "Dashboard":
                        // Set dashboard view model and view
                        MainContent.Content = new Views.DashboardView { DataContext = _dashboardViewModel };
                        break;
                        
                    case "Calendar":
                        // Set calendar view model and view
                        MainContent.Content = new Views.CalendarView { DataContext = _calendarViewModel };
                        break;
                        
                    case "Contacts":
                        // Set contacts view model and view
                        MainContent.Content = new Views.ContactsView { DataContext = _contactsViewModel };
                        break;
                        
                    case "Tasks":
                        // Set tasks view model and view
                        MainContent.Content = new Views.TasksView { DataContext = _tasksViewModel };
                        break;
                        
                    case "Settings":
                        // Set settings view
                        MainContent.Content = new TextBlock 
                        { 
                            Text = "Settings View - Implementation pending", 
                            FontSize = 24,
                            HorizontalAlignment = HorizontalAlignment.Center,
                            VerticalAlignment = VerticalAlignment.Center
                        };
                        break;
                }
            }
        }
        
        /// <summary>
        /// Handles the clock timer tick event
        /// </summary>
        private void ClockTimer_Tick(object? sender, EventArgs e)
        {
            UpdateClock();
        }
        
        /// <summary>
        /// Updates the clock display
        /// </summary>
        private void UpdateClock()
        {
            ClockText.Text = DateTime.Now.ToString("g");
        }
    }
}
