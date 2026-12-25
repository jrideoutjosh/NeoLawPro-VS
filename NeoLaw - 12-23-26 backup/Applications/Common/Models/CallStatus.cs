namespace Common.Models
{
    /// <summary>
    /// Call status enumeration
    /// </summary>
    public enum CallStatus
    {
        /// <summary>
        /// Unknown call status
        /// </summary>
        Unknown = 0,
        
        /// <summary>
        /// Call is being initiated
        /// </summary>
        Initiating = 1,
        
        /// <summary>
        /// Call is ringing
        /// </summary>
        Ringing = 2,
        
        /// <summary>
        /// Call is in progress
        /// </summary>
        InProgress = 3,
        
        /// <summary>
        /// Call is on hold
        /// </summary>
        OnHold = 4,
        
        /// <summary>
        /// Call has ended
        /// </summary>
        Ended = 5,
        
        /// <summary>
        /// Call has failed
        /// </summary>
        Failed = 6,
        
        /// <summary>
        /// Call is being transferred
        /// </summary>
        Transferring = 7,
        
        /// <summary>
        /// Call has been transferred
        /// </summary>
        Transferred = 8
    }
}