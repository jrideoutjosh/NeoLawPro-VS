using System.Collections.Generic;
using System;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Windows.Input;
using MatrX.Models;
using MatrX.Commands;

namespace MatrX.ViewModels
{
    /// <summary>
    /// ViewModel for the Calendar view
    /// </summary>
    public class CalendarViewModel : INotifyPropertyChanged
    {
        private DateTime _selectedDate;
        private DateTime _displayMonth;
        private CalendarEvent _selectedEvent;
        private CalendarViewMode _currentViewMode;
        private ObservableCollection<CalendarEvent> _events;
        private ObservableCollection<CalendarEvent> _displayedEvents;
        private ObservableCollection<CalendarDay> _calendarDays;
        
        /// <summary>
        /// Gets or sets the currently selected date
        /// </summary>
        public DateTime SelectedDate
        {
            get => _selectedDate;
            set
            {
                if (_selectedDate != value)
                {
                    _selectedDate = value;
                    OnPropertyChanged();
                    UpdateDisplayedEvents();
                }
            }
        }
        
        /// <summary>
        /// Gets or sets the month being displayed
        /// </summary>
        public DateTime DisplayMonth
        {
            get => _displayMonth;
            set
            {
                if (_displayMonth != value)
                {
                    _displayMonth = value;
                    OnPropertyChanged();
                    OnPropertyChanged(nameof(CurrentMonthDisplay));
                    GenerateCalendarDays();
                    UpdateDisplayedEvents();
                }
            }
        }
        
        /// <summary>
        /// Gets or sets the currently selected event
        /// </summary>
        public CalendarEvent SelectedEvent
        {
            get => _selectedEvent;
            set
            {
                if (_selectedEvent != value)
                {
                    _selectedEvent = value;
                    OnPropertyChanged();
                }
            }
        }
        
        /// <summary>
        /// Gets or sets the current view mode
        /// </summary>
        public CalendarViewMode CurrentViewMode
        {
            get => _currentViewMode;
            set
            {
                if (_currentViewMode != value)
                {
                    _currentViewMode = value;
                    OnPropertyChanged();
                    UpdateDisplayedEvents();
                }
            }
        }
        
        /// <summary>
        /// Gets or sets the collection of calendar events
        /// </summary>
        public ObservableCollection<CalendarEvent> Events
        {
            get => _events;
            set
            {
                if (_events != value)
                {
                    _events = value;
                    OnPropertyChanged();
                    UpdateDisplayedEvents();
                    GenerateCalendarDays();
                }
            }
        }
        
        /// <summary>
        /// Gets the collection of events to display based on the current view
        /// </summary>
        public ObservableCollection<CalendarEvent> DisplayedEvents
        {
            get => _displayedEvents;
            private set
            {
                if (_displayedEvents != value)
                {
                    _displayedEvents = value;
                    OnPropertyChanged();
                }
            }
        }
        
        /// <summary>
        /// Gets the collection of calendar days for the month view
        /// </summary>
        public ObservableCollection<CalendarDay> CalendarDays
        {
            get => _calendarDays;
            private set
            {
                if (_calendarDays != value)
                {
                    _calendarDays = value;
                    OnPropertyChanged();
                }
            }
        }
        
        /// <summary>
        /// Gets the formatted string for the month and year
        /// </summary>
        public string CurrentMonthDisplay => DisplayMonth.ToString("MMMM yyyy");
        
        // Commands for the UI
        public ICommand GoToTodayCommand { get; private set; }
        public ICommand PreviousMonthCommand { get; private set; }
        public ICommand NextMonthCommand { get; private set; }
        public ICommand ChangeToDayViewCommand { get; private set; }
        public ICommand ChangeToWeekViewCommand { get; private set; }
        public ICommand ChangeToMonthViewCommand { get; private set; }
        public ICommand CreateNewEventCommand { get; private set; }
        
        /// <summary>
        /// Initializes a new instance of the CalendarViewModel class
        /// </summary>
        public CalendarViewModel()
        {
            // Initialize properties
            SelectedDate = DateTime.Today;
            DisplayMonth = new DateTime(DateTime.Today.Year, DateTime.Today.Month, 1);
            CurrentViewMode = CalendarViewMode.Month;
            
            // Initialize collections
            Events = new ObservableCollection<CalendarEvent>();
            DisplayedEvents = new ObservableCollection<CalendarEvent>();
            CalendarDays = new ObservableCollection<CalendarDay>();
            
            // Initialize commands
            GoToTodayCommand = new RelayCommand(_ => NavigateToday());
            PreviousMonthCommand = new RelayCommand(_ => NavigatePrevious());
            NextMonthCommand = new RelayCommand(_ => NavigateNext());
            ChangeToDayViewCommand = new RelayCommand(_ => CurrentViewMode = CalendarViewMode.Day);
            ChangeToWeekViewCommand = new RelayCommand(_ => CurrentViewMode = CalendarViewMode.Week);
            ChangeToMonthViewCommand = new RelayCommand(_ => CurrentViewMode = CalendarViewMode.Month);
            CreateNewEventCommand = new RelayCommand(_ => CreateNewEvent());
            
            // Generate calendar days
            GenerateCalendarDays();
            
            // Load sample data
            LoadSampleData();
        }
        
