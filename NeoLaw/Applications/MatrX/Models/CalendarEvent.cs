using System.Linq;
using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Runtime.CompilerServices;

namespace MatrX.Models
{
    /// <summary>
    /// Represents a calendar event in the MatrX application
    /// </summary>
    public class CalendarEvent : INotifyPropertyChanged
    {
        private string _id;
        private string _title;
        private string _description;
        private DateTime _startDate;
        private DateTime _endDate;
        private bool _isAllDay;
        private string _location;
        private string _organizer;
        private EventStatus _status;
        private EventImportance _importance;
        private bool _isRecurring;
        private RecurrencePattern _recurrencePattern;
        private List<Contact> _attendees;
        private List<string> _categories;
        private List<string> _tags;
        private string _color;
        private bool _isOnline;
        private string _onlineMeetingLink;
        private DateTime _createdDate;
        private DateTime _modifiedDate;
        
        /// <summary>
        /// Gets or sets the unique identifier of the event
        /// </summary>
        public string Id
        {
            get => _id;
            set
            {
                if (_id != value)
                {
                    _id = value;
                    OnPropertyChanged();
                }
            }
        }
        
        /// <summary>
        /// Gets or sets the title of the event
        /// </summary>
        public string Title
        {
            get => _title;
            set
            {
                if (_title != value)
                {
                    _title = value;
                    OnPropertyChanged();
                }
            }
        }
        
        /// <summary>
        /// Gets or sets the description of the event
        /// </summary>
        public string Description
        {
            get => _description;
            set
            {
                if (_description != value)
                {
                    _description = value;
                    OnPropertyChanged();
                }
            }
        }
        
        /// <summary>
        /// Gets or sets the start date and time of the event
        /// </summary>
        public DateTime StartDate
        {
            get => _startDate;
            set
            {
                if (_startDate != value)
                {
                    _startDate = value;
                    OnPropertyChanged();
                    OnPropertyChanged(nameof(Duration));
                    OnPropertyChanged(nameof(IsPast));
                    OnPropertyChanged(nameof(IsToday));
                    OnPropertyChanged(nameof(IsFuture));
                }
            }
        }
        
        /// <summary>
        /// Gets or sets the end date and time of the event
        /// </summary>
        public DateTime EndDate
        {
            get => _endDate;
            set
            {
                if (_endDate != value)
                {
                    _endDate = value;
                    OnPropertyChanged();
                    OnPropertyChanged(nameof(Duration));
                    OnPropertyChanged(nameof(IsPast));
                    OnPropertyChanged(nameof(IsToday));
                    OnPropertyChanged(nameof(IsFuture));
                }
            }
        }
        
        /// <summary>
        /// Gets or sets whether the event is an all-day event
        /// </summary>
        public bool IsAllDay
        {
            get => _isAllDay;
            set
            {
                if (_isAllDay != value)
                {
                    _isAllDay = value;
                    OnPropertyChanged();
                    
                    // If setting to all-day, adjust times to midnight
                    if (_isAllDay)
                    {
                        StartDate = StartDate.Date;
                        EndDate = EndDate.Date.AddDays(1).AddSeconds(-1);
                    }
                }
            }
        }
        
        /// <summary>
        /// Gets or sets the location of the event
        /// </summary>
        public string Location
        {
            get => _location;
            set
            {
                if (_location != value)
                {
                    _location = value;
                    OnPropertyChanged();
                }
            }
        }
        
        /// <summary>
        /// Gets or sets the organizer of the event
        /// </summary>
        public string Organizer
        {
            get => _organizer;
            set
            {
                if (_organizer != value)
                {
                    _organizer = value;
                    OnPropertyChanged();
                }
            }
        }
        
        /// <summary>
        /// Gets or sets the status of the event
        /// </summary>
        public EventStatus Status
        {
            get => _status;
            set
            {
                if (_status != value)
                {
                    _status = value;
                    OnPropertyChanged();
                }
            }
        }
        
        /// <summary>
        /// Gets or sets the importance level of the event
        /// </summary>
        public EventImportance Importance
        {
            get => _importance;
            set
            {
                if (_importance != value)
                {
                    _importance = value;
                    OnPropertyChanged();
                }
            }
        }
        
        /// <summary>
        /// Gets or sets whether the event recurs
        /// </summary>
        public bool IsRecurring
        {
            get => _isRecurring;
            set
            {
                if (_isRecurring != value)
                {
                    _isRecurring = value;
                    OnPropertyChanged();
                    
                    // If setting to recurring, ensure we have a recurrence pattern
                    if (_isRecurring && RecurrencePattern == null)
                    {
                        RecurrencePattern = new RecurrencePattern();
                    }
                }
            }
        }
        
