using System;

namespace Common.Models
{
    /// <summary>
    /// Call information class for active and recent calls
    /// </summary>
    public class CallInfo
    {
        /// <summary>
        /// Gets or sets the call ID
        /// </summary>
        public string CallId { get; set; }
        
        /// <summary>
        /// Gets or sets the phone number
        /// </summary>
        public string PhoneNumber { get; set; }
        
        /// <summary>
        /// Gets or sets the contact name if available
        /// </summary>
        public string ContactName { get; set; }
        
        /// <summary>
        /// Gets or sets the call start time
        /// </summary>
        public DateTime StartTime { get; set; }
        
        /// <summary>
        /// Gets or sets a value indicating whether the call is active
        /// </summary>
        public bool IsActive { get; set; }
        
        /// <summary>
        /// Gets or sets a value indicating whether the call is incoming
        /// </summary>
        public bool IsIncoming { get; set; }
        
        /// <summary>
        /// Gets or sets a value indicating whether the call is on hold
        /// </summary>
        public bool IsOnHold { get; set; }
        
        /// <summary>
        /// Gets or sets a value indicating whether the call is being recorded
        /// </summary>
        public bool IsBeingRecorded { get; set; }
        
        /// <summary>
        /// Gets or sets the duration of the call in seconds
        /// </summary>
        public int DurationSeconds { get; set; }
        
        /// <summary>
        /// Gets or sets the extension used for the call
        /// </summary>
        public string Extension { get; set; }
        
        /// <summary>
        /// Gets or sets a value indicating whether the call was answered
        /// </summary>
        public bool IsAnswered { get; set; }
        
        /// <summary>
        /// Gets or sets the end time of the call if it has ended
        /// </summary>
        public DateTime? EndTime { get; set; }

        /// <summary>
        /// Gets or sets the status of the call
        /// </summary>
        public CallStatus Status { get; set; } = CallStatus.Unknown;
    }
}