        /// <summary>
        /// Generates the calendar days for the current month view
        /// </summary>
        private void GenerateCalendarDays()
        {
            // Initialize CalendarDays if it's null
            if (CalendarDays == null)
                CalendarDays = new ObservableCollection<CalendarDay>();
            else
                CalendarDays.Clear();
            
            // Ensure DisplayMonth has a valid value
            if (_displayMonth == default(DateTime))
                _displayMonth = new DateTime(DateTime.Today.Year, DateTime.Today.Month, 1);
            
            // Get the first day of the month and the day of week it falls on
            DateTime firstDayOfMonth = new DateTime(DisplayMonth.Year, DisplayMonth.Month, 1);
            DayOfWeek firstDayOfWeek = firstDayOfMonth.DayOfWeek;
            
            // Get the last day of the month
            DateTime lastDayOfMonth = firstDayOfMonth.AddMonths(1).AddDays(-1);
            
            // Calculate the first day to display (could be from the previous month)
            DateTime firstDisplayedDate = firstDayOfMonth.AddDays(-(int)firstDayOfWeek);
            
            // Generate 42 days (6 weeks * 7 days)
            for (int i = 0; i < 42; i++)
            {
                DateTime currentDate = firstDisplayedDate.AddDays(i);
                
                CalendarDay day = new CalendarDay
                {
                    Date = currentDate,
                    IsCurrentMonth = currentDate.Month == DisplayMonth.Month
                };
                
                // Add events that occur on this day
                if (Events != null)
                {
                    foreach (var calEvent in Events.Where(e => 
                        e.StartDate.Date <= currentDate.Date && e.EndDate.Date >= currentDate.Date))
                    {
                        day.Events.Add(calEvent);
                    }
                }
                
                CalendarDays.Add(day);
            }
        }
        
        /// <summary>
        /// Updates the displayed events based on current view mode and selected date
        /// </summary>
        private void UpdateDisplayedEvents()
        {
            if (Events == null)
                return;
                
            // Initialize DisplayedEvents if it's null
            if (DisplayedEvents == null)
                DisplayedEvents = new ObservableCollection<CalendarEvent>();
            else
                DisplayedEvents.Clear();
            
            switch (CurrentViewMode)
            {
                case CalendarViewMode.Day:
                    // Show events for the selected day
                    foreach (var calEvent in Events.Where(e => 
                        (e.StartDate.Date <= SelectedDate.Date && e.EndDate.Date >= SelectedDate.Date)))
                    {
                        DisplayedEvents.Add(calEvent);
                    }
                    break;
                    
                case CalendarViewMode.Week:
                    // Get start of week (Sunday)
                    DateTime weekStart = SelectedDate.Date.AddDays(-(int)SelectedDate.DayOfWeek);
                    DateTime weekEnd = weekStart.AddDays(6);
                    
                    // Show events for the selected week
                    foreach (var calEvent in Events.Where(e => 
                        (e.StartDate.Date <= weekEnd && e.EndDate.Date >= weekStart)))
                    {
                        DisplayedEvents.Add(calEvent);
                    }
                    break;
                    
                case CalendarViewMode.Month:
                default:
                    // Get first and last day of the month
                    DateTime monthStart = new DateTime(DisplayMonth.Year, DisplayMonth.Month, 1);
                    DateTime monthEnd = monthStart.AddMonths(1).AddDays(-1);
                    
                    // Show events for the displayed month
                    foreach (var calEvent in Events.Where(e => 
                        (e.StartDate.Date <= monthEnd && e.EndDate.Date >= monthStart)))
                    {
                        DisplayedEvents.Add(calEvent);
                    }
                    break;
            }
            
            // Update calendar days with events
            if (CurrentViewMode == CalendarViewMode.Month)
            {
                GenerateCalendarDays();
            }
        }
        
        /// <summary>
        /// Navigates to the previous period based on current view mode
        /// </summary>
        public void NavigatePrevious()
        {
            switch (CurrentViewMode)
            {
                case CalendarViewMode.Day:
                    SelectedDate = SelectedDate.AddDays(-1);
                    break;
                    
                case CalendarViewMode.Week:
                    SelectedDate = SelectedDate.AddDays(-7);
                    break;
                    
                case CalendarViewMode.Month:
                default:
                    DisplayMonth = DisplayMonth.AddMonths(-1);
                    break;
            }
        }
        
        /// <summary>
        /// Navigates to the next period based on current view mode
        /// </summary>
        public void NavigateNext()
        {
            switch (CurrentViewMode)
            {
                case CalendarViewMode.Day:
                    SelectedDate = SelectedDate.AddDays(1);
                    break;
                    
                case CalendarViewMode.Week:
                    SelectedDate = SelectedDate.AddDays(7);
                    break;
                    
                case CalendarViewMode.Month:
                default:
                    DisplayMonth = DisplayMonth.AddMonths(1);
                    break;
            }
        }
        
