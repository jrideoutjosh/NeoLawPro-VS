using System.Linq;
using System.Collections.Generic;
using System;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Runtime.CompilerServices;
using System.Windows.Input;
using MatrX.Models;
using Task = MatrX.Models.Task;

namespace MatrX.ViewModels
{
    /// <summary>
    /// ViewModel for the Dashboard view
    /// </summary>
    public class DashboardViewModel : ViewModelBase
    {
        private DateTime _currentDate;
        private string _userFullName;
        private string _userInitials;
        private string _welcomeMessage;
        private int _activeTasksCount;
        private int _upcomingEventsCount;
        private int _recentContactsCount;
        private ObservableCollection<Task> _recentTasks;
        private ObservableCollection<CalendarEvent> _upcomingEvents;
        private ObservableCollection<Contact> _recentContacts;

        /// <sumary>
        /// Gets or sets the current date
        /// </sumary>
        public DateTime CurrentDate
        {
            get => _currentDate;
            set
            {
                if (_currentDate != value)
                {
                    _currentDate = value;
                    OnPropertyChanged(nameof(CurrentDate));
                }
            }
        }


        /// <summary>
        /// Gets or sets the full name of the current user
        /// </summary>
        public string UserFullName
        {
            get => _userFullName;
            set => SetProperty(ref _userFullName, value);
        }
        
        /// <summary>
        /// Gets or sets the initials of the current user
        /// </summary>
        public string UserInitials
        {
            get => _userInitials;
            set => SetProperty(ref _userInitials, value);
        }
        
        /// <summary>
        /// Gets or sets the welcome message
        /// </summary>
        public string WelcomeMessage
        {
            get => _welcomeMessage;
            set => SetProperty(ref _welcomeMessage, value);
        }
        
        /// <summary>
        /// Gets or sets the count of active tasks
        /// </summary>
        public int ActiveTasksCount
        {
            get => _activeTasksCount;
            set => SetProperty(ref _activeTasksCount, value);
        }
        
        /// <summary>
        /// Gets or sets the count of upcoming events
        /// </summary>
        public int UpcomingEventsCount
        {
            get => _upcomingEventsCount;
            set => SetProperty(ref _upcomingEventsCount, value);
        }
        
        /// <summary>
        /// Gets or sets the count of recent contacts
        /// </summary>
        public int RecentContactsCount
        {
            get => _recentContactsCount;
            set => SetProperty(ref _recentContactsCount, value);
        }
        
        /// <summary>
        /// Gets the collection of recent tasks
        /// </summary>
        public ObservableCollection<Task> RecentTasks
        {
            get => _recentTasks;
            set => SetProperty(ref _recentTasks, value);
        }

        /// <summary
        /// Gets the collection of today's events
        /// </summary>
        public ObservableCollection<CalendarEvent> TodayEvents
        {
            get
            {
                var today = DateTime.Today;
                return new ObservableCollection<CalendarEvent>(
                    UpcomingEvents.Where(e => e.StartDate.Date == today)
                );
            }
        }

        /// <summary>
        /// Gets the collection of upcoming events
        /// </summary>
        public ObservableCollection<CalendarEvent> UpcomingEvents
        {
            get => _upcomingEvents;
            set => SetProperty(ref _upcomingEvents, value);
        }
        
        /// <summary>
        /// Gets the collection of recent contacts
        /// </summary>
        public ObservableCollection<Contact> RecentContacts
        {
            get => _recentContacts;
            set => SetProperty(ref _recentContacts, value);
        }
        
        /// <summary>
        /// Initializes a new instance of the DashboardViewModel class
        /// </summary>
        public DashboardViewModel()
        {
            // Initialize properties
            UserFullName = "John Smith";
            UserInitials = "JS";
            
            // Set welcome message based on time of day
            SetWelcomeMessage();
            
            // Initialize collections
            RecentTasks = new ObservableCollection<Task>();
            UpcomingEvents = new ObservableCollection<CalendarEvent>();
            RecentContacts = new ObservableCollection<Contact>();
            
            // Load data
            LoadSampleData();
        }
        
        /// <summary>
        /// Sets the welcome message based on the time of day
        /// </summary>
        private void SetWelcomeMessage()
        {
            int hour = DateTime.Now.Hour;
            
            if (hour >= 5 && hour < 12)
            {
                WelcomeMessage = "Good morning";
            }
            else if (hour >= 12 && hour < 18)
            {
                WelcomeMessage = "Good afternoon";
            }
            else
            {
                WelcomeMessage = "Good evening";
            }
            
            WelcomeMessage += ", " + UserFullName;
        }
        
        /// <summary>
        /// Loads sample data for the dashboard
        /// </summary>
        private void LoadSampleData()
        {
            // Sample tasks
            RecentTasks.Add(new Task { Title = "Prepare client presentation", Description = "Finalize slides for Johnson case", DueDate = DateTime.Now.AddDays(1), Priority = TaskPriority.High });
            RecentTasks.Add(new Task { Title = "Review contract documents", Description = "Go through the revised terms", DueDate = DateTime.Now.AddDays(2), Status = TaskStatus.InProgress, Progress = 40 });
            RecentTasks.Add(new Task { Title = "File monthly reports", Description = "Submit expense reports by end of day", DueDate = DateTime.Today, Priority = TaskPriority.Urgent });
            RecentTasks.Add(new Task { Title = "Call with marketing team", Description = "Discuss new branding guidelines", DueDate = DateTime.Now.AddDays(3), Status = TaskStatus.NotStarted });
            RecentTasks.Add(new Task { Title = "Schedule team building", Description = "Book venue for department event", DueDate = DateTime.Now.AddDays(5), Status = TaskStatus.InProgress, Progress = 30 });
            
            // Update active tasks count
            ActiveTasksCount = RecentTasks.Count;
            
            // Sample events
            UpcomingEvents.Add(new CalendarEvent { Title = "Team Meeting", Description = "Weekly status update", StartDate = DateTime.Now.AddHours(2), EndDate = DateTime.Now.AddHours(3), Location = "Conference Room A" });
            UpcomingEvents.Add(new CalendarEvent { Title = "Client Call", Description = "Discuss new requirements", StartDate = DateTime.Now.AddDays(1).AddHours(10), EndDate = DateTime.Now.AddDays(1).AddHours(11), IsOnline = true, OnlineMeetingLink = "https://teams.microsoft.com/meeting" });
            UpcomingEvents.Add(new CalendarEvent { Title = "Project Planning", Description = "Q4 strategy session", StartDate = DateTime.Now.AddDays(2).AddHours(13), EndDate = DateTime.Now.AddDays(2).AddHours(15), Location = "Board Room" });
            
            // Update upcoming events count
            UpcomingEventsCount = UpcomingEvents.Count;
            
            // Sample contacts
            RecentContacts.Add(new Contact { FirstName = "Jane", LastName = "Doe", Email = "jane.doe@example.com", Phone = "(555) 123-4567" });
            RecentContacts.Add(new Contact { FirstName = "Robert", LastName = "Johnson", Email = "robert.j@example.com", Phone = "(555) 987-6543" });
            RecentContacts.Add(new Contact { FirstName = "Emily", LastName = "Williams", Email = "emily.w@example.com", Phone = "(555) 456-7890" });
            RecentContacts.Add(new Contact { FirstName = "Michael", LastName = "Brown", Email = "michael.b@example.com", Phone = "(555) 654-9876" });
            
            // Update recent contacts count
            RecentContactsCount = RecentContacts.Count;
        }
        
        // Removed duplicate INotifyPropertyChanged implementation since we inherit from ViewModelBase
    }
}
