using System;
using System.Collections.Generic;

namespace Common.Models
{
    /// <summary>
    /// Represents the In/Out board status of a firm member
    /// </summary>
    public class PersonnelStatus
    {
        /// <summary>
        /// Username of the personnel
        /// </summary>
        public string Username { get; set; }
        
        /// <summary>
        /// Current status (0 = In, 1 = Out, 2 = Court, 3 = Deposition, 4 = Meeting, 5 = Lunch, 6 = Personal, 7 = Working Remotely, 8 = Vacation, 9 = Sick)
        /// </summary>
        public int Status { get; set; }
        
        /// <summary>
        /// Optional message or notes about the status
        /// </summary>
        public string StatusMessage { get; set; }
        
        /// <summary>
        /// When the status was last updated
        /// </summary>
        public DateTime LastUpdated { get; set; }
        
        /// <summary>
        /// Expected return time (if applicable)
        /// </summary>
        public DateTime? ExpectedReturn { get; set; }
        
        /// <summary>
        /// Location (if applicable)
        /// </summary>
        public string Location { get; set; }
        
        /// <summary>
        /// Contact number (if applicable)
        /// </summary>
        public string ContactNumber { get; set; }
        
        /// <summary>
        /// Whether the person is available for calls (even when out)
        /// </summary>
        public bool AvailableForCalls { get; set; } = false;
        
        /// <summary>
        /// ID of a related calendar event (if this status is linked to an event)
        /// </summary>
        public int? LinkedEventId { get; set; }
        
        /// <summary>
        /// Username of person who last updated the status
        /// </summary>
        public string UpdatedBy { get; set; }
        
        /// <summary>
        /// Whether the status was manually set
        /// </summary>
        public bool ManuallySet { get; set; } = true;
        
        /// <summary>
        /// History of status changes
        /// </summary>
        public List<StatusHistoryEntry> StatusHistory { get; set; } = new List<StatusHistoryEntry>();
    }
    
    /// <summary>
    /// Represents a status history entry for audit trail
    /// </summary>
    public class StatusHistoryEntry
    {
        /// <summary>
        /// Previous status
        /// </summary>
        public int PreviousStatus { get; set; }
        
        /// <summary>
        /// New status
        /// </summary>
        public int NewStatus { get; set; }
        
        /// <summary>
        /// When the status changed
        /// </summary>
        public DateTime Timestamp { get; set; }
        
        /// <summary>
        /// Username of person who updated the status
        /// </summary>
        public string UpdatedBy { get; set; }
        
        /// <summary>
        /// Previous status message
        /// </summary>
        public string PreviousMessage { get; set; }
        
        /// <summary>
        /// New status message
        /// </summary>
        public string NewMessage { get; set; }
        
        /// <summary>
        /// Whether the update was automatic (from calendar) or manual
        /// </summary>
        public bool WasAutomatic { get; set; }
    }
    
    /// <summary>
    /// Represents the entire In/Out Board for the firm
    /// </summary>
    public class InOutBoard
    {
        /// <summary>
        /// Collection of personnel statuses
        /// </summary>
        public List<PersonnelStatus> Statuses { get; set; } = new List<PersonnelStatus>();
        
        /// <summary>
        /// Last time the board was updated
        /// </summary>
        public DateTime LastUpdated { get; set; }
        
        /// <summary>
        /// Username of the person who last updated the board
        /// </summary>
        public string LastUpdatedBy { get; set; }
        
        /// <summary>
        /// List of custom status options defined for this firm
        /// </summary>
        public List<CustomStatusOption> CustomStatusOptions { get; set; } = new List<CustomStatusOption>();
        
        /// <summary>
        /// Firm-specific settings for the In/Out board
        /// </summary>
        public InOutBoardSettings Settings { get; set; } = new InOutBoardSettings();
    }
    
    /// <summary>
    /// Custom status option that can be configured by a firm
    /// </summary>
    public class CustomStatusOption
    {
        /// <summary>
        /// Status ID
        /// </summary>
        public int Id { get; set; }
        
        /// <summary>
        /// Display name for the status
        /// </summary>
        public string Name { get; set; }
        
        /// <summary>
        /// Color associated with this status
        /// </summary>
        public string Color { get; set; }
        
        /// <summary>
        /// Icon name or path associated with this status
        /// </summary>
        public string Icon { get; set; }
        
        /// <summary>
        /// Whether this status requires a return time
        /// </summary>
        public bool RequiresReturnTime { get; set; } = false;
        
        /// <summary>
        /// Whether this status requires a location
        /// </summary>
        public bool RequiresLocation { get; set; } = false;
        
        /// <summary>
        /// Whether this status requires contact information
        /// </summary>
        public bool RequiresContact { get; set; } = false;
        
        /// <summary>
        /// Whether this status is active (can be used) or disabled
        /// </summary>
        public bool IsActive { get; set; } = true;
    }
    
    /// <summary>
    /// Settings for the In/Out board
    /// </summary>
    public class InOutBoardSettings
    {
        /// <summary>
        /// Whether to show attorney initials instead of full names
        /// </summary>
        public bool UseAttorneyInitials { get; set; } = true;
        
        /// <summary>
        /// Whether to automatically update status from calendar events
        /// </summary>
        public bool AutoUpdateFromCalendar { get; set; } = true;
        
        /// <summary>
        /// Whether to display the history of status changes
        /// </summary>
        public bool ShowStatusHistory { get; set; } = false;
        
        /// <summary>
        /// Number of days to keep status history
        /// </summary>
        public int StatusHistoryRetentionDays { get; set; } = 30;
        
        /// <summary>
        /// Whether to show a "time since" indicator for statuses
        /// </summary>
        public bool ShowTimeSinceStatus { get; set; } = true;
        
        /// <summary>
        /// Whether to highlight overdue returns in red
        /// </summary>
        public bool HighlightOverdueReturns { get; set; } = true;
        
        /// <summary>
        /// Whether to automatically reset statuses at the start of the day
        /// </summary>
        public bool AutoResetAtStartOfDay { get; set; } = true;
        
        /// <summary>
        /// Time to reset statuses (if AutoResetAtStartOfDay is true)
        /// </summary>
        public TimeSpan DailyResetTime { get; set; } = new TimeSpan(7, 0, 0); // 7:00 AM
        
        /// <summary>
        /// Whether status changes generate notifications
        /// </summary>
        public bool EnableNotifications { get; set; } = true;
        
        /// <summary>
        /// Whether users can update their own status remotely
        /// </summary>
        public bool AllowRemoteStatusUpdates { get; set; } = true;
        
        /// <summary>
        /// Which user roles can manage the board settings
        /// </summary>
        public List<string> AdminRoles { get; set; } = new List<string> { "Administrator", "Office Manager" };
        
        /// <summary>
        /// Which user roles can update statuses for others
        /// </summary>
        public List<string> StatusManagerRoles { get; set; } = new List<string> { "Administrator", "Office Manager", "Receptionist" };
    }
}