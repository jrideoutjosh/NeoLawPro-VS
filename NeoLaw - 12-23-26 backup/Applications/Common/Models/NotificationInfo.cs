using System;
using System.Collections.Generic;

namespace Common.Models
{
    /// <summary>
    /// Represents notification information
    /// </summary>
    public class NotificationInfo
    {
        /// <summary>
        /// Gets or sets the notification ID
        /// </summary>
        public string Id { get; set; }
        
        /// <summary>
        /// Gets or sets the notification type
        /// </summary>
        public NotificationType Type { get; set; }
        
        /// <summary>
        /// Gets or sets the notification title
        /// </summary>
        public string Title { get; set; }
        
        /// <summary>
        /// Gets or sets the notification message
        /// </summary>
        public string Message { get; set; }
        
        /// <summary>
        /// Gets or sets the notification timestamp
        /// </summary>
        public DateTime Timestamp { get; set; }
        
        /// <summary>
        /// Gets or sets the notification expiration time
        /// </summary>
        public DateTime? ExpirationTime { get; set; }
        
        /// <summary>
        /// Gets or sets the notification priority
        /// </summary>
        public NotificationPriority Priority { get; set; }
        
        /// <summary>
        /// Gets or sets the notification source ID
        /// </summary>
        public string SourceId { get; set; }
        
        /// <summary>
        /// Gets or sets the user ID
        /// </summary>
        public int? UserId { get; set; }
        
        /// <summary>
        /// Gets or sets a value indicating whether the notification is read
        /// </summary>
        public bool IsRead { get; set; }
        
        /// <summary>
        /// Gets or sets a value indicating whether the notification is expired
        /// </summary>
        public bool IsExpired { get; set; }
        
        /// <summary>
        /// Gets or sets the read timestamp
        /// </summary>
        public DateTime? ReadTimestamp { get; set; }
        
        /// <summary>
        /// Gets or sets the notification action URL
        /// </summary>
        public string ActionUrl { get; set; }
        
        /// <summary>
        /// Gets or sets the notification action text
        /// </summary>
        public string ActionText { get; set; }
        
        /// <summary>
        /// Gets or sets the notification icon
        /// </summary>
        public string Icon { get; set; }
        
        /// <summary>
        /// Gets or sets the notification color
        /// </summary>
        public string Color { get; set; }
        
        /// <summary>
        /// Gets or sets the related entity type
        /// </summary>
        public string RelatedEntityType { get; set; }
        
        /// <summary>
        /// Gets or sets the related entity ID
        /// </summary>
        public string RelatedEntityId { get; set; }
        
        /// <summary>
        /// Gets or sets a value indicating whether the notification requires user acknowledgment
        /// </summary>
        public bool RequiresAcknowledgment { get; set; }
        
        /// <summary>
        /// Gets or sets a value indicating whether the notification has been acknowledged
        /// </summary>
        public bool IsAcknowledged { get; set; }
        
        /// <summary>
        /// Gets or sets the acknowledgment timestamp
        /// </summary>
        public DateTime? AcknowledgmentTimestamp { get; set; }
        
        /// <summary>
        /// Gets or sets the update information
        /// </summary>
        public UpdateInfo UpdateInfo { get; set; }
        
        /// <summary>
        /// Gets or sets a value indicating whether this is an emergency filing
        /// </summary>
        public bool IsEmergencyFiling { get; set; }
        
        /// <summary>
        /// Gets or sets additional data
        /// </summary>
        public Dictionary<string, object> AdditionalData { get; set; }
        
        /// <summary>
        /// Gets or sets a value indicating whether the notification should be shown on mobile devices
        /// </summary>
        public bool ShowOnMobile { get; set; }
        
        /// <summary>
        /// Gets or sets a value indicating whether the notification should be sent via email
        /// </summary>
        public bool SendViaEmail { get; set; }
        
        /// <summary>
        /// Gets or sets a value indicating whether the notification should be sent via SMS
        /// </summary>
        public bool SendViaSms { get; set; }
        
        /// <summary>
        /// Gets or sets a value indicating whether the notification has been sent via email
        /// </summary>
        public bool IsSentViaEmail { get; set; }
        
        /// <summary>
        /// Gets or sets a value indicating whether the notification has been sent via SMS
        /// </summary>
        public bool IsSentViaSms { get; set; }
        
        /// <summary>
        /// Gets or sets the email sent timestamp
        /// </summary>
        public DateTime? EmailSentTimestamp { get; set; }
        
        /// <summary>
        /// Gets or sets the SMS sent timestamp
        /// </summary>
        public DateTime? SmsSentTimestamp { get; set; }
        
        /// <summary>
        /// Gets a formatted time ago string
        /// </summary>
        public string TimeAgo
        {
            get
            {
                var timeSpan = DateTime.Now - Timestamp;
                
                if (timeSpan.TotalSeconds < 60)
                {
                    return "just now";
                }
                
                if (timeSpan.TotalMinutes < 60)
                {
                    return $"{(int)timeSpan.TotalMinutes} minute{((int)timeSpan.TotalMinutes != 1 ? "s" : "")} ago";
                }
                
                if (timeSpan.TotalHours < 24)
                {
                    return $"{(int)timeSpan.TotalHours} hour{((int)timeSpan.TotalHours != 1 ? "s" : "")} ago";
                }
                
                if (timeSpan.TotalDays < 7)
                {
                    return $"{(int)timeSpan.TotalDays} day{((int)timeSpan.TotalDays != 1 ? "s" : "")} ago";
                }
                
                if (timeSpan.TotalDays < 30)
                {
                    return $"{(int)(timeSpan.TotalDays / 7)} week{((int)(timeSpan.TotalDays / 7) != 1 ? "s" : "")} ago";
                }
                
                if (timeSpan.TotalDays < 365)
                {
                    return $"{(int)(timeSpan.TotalDays / 30)} month{((int)(timeSpan.TotalDays / 30) != 1 ? "s" : "")} ago";
                }
                
                return $"{(int)(timeSpan.TotalDays / 365)} year{((int)(timeSpan.TotalDays / 365) != 1 ? "s" : "")} ago";
            }
        }
        