        /// <summary>
        /// Gets or sets the recurrence pattern for the event
        /// </summary>
        public RecurrencePattern RecurrencePattern
        {
            get => _recurrencePattern;
            set
            {
                _recurrencePattern = value;
                OnPropertyChanged();
                
                // If setting a recurrence pattern, ensure IsRecurring is true
                if (_recurrencePattern != null && !IsRecurring)
                {
                    IsRecurring = true;
                }
            }
        }
        
        /// <summary>
        /// Gets or sets the list of attendees for the event
        /// </summary>
        public List<Contact> Attendees
        {
            get => _attendees ?? (_attendees = new List<Contact>());
            set
            {
                _attendees = value;
                OnPropertyChanged();
            }
        }
        
        /// <summary>
        /// Gets or sets the categories for the event
        /// </summary>
        public List<string> Categories
        {
            get => _categories ?? (_categories = new List<string>());
            set
            {
                _categories = value;
                OnPropertyChanged();
            }
        }
        
        /// <summary>
        /// Gets or sets the tags for the event
        /// </summary>
        public List<string> Tags
        {
            get => _tags ?? (_tags = new List<string>());
            set
            {
                _tags = value;
                OnPropertyChanged();
            }
        }
        
        /// <summary>
        /// Gets or sets the color of the event for display
        /// </summary>
        public string Color
        {
            get => _color;
            set
            {
                if (_color != value)
                {
                    _color = value;
                    OnPropertyChanged();
                }
            }
        }
        
        /// <summary>
        /// Gets or sets whether the event has an online meeting component
        /// </summary>
        public bool IsOnline
        {
            get => _isOnline;
            set
            {
                if (_isOnline != value)
                {
                    _isOnline = value;
                    OnPropertyChanged();
                    
                    // If not online, clear the meeting link
                    if (!_isOnline && !string.IsNullOrEmpty(OnlineMeetingLink))
                    {
                        OnlineMeetingLink = string.Empty;
                    }
                }
            }
        }
        
        /// <summary>
        /// Gets or sets the online meeting link for the event
        /// </summary>
        public string OnlineMeetingLink
        {
            get => _onlineMeetingLink;
            set
            {
                if (_onlineMeetingLink != value)
                {
                    _onlineMeetingLink = value;
                    OnPropertyChanged();
                    
                    // If setting a meeting link, ensure IsOnline is true
                    if (!string.IsNullOrEmpty(_onlineMeetingLink) && !IsOnline)
                    {
                        IsOnline = true;
                    }
                }
            }
        }
        
        /// <summary>
        /// Gets or sets the date when the event was created
        /// </summary>
        public DateTime CreatedDate
        {
            get => _createdDate;
            set
            {
                if (_createdDate != value)
                {
                    _createdDate = value;
                    OnPropertyChanged();
                }
            }
        }
        
        /// <summary>
        /// Gets or sets the date when the event was last modified
        /// </summary>
        public DateTime ModifiedDate
        {
            get => _modifiedDate;
            set
            {
                if (_modifiedDate != value)
                {
                    _modifiedDate = value;
                    OnPropertyChanged();
                }
            }
        }
        
        /// <summary>
        /// Gets the duration of the event
        /// </summary>
        public TimeSpan Duration => EndDate - StartDate;
        
        /// <summary>
        /// Gets whether the event is in the past
        /// </summary>
        public bool IsPast => EndDate < DateTime.Now;
        
        /// <summary>
        /// Gets whether the event is happening today
        /// </summary>
        public bool IsToday
        {
            get
            {
                DateTime today = DateTime.Today;
                return StartDate.Date <= today && EndDate.Date >= today;
            }
        }
        
        /// <summary>
        /// Gets whether the event is in the future
        /// </summary>
        public bool IsFuture => StartDate > DateTime.Now;
        
        /// <summary>
        /// Creates a new CalendarEvent instance
        /// </summary>
        public CalendarEvent()
        {
            Id = Guid.NewGuid().ToString();
            StartDate = DateTime.Now;
            EndDate = DateTime.Now.AddHours(1);
            Status = EventStatus.Confirmed;
            Importance = EventImportance.Normal;
            CreatedDate = DateTime.Now;
            ModifiedDate = DateTime.Now;
        }

        #region INotifyPropertyChanged

        public event PropertyChangedEventHandler? PropertyChanged;

        protected virtual void OnPropertyChanged([CallerMemberName] string? propertyName = null)
        {
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
            
            // Update modified date whenever a property changes
            if (propertyName != nameof(ModifiedDate))
            {
                ModifiedDate = DateTime.Now;
            }
        }

        #endregion
    }
}
