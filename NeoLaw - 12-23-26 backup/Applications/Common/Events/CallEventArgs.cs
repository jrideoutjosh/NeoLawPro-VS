using System;
using Common.Models;

namespace Common.Events
{
    /// <summary>
    /// Event arguments for call events
    /// </summary>
    public class CallEventArgs : EventArgs
    {
        /// <summary>
        /// Gets or sets the call
        /// </summary>
        public CallInfo Call { get; set; }
    }
}