using System;
using System.Collections.Generic;

namespace Common.Models
{
    /// <summary>
    /// Call log information for logging calls to the database
    /// </summary>
    public class CallLogInfo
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
        /// Gets or sets the extension used for the call
        /// </summary>
        public string Extension { get; set; }
        
        /// <summary>
        /// Gets or sets the call start time
        /// </summary>
        public DateTime StartTime { get; set; }
        
        /// <summary>
        /// Gets or sets the call end time
        /// </summary>
        public DateTime? EndTime { get; set; }
        
        /// <summary>
        /// Gets or sets the duration of the call in seconds
        /// </summary>
        public int DurationSeconds { get; set; }
        
        /// <summary>
        /// Gets or sets a value indicating whether the call was incoming
        /// </summary>
        public bool IsIncoming { get; set; }
        
        /// <summary>
        /// Gets or sets a value indicating whether the call was answered
        /// </summary>
        public bool IsAnswered { get; set; }
        
        /// <summary>
        /// Gets or sets a value indicating whether the call was recorded
        /// </summary>
        public bool IsRecorded { get; set; }
        
        /// <summary>
        /// Gets or sets the recording file path if available
        /// </summary>
        public string RecordingPath { get; set; }
        
        /// <summary>
        /// Gets or sets a value indicating the call status
        /// </summary>
        public CallStatus Status { get; set; }
        
        /// <summary>
        /// Gets or sets the user ID who handled the call
        /// </summary>
        public int UserId { get; set; }
        
        /// <summary>
        /// Gets or sets the username who handled the call
        /// </summary>
        public string Username { get; set; }
        
        /// <summary>
        /// Gets or sets the notes associated with the call
        /// </summary>
        public string Notes { get; set; }
        
        /// <summary>
        /// Gets or sets the case ID if the call is associated with a case
        /// </summary>
        public int? CaseId { get; set; }
        
        /// <summary>
        /// Gets or sets the client ID if the call is associated with a client
        /// </summary>
        public int? ClientId { get; set; }
        
        /// <summary>
        /// Gets or sets optional metadata associated with the call
        /// </summary>
        public Dictionary<string, string> Metadata { get; set; }
        
        /// <summary>
        /// Creates a new instance of the CallLogInfo class
        /// </summary>
        public CallLogInfo()
        {
            Metadata = new Dictionary<string, string>();
            StartTime = DateTime.Now;
            Status = CallStatus.Unknown;
        }
        
        /// <summary>
        /// Creates a call log info from a call info
        /// </summary>
        /// <param name="callInfo">The call info to create the call log from</param>
        /// <returns>A new call log info</returns>
        public static CallLogInfo FromCallInfo(CallInfo callInfo)
        {
            if (callInfo == null)
            {
                return null;
            }
            
            return new CallLogInfo
            {
                CallId = callInfo.CallId,
                PhoneNumber = callInfo.PhoneNumber,
                ContactName = callInfo.ContactName,
                Extension = callInfo.Extension,
                StartTime = callInfo.StartTime,
                EndTime = callInfo.EndTime,
                DurationSeconds = callInfo.DurationSeconds,
                IsIncoming = callInfo.IsIncoming,
                IsAnswered = callInfo.IsAnswered,
                Status = callInfo.Status
            };
        }
    }
}