        /// <summary>
        /// Navigates to the current date
        /// </summary>
        public void NavigateToday()
        {
            SelectedDate = DateTime.Today;
            DisplayMonth = new DateTime(DateTime.Today.Year, DateTime.Today.Month, 1);
        }
        
        /// <summary>
        /// Creates a new event at the currently selected date
        /// </summary>
        public void CreateNewEvent()
        {
            // Create a new event starting at the selected date
            var newEvent = new CalendarEvent
            {
                Title = "New Event",
                Description = "Event description",
                StartDate = SelectedDate.Date.AddHours(9),  // Default to 9 AM
                EndDate = SelectedDate.Date.AddHours(10)    // Default to 1 hour duration
            };
            
            // Add the event
            AddEvent(newEvent);
            
            // Set as selected event
            SelectedEvent = newEvent;
        }
        
        /// <summary>
        /// Adds a new event to the calendar
        /// </summary>
        /// <param name="newEvent">The event to add</param>
        public void AddEvent(CalendarEvent newEvent)
        {
            if (newEvent != null)
            {
                Events.Add(newEvent);
                UpdateDisplayedEvents();
            }
        }
        
        /// <summary>
        /// Removes an event from the calendar
        /// </summary>
        /// <param name="eventToRemove">The event to remove</param>
        /// <returns>True if the event was removed, false otherwise</returns>
        public bool RemoveEvent(CalendarEvent eventToRemove)
        {
            if (eventToRemove != null && Events.Contains(eventToRemove))
            {
                bool removed = Events.Remove(eventToRemove);
                if (removed)
                {
                    UpdateDisplayedEvents();
                }
                return removed;
            }
            return false;
        }
        
        /// <summary>
        /// Loads sample data for the calendar
        /// </summary>
        private void LoadSampleData()
        {
            // Set some colors for different event types
            string meetingColor = "#1976D2"; // Blue
            string callColor = "#D32F2F";    // Red
            string socialColor = "#388E3C";  // Green
            string conferenceColor = "#7B1FA2"; // Purple
            
            // Today's events
            Events.Add(new CalendarEvent 
            { 
                Title = "Team Meeting", 
                Description = "Weekly status update", 
                StartDate = DateTime.Today.AddHours(10), 
                EndDate = DateTime.Today.AddHours(11), 
                Location = "Conference Room A",
                Color = meetingColor,
                Categories = new List<string> { "Meeting" }
            });
            
            Events.Add(new CalendarEvent 
            { 
                Title = "Client Call", 
                Description = "Discuss new requirements", 
                StartDate = DateTime.Today.AddHours(14), 
                EndDate = DateTime.Today.AddHours(15), 
                IsOnline = true, 
                OnlineMeetingLink = "https://teams.microsoft.com/meeting",
                Color = callColor,
                Categories = new List<string> { "Call" }
            });
            
            // Tomorrow's events
            Events.Add(new CalendarEvent 
            { 
                Title = "Project Kickoff", 
                Description = "New marketing initiative", 
                StartDate = DateTime.Today.AddDays(1).AddHours(9), 
                EndDate = DateTime.Today.AddDays(1).AddHours(10.5), 
                Location = "Board Room",
                Color = meetingColor,
                Categories = new List<string> { "Meeting" }
            });
            
            // This week's events
            Events.Add(new CalendarEvent 
            { 
                Title = "Department Lunch", 
                Description = "Team building lunch", 
                StartDate = DateTime.Today.AddDays(2).AddHours(12), 
                EndDate = DateTime.Today.AddDays(2).AddHours(13.5), 
                Location = "Coastal Grill",
                Color = socialColor,
                Categories = new List<string> { "Social" }
            });
            
            Events.Add(new CalendarEvent 
            { 
                Title = "Quarterly Review", 
                Description = "Performance review", 
                StartDate = DateTime.Today.AddDays(3).AddHours(15), 
                EndDate = DateTime.Today.AddDays(3).AddHours(16), 
                Location = "Manager's Office",
                Color = meetingColor,
                Categories = new List<string> { "Meeting" }
            });
            
            // Next month event
            Events.Add(new CalendarEvent 
            { 
                Title = "Annual Conference", 
                Description = "Industry leadership summit", 
                StartDate = DateTime.Today.AddMonths(1).AddDays(14), 
                EndDate = DateTime.Today.AddMonths(1).AddDays(16), 
                IsAllDay = true, 
                Location = "Convention Center",
                Color = conferenceColor,
                Categories = new List<string> { "Conference" }
            });
            
            // Update the displayed events
            UpdateDisplayedEvents();
            
            // Generate calendar days with events
            GenerateCalendarDays();
        }
        
        #region INotifyPropertyChanged
        
        public event PropertyChangedEventHandler? PropertyChanged;
        
        protected virtual void OnPropertyChanged([CallerMemberName] string? propertyName = null)
        {
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
        }
        
        #endregion
    }
    
    /// <summary>
    /// Enumeration of calendar view modes
    /// </summary>
    public enum CalendarViewMode
    {
        Day,
        Week,
        Month
    }
}
