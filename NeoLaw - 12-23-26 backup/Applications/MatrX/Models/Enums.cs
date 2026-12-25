using System.Linq;
using System.Runtime.CompilerServices;
using System.ComponentModel;
using System.Collections.Generic;
using System;

namespace MatrX.Models
{
    /// <summary>
    /// Represents the frequency of a recurrence pattern
    /// </summary>
    public enum RecurrenceFrequency
    {
        Daily,
        Weekly,
        Monthly,
        Yearly
    }
    
    /// <summary>
    /// Represents the status of an event
    /// </summary>
    public enum EventStatus
    {
        Tentative,
        Confirmed,
        Cancelled
    }
    
    /// <summary>
    /// Represents the importance of an event
    /// </summary>
    public enum EventImportance
    {
        Low,
        Normal,
        High
    }
    
    /// <summary>
    /// Represents the status of a task
    /// </summary>
    public enum TaskStatus
    {
        NotStarted,
        InProgress,
        Completed,
        OnHold,
        Cancelled
    }
    
    /// <summary>
    /// Represents the priority of a task
    /// </summary>
    public enum TaskPriority
    {
        Low,
        Normal,
        High,
        Urgent,
        Critical
    }
}