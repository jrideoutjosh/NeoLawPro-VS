using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Runtime.CompilerServices;
using System.Linq;

namespace MatrX.Models
{
    /// <summary>
    /// Represents a task in the MatrX application
    /// </summary>
    public class Task : INotifyPropertyChanged
    {
        private string _id;
        private string _title;
        private string _description;
        private DateTime _dueDate;
        private DateTime _startDate;
        private DateTime _completedDate;
        private TaskStatus _status;
        private TaskPriority _priority;
        private int _progress;
        private List<string> _tags;
        private List<string> _categories;
        private List<TaskChecklistItem> _checklistItems;
        private bool _isRecurring;
        private RecurrencePattern _recurrencePattern;
        private string _assignedTo;
        private string _createdBy;
        private string _notes;
        private string _color;
        private DateTime _createdDate;
        private DateTime _modifiedDate;
        private bool _isArchived;
        private string _parentTaskId;
        private List<string> _subtaskIds;
        private int _estimatedHours;
        private int _actualHours;
        
        /// <summary>
        /// Gets or sets the unique identifier of the task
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
        /// Gets or sets the title of the task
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
        /// Gets or sets the description of the task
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
        /// Gets or sets the due date of the task
        /// </summary>
        public DateTime DueDate
        {
            get => _dueDate;
            set
            {
                if (_dueDate != value)
                {
                    _dueDate = value;
                    OnPropertyChanged();
                    OnPropertyChanged(nameof(IsOverdue));
                    OnPropertyChanged(nameof(DaysRemaining));
                    OnPropertyChanged(nameof(IsToday));
                }
            }
        }
        