        /// <summary>
        /// Gets the icon based on the notification type
        /// </summary>
        public string TypeIcon
        {
            get
            {
                switch (Type)
                {
                    case NotificationType.CalendarReminder:
                        return "calendar";
                        
                    case NotificationType.TaskReminder:
                        return "task";
                        
                    case NotificationType.CourtFiling:
                        return "gavel";
                        
                    case NotificationType.PhoneCall:
                        return "phone";
                        
                    case NotificationType.BillingPrompt:
                        return "money";
                        
                    case NotificationType.SystemUpdate:
                        return "update";
                        
                    case NotificationType.EmergencyAlert:
                        return "warning";
                        
                    case NotificationType.PermissionDenied:
                        return "lock";
                        
                    default:
                        return "notification";
                }
            }
        }
        
        /// <summary>
        /// Gets the color based on the notification priority
        /// </summary>
        public string PriorityColor
        {
            get
            {
                switch (Priority)
                {
                    case NotificationPriority.Low:
                        return "#808080"; // Gray
                        
                    case NotificationPriority.Normal:
                        return "#2196F3"; // Blue
                        
                    case NotificationPriority.High:
                        return "#FFA500"; // Orange
                        
                    case NotificationPriority.Critical:
                        return "#FF0000"; // Red
                        
                    case NotificationPriority.Emergency:
                        return "#9C27B0"; // Purple
                        
                    default:
                        return "#2196F3"; // Blue
                }
            }
        }
        
        /// <summary>
        /// Initializes a new instance of the NotificationInfo class
        /// </summary>
        public NotificationInfo()
        {
            Id = Guid.NewGuid().ToString();
            Timestamp = DateTime.Now;
            Priority = NotificationPriority.Normal;
            IsRead = false;
            IsExpired = false;
            RequiresAcknowledgment = false;
            IsAcknowledged = false;
            ShowOnMobile = true;
            AdditionalData = new Dictionary<string, object>();
        }
    }
    
    /// <summary>
    /// Represents an update information
    /// </summary>
    public class UpdateInfo
    {
        /// <summary>
        /// Gets or sets the update ID
        /// </summary>
        public string UpdateId { get; set; }
        
        /// <summary>
        /// Gets or sets the update version
        /// </summary>
        public string Version { get; set; }
        
        /// <summary>
        /// Gets or sets the update title
        /// </summary>
        public string Title { get; set; }
        
        /// <summary>
        /// Gets or sets the update description
        /// </summary>
        public string Description { get; set; }
        
        /// <summary>
        /// Gets or sets the update release notes
        /// </summary>
        public string ReleaseNotes { get; set; }
        
        /// <summary>
        /// Gets or sets the update download URL
        /// </summary>
        public string DownloadUrl { get; set; }
        
        /// <summary>
        /// Gets or sets the update size in bytes
        /// </summary>
        public long SizeBytes { get; set; }
        
        /// <summary>
        /// Gets or sets a value indicating whether the update is required
        /// </summary>
        public bool IsRequired { get; set; }
        
        /// <summary>
        /// Gets or sets a value indicating whether the update is a security update
        /// </summary>
        public bool IsSecurityUpdate { get; set; }
        
        /// <summary>
        /// Gets or sets the update release date
        /// </summary>
        public DateTime ReleaseDate { get; set; }
        
        /// <summary>
        /// Gets the formatted update size
        /// </summary>
        public string FormattedSize
        {
            get
            {
                string[] suffixes = { "B", "KB", "MB", "GB", "TB" };
                int suffixIndex = 0;
                double size = SizeBytes;
                
                while (size >= 1024 && suffixIndex < suffixes.Length - 1)
                {
                    size /= 1024;
                    suffixIndex++;
                }
                
                return $"{size:0.##} {suffixes[suffixIndex]}";
            }
        }
    }
    
    /// <summary>
    /// Represents a notification type
    /// </summary>
    public enum NotificationType
    {
        /// <summary>
        /// Calendar reminder
        /// </summary>
        CalendarReminder,
        
        /// <summary>
        /// Task reminder
        /// </summary>
        TaskReminder,
        
        /// <summary>
        /// Court filing
        /// </summary>
        CourtFiling,
        
        /// <summary>
        /// Phone call
        /// </summary>
        PhoneCall,
        
        /// <summary>
        /// Billing prompt
        /// </summary>
        BillingPrompt,
        
        /// <summary>
        /// System update
        /// </summary>
        SystemUpdate,
        
        /// <summary>
        /// Emergency alert
        /// </summary>
        EmergencyAlert,
        
        /// <summary>
        /// Permission denied
        /// </summary>
        PermissionDenied,
        
        /// <summary>
        /// General notification
        /// </summary>
        General
    }
    
    /// <summary>
    /// Represents a notification priority
    /// </summary>
    public enum NotificationPriority
    {
        /// <summary>
        /// Low priority
        /// </summary>
        Low,
        
        /// <summary>
        /// Normal priority
        /// </summary>
        Normal,
        
        /// <summary>
        /// High priority
        /// </summary>
        High,
        
        /// <summary>
        /// Critical priority
        /// </summary>
        Critical,
        
        /// <summary>
        /// Emergency priority
        /// </summary>
        Emergency
    }
}