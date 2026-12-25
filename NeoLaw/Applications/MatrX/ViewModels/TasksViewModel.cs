using System;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Runtime.CompilerServices;
using MatrX.Models;

namespace MatrX.ViewModels
{
    /// <summary>
    /// ViewModel for the Tasks view
    /// </summary>
    public class TasksViewModel : ViewModelBase
    {
        private ObservableCollection<Task> _tasks;
        private string _filterText;
        private bool _showCompletedTasks;

        /// <summary>
        /// Gets or sets the collection of tasks
        /// </summary>
        public ObservableCollection<Task> Tasks
        {
            get => _tasks;
            set => SetProperty(ref _tasks, value);
        }

        /// <summary>
        /// Gets or sets the filter text
        /// </summary>
        public string FilterText
        {
            get => _filterText;
            set
            {
                if (SetProperty(ref _filterText, value))
                {
                    FilterTasks();
                }
            }
        }

        /// <summary>
        /// Gets or sets a value indicating whether to show completed tasks
        /// </summary>
        public bool ShowCompletedTasks
        {
            get => _showCompletedTasks;
            set
            {
                if (SetProperty(ref _showCompletedTasks, value))
                {
                    FilterTasks();
                }
            }
        }

        /// <summary>
        /// Initializes a new instance of the TasksViewModel class
        /// </summary>
        public TasksViewModel()
        {
            // Initialize properties
            _tasks = new ObservableCollection<Task>();
            _filterText = string.Empty;
            _showCompletedTasks = true;

            // Load sample data
            LoadSampleData();
        }

        /// <summary>
        /// Loads sample task data
        /// </summary>
        private void LoadSampleData()
        {
            // Add sample tasks
            Tasks.Add(new Task { Title = "Prepare client presentation", Description = "Finalize slides for Johnson case", DueDate = DateTime.Now.AddDays(1), Priority = TaskPriority.High });
            Tasks.Add(new Task { Title = "Review contract documents", Description = "Go through the revised terms", DueDate = DateTime.Now.AddDays(2), Status = TaskStatus.InProgress, Progress = 40 });
            Tasks.Add(new Task { Title = "File monthly reports", Description = "Submit expense reports by end of day", DueDate = DateTime.Today, Priority = TaskPriority.Urgent });
            Tasks.Add(new Task { Title = "Call with marketing team", Description = "Discuss new branding guidelines", DueDate = DateTime.Now.AddDays(3), Status = TaskStatus.NotStarted });
            Tasks.Add(new Task { Title = "Schedule team building", Description = "Book venue for department event", DueDate = DateTime.Now.AddDays(5), Status = TaskStatus.InProgress, Progress = 30 });
            Tasks.Add(new Task { Title = "Update case management system", Description = "Apply latest patches and updates", DueDate = DateTime.Now.AddDays(1), Status = TaskStatus.Completed, Progress = 100 });
            Tasks.Add(new Task { Title = "Client follow-up calls", Description = "Touch base with recent clients", DueDate = DateTime.Now.AddDays(2), Priority = TaskPriority.Normal });
            Tasks.Add(new Task { Title = "Review billing statements", Description = "Verify hours logged for current month", DueDate = DateTime.Now.AddDays(3), Status = TaskStatus.NotStarted, Priority = TaskPriority.High });
        }

        /// <summary>
        /// Filters the tasks based on current filter settings
        /// </summary>
        private void FilterTasks()
        {
            // Implementation would filter tasks based on FilterText and ShowCompletedTasks
            // This is a placeholder for actual implementation
        }


    }
}