        /// <summary>
        /// Gets or sets the start date of the task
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
                }
            }
        }
        
        /// <summary>
        /// Gets or sets the completion date of the task
        /// </summary>
        public DateTime CompletedDate
        {
            get => _completedDate;
            set
            {
                if (_completedDate != value)
                {
                    _completedDate = value;
                    OnPropertyChanged();
                    
                    // If we're setting a completion date and status isn't completed,
                    // update the status accordingly
                    if (_completedDate != DateTime.MinValue && _status != TaskStatus.Completed)
                    {
                        Status = TaskStatus.Completed;
                    }
                    else if (_completedDate == DateTime.MinValue && _status == TaskStatus.Completed)
                    {
                        Status = TaskStatus.InProgress;
                    }
                }
            }
        }
        
        /// <summary>
        /// Gets or sets the status of the task
        /// </summary>
        public TaskStatus Status
        {
            get => _status;
            set
            {
                if (_status != value)
                {
                    TaskStatus oldStatus = _status;
                    _status = value;
                    OnPropertyChanged();
                    
                    // If status changed to completed, set completed date
                    if (_status == TaskStatus.Completed && oldStatus != TaskStatus.Completed)
                    {
                        CompletedDate = DateTime.Now;
                        Progress = 100;
                    }
                    // If status changed from completed to something else, clear completed date
                    else if (oldStatus == TaskStatus.Completed && _status != TaskStatus.Completed)
                    {
                        CompletedDate = DateTime.MinValue;
                    }
                    
                    // If status changed to not started, reset progress
                    if (_status == TaskStatus.NotStarted && Progress > 0)
                    {
                        Progress = 0;
                    }
                    
                    // If status changed to in progress and progress is 0, set to default progress
                    if (_status == TaskStatus.InProgress && Progress == 0)
                    {
                        Progress = 10;
                    }
                }
            }
        }
        
        /// <summary>
        /// Gets or sets the priority of the task
        /// </summary>
        public TaskPriority Priority
        {
            get => _priority;
            set
            {
                if (_priority != value)
                {
                    _priority = value;
                    OnPropertyChanged();
                }
            }
        }
        
        /// <summary>
        /// Gets or sets the progress of the task (0-100)
        /// </summary>
        public int Progress
        {
            get => _progress;
            set
            {
                if (_progress != value)
                {
                    // Ensure progress is between 0 and 100
                    _progress = Math.Max(0, Math.Min(100, value));
                    OnPropertyChanged();
                    
                    // Update status based on progress
                    if (_progress == 0 && _status != TaskStatus.NotStarted)
                    {
                        _status = TaskStatus.NotStarted;
                        OnPropertyChanged(nameof(Status));
                    }
                    else if (_progress == 100 && _status != TaskStatus.Completed)
                    {
                        Status = TaskStatus.Completed;
                    }
                    else if (_progress > 0 && _progress < 100 && _status != TaskStatus.InProgress)
                    {
                        _status = TaskStatus.InProgress;
                        OnPropertyChanged(nameof(Status));
                    }
                }
            }
        }
        
        /// <summary>
        /// Gets or sets the tags for the task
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
        /// Gets or sets the categories for the task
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
        /// Gets or sets the checklist items for the task
        /// </summary>
        public List<TaskChecklistItem> ChecklistItems
        {
            get => _checklistItems ?? (_checklistItems = new List<TaskChecklistItem>());
            set
            {
                _checklistItems = value;
                OnPropertyChanged();
                OnPropertyChanged(nameof(ChecklistProgress));
            }
        }
        
        /// <summary>
        /// Gets or sets whether the task is recurring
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
        /// Gets or sets the recurrence pattern for the task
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
        /// Gets or sets who the task is assigned to
        /// </summary>
        public string AssignedTo
        {
            get => _assignedTo;
            set
            {
                if (_assignedTo != value)
                {
                    _assignedTo = value;
                    OnPropertyChanged();
                }
            }
        }
        
        /// <summary>
        /// Gets or sets who created the task
        /// </summary>
        public string CreatedBy
        {
            get => _createdBy;
            set
            {
                if (_createdBy != value)
                {
                    _createdBy = value;
                    OnPropertyChanged();
                }
            }
        }
        
        /// <summary>
        /// Gets or sets additional notes for the task
        /// </summary>
        public string Notes
        {
            get => _notes;
            set
            {
                if (_notes != value)
                {
                    _notes = value;
                    OnPropertyChanged();
                }
            }
        }
        
        /// <summary>
        /// Gets or sets the color of the task for display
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
        /// Gets or sets the date when the task was created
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
        /// Gets or sets the date when the task was last modified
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
        /// Gets or sets whether the task is archived
        /// </summary>
        public bool IsArchived
        {
            get => _isArchived;
            set
            {
                if (_isArchived != value)
                {
                    _isArchived = value;
                    OnPropertyChanged();
                }
            }
        }
        
        /// <summary>
        /// Gets or sets the ID of the parent task
        /// </summary>
        public string ParentTaskId
        {
            get => _parentTaskId;
            set
            {
                if (_parentTaskId != value)
                {
                    _parentTaskId = value;
                    OnPropertyChanged();
                    OnPropertyChanged(nameof(IsSubtask));
                }
            }
        }
        
        /// <summary>
        /// Gets or sets the IDs of subtasks
        /// </summary>
        public List<string> SubtaskIds
        {
            get => _subtaskIds ?? (_subtaskIds = new List<string>());
            set
            {
                _subtaskIds = value;
                OnPropertyChanged();
                OnPropertyChanged(nameof(HasSubtasks));
            }
        }
        
        /// <summary>
        /// Gets or sets the estimated hours to complete the task
        /// </summary>
        public int EstimatedHours
        {
            get => _estimatedHours;
            set
            {
                if (_estimatedHours != value)
                {
                    _estimatedHours = Math.Max(0, value);
                    OnPropertyChanged();
                }
            }
        }
        
        /// <summary>
        /// Gets or sets the actual hours spent on the task
        /// </summary>
        public int ActualHours
        {
            get => _actualHours;
            set
            {
                if (_actualHours != value)
                {
                    _actualHours = Math.Max(0, value);
                    OnPropertyChanged();
                }
            }
        }
        
        /// <summary>
        /// Gets whether the task is overdue
        /// </summary>
        public bool IsOverdue => Status != TaskStatus.Completed && DueDate != DateTime.MinValue && DueDate < DateTime.Now;
        
        /// <summary>
        /// Gets whether the task is due today
        /// </summary>
        public bool IsToday => DueDate.Date == DateTime.Today;
        
        /// <summary>
        /// Gets whether the task is a subtask
        /// </summary>
        public bool IsSubtask => !string.IsNullOrEmpty(ParentTaskId);
        
        /// <summary>
        /// Gets whether the task has subtasks
        /// </summary>
        public bool HasSubtasks => SubtaskIds != null && SubtaskIds.Count > 0;
        
        /// <summary>
        /// Gets the percentage completion of checklist items
        /// </summary>
        public int ChecklistProgress
        {
            get
            {
                if (ChecklistItems == null || ChecklistItems.Count == 0)
                {
                    return 0;
                }
                
                return (int)Math.Round((double)ChecklistItems.Count(c => c.IsCompleted) / ChecklistItems.Count * 100);
            }
        }
        
        /// <summary>
        /// Gets the number of days remaining until the due date
        /// </summary>
        public int DaysRemaining
        {
            get
            {
                if (DueDate == DateTime.MinValue)
                {
                    return -1; // No due date
                }
                
                if (Status == TaskStatus.Completed)
                {
                    return 0;
                }
                
                int days = (DueDate.Date - DateTime.Today).Days;
                return Math.Max(0, days);
            }
        }
        
        /// <summary>
        /// Gets the percentage of actual hours compared to estimated hours
        /// </summary>
        public int HoursPercentage
        {
            get
            {
                if (EstimatedHours <= 0)
                {
                    return 0;
                }
                
                return (int)Math.Min(100, Math.Round((double)ActualHours / EstimatedHours * 100));
            }
        }
        
        /// <summary>
        /// Creates a new Task instance
        /// </summary>
        public Task()
        {
            Id = Guid.NewGuid().ToString();
            Status = TaskStatus.NotStarted;
            Priority = TaskPriority.Normal;
            Progress = 0;
            CreatedDate = DateTime.Now;
            ModifiedDate = DateTime.Now;
            StartDate = DateTime.Now;
            DueDate = DateTime.Now.AddDays(1);
        }
        
        /// <summary>
        /// Adds a new checklist item to the task
        /// </summary>
        /// <param name="title">The title of the checklist item</param>
        /// <returns>The created checklist item</returns>
        public TaskChecklistItem? AddChecklistItem(string title)
        {
            if (string.IsNullOrEmpty(title))
            {
                return null;
            }
            
            TaskChecklistItem item = new TaskChecklistItem
            {
                TaskId = Id,
                Title = title,
                IsCompleted = false,
                CreatedDate = DateTime.Now
            };
            
            ChecklistItems.Add(item);
            OnPropertyChanged(nameof(ChecklistItems));
            OnPropertyChanged(nameof(ChecklistProgress));
            ModifiedDate = DateTime.Now;
            
            return item;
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
    
    /// <summary>
    /// Represents a checklist item for a task
    /// </summary>
    public class TaskChecklistItem : INotifyPropertyChanged
    {
        private string _id;
        private string _taskId;
        private string _title;
        private bool _isCompleted;
        private DateTime _completedDate;
        private string _assignedTo;
        private DateTime _createdDate;
        
        /// <summary>
        /// Gets or sets the unique identifier of the checklist item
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
        /// Gets or sets the ID of the task this checklist item belongs to
        /// </summary>
        public string TaskId
        {
            get => _taskId;
            set
            {
                if (_taskId != value)
                {
                    _taskId = value;
                    OnPropertyChanged();
                }
            }
        }
        
        /// <summary>
        /// Gets or sets the title of the checklist item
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
        /// Gets or sets whether the checklist item is completed
        /// </summary>
        public bool IsCompleted
        {
            get => _isCompleted;
            set
            {
                if (_isCompleted != value)
                {
                    _isCompleted = value;
                    OnPropertyChanged();
                    
                    // Update completed date based on IsCompleted
                    if (_isCompleted)
                    {
                        CompletedDate = DateTime.Now;
                    }
                    else
                    {
                        CompletedDate = DateTime.MinValue;
                    }
                }
            }
        }
        
        /// <summary>
        /// Gets or sets the date when the checklist item was completed
        /// </summary>
        public DateTime CompletedDate
        {
            get => _completedDate;
            set
            {
                if (_completedDate != value)
                {
                    _completedDate = value;
                    OnPropertyChanged();
                }
            }
        }
        
        /// <summary>
        /// Gets or sets who the checklist item is assigned to
        /// </summary>
        public string AssignedTo
        {
            get => _assignedTo;
            set
            {
                if (_assignedTo != value)
                {
                    _assignedTo = value;
                    OnPropertyChanged();
                }
            }
        }
        
        /// <summary>
        /// Gets or sets the date when the checklist item was created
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
        /// Creates a new TaskChecklistItem instance
        /// </summary>
        public TaskChecklistItem()
        {
            Id = Guid.NewGuid().ToString();
            CreatedDate = DateTime.Now;
        }

        #region INotifyPropertyChanged

        public event PropertyChangedEventHandler? PropertyChanged;

        protected virtual void OnPropertyChanged([CallerMemberName] string? propertyName = null)
        {
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
        }

        #endregion
    }
}
