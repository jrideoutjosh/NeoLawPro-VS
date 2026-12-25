using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using Common.Models;

namespace Common.Services
{
    /// <summary>
    /// Service for managing the In/Out Board in the application
    /// </summary>
    public class InOutBoardService
    {
        private InOutBoard _board;
        
        // Standard status options
        private static readonly Dictionary<int, string> StandardStatuses = new Dictionary<int, string>
        {
            { 0, "In" },
            { 1, "Out" },
            { 2, "Court" },
            { 3, "Deposition" },
            { 4, "Meeting" },
            { 5, "Lunch" },
            { 6, "Personal" },
            { 7, "Working Remotely" },
            { 8, "Vacation" },
            { 9, "Sick" }
        };
        
        public InOutBoardService()
        {
            _board = new InOutBoard
            {
                LastUpdated = DateTime.Now,
                LastUpdatedBy = "System",
                CustomStatusOptions = new List<CustomStatusOption>
                {
                    new CustomStatusOption { Id = 0, Name = "In", Color = "#28a745", Icon = "check-circle", IsActive = true },
                    new CustomStatusOption { Id = 1, Name = "Out", Color = "#dc3545", Icon = "times-circle", IsActive = true },
                    new CustomStatusOption { Id = 2, Name = "Court", Color = "#6f42c1", Icon = "gavel", RequiresLocation = true, RequiresReturnTime = true, IsActive = true },
                    new CustomStatusOption { Id = 3, Name = "Deposition", Color = "#fd7e14", Icon = "microphone", RequiresLocation = true, RequiresReturnTime = true, IsActive = true },
                    new CustomStatusOption { Id = 4, Name = "Meeting", Color = "#17a2b8", Icon = "users", RequiresLocation = true, RequiresReturnTime = true, IsActive = true },
                    new CustomStatusOption { Id = 5, Name = "Lunch", Color = "#20c997", Icon = "utensils", RequiresReturnTime = true, IsActive = true },
                    new CustomStatusOption { Id = 6, Name = "Personal", Color = "#6c757d", Icon = "user", RequiresReturnTime = true, IsActive = true },
                    new CustomStatusOption { Id = 7, Name = "Working Remotely", Color = "#007bff", Icon = "laptop-house", RequiresContact = true, IsActive = true },
                    new CustomStatusOption { Id = 8, Name = "Vacation", Color = "#ffc107", Icon = "umbrella-beach", RequiresReturnTime = true, IsActive = true },
                    new CustomStatusOption { Id = 9, Name = "Sick", Color = "#e83e8c", Icon = "thermometer-three-quarters", RequiresReturnTime = true, IsActive = true }
                }
            };
        }
        
        /// <summary>
        /// Gets the entire In/Out board
        /// </summary>
        /// <returns>The In/Out board</returns>
        public InOutBoard GetBoard()
        {
            return _board;
        }
        
        /// <summary>
        /// Gets the status of a specific person
        /// </summary>
        /// <param name="username">Username of the person</param>
        /// <returns>The person's status, or null if not found</returns>
        public PersonnelStatus GetPersonStatus(string username)
        {
            return _board.Statuses.FirstOrDefault(s => s.Username == username);
        }
        
        /// <summary>
        /// Gets all personnel with a specific status
        /// </summary>
        /// <param name="statusId">Status ID to filter by</param>
        /// <returns>List of personnel with the specified status</returns>
        public List<PersonnelStatus> GetPersonnelByStatus(int statusId)
        {
            return _board.Statuses.Where(s => s.Status == statusId).ToList();
        }
        
        /// <summary>
        /// Gets all personnel who are expected to return by a specific time
        /// </summary>
        /// <param name="returnBy">Maximum return time</param>
        /// <returns>List of personnel expected to return by the specified time</returns>
        public List<PersonnelStatus> GetPersonnelByReturnTime(DateTime returnBy)
        {
            return _board.Statuses
                .Where(s => s.Status != 0 && s.ExpectedReturn.HasValue && s.ExpectedReturn.Value <= returnBy)
                .ToList();
        }
        
        /// <summary>
        /// Gets all personnel who are overdue to return
        /// </summary>
        /// <returns>List of personnel who are overdue to return</returns>
        public List<PersonnelStatus> GetOverduePersonnel()
        {
            var now = DateTime.Now;
            return _board.Statuses
                .Where(s => s.Status != 0 && s.ExpectedReturn.HasValue && s.ExpectedReturn.Value < now)
                .ToList();
        }
        
        /// <summary>
        /// Gets all personnel available for calls
        /// </summary>
        /// <returns>List of personnel available for calls</returns>
        public List<PersonnelStatus> GetPersonnelAvailableForCalls()
        {
            return _board.Statuses
                .Where(s => s.Status == 0 || s.AvailableForCalls)
                .ToList();
        }
        
        /// <summary>
        /// Gets all custom status options
        /// </summary>
        /// <returns>List of custom status options</returns>
        public List<CustomStatusOption> GetCustomStatusOptions()
        {
            return _board.CustomStatusOptions;
        }
        
        /// <summary>
        /// Gets active custom status options
        /// </summary>
        /// <returns>List of active custom status options</returns>
        public List<CustomStatusOption> GetActiveStatusOptions()
        {
            return _board.CustomStatusOptions.Where(o => o.IsActive).ToList();
        }
        
        /// <summary>
        /// Gets the In/Out board settings
        /// </summary>
        /// <returns>The settings</returns>
        public InOutBoardSettings GetSettings()
        {
            return _board.Settings;
        }
        
        /// <summary>
        /// Updates the In/Out board settings
        /// </summary>
        /// <param name="settings">New settings</param>
        /// <param name="updatedBy">Username of the person making the update</param>
        /// <returns>True if successful</returns>
        public bool UpdateSettings(InOutBoardSettings settings, string updatedBy)
        {
            if (settings == null)
                throw new ArgumentNullException(nameof(settings));
                
            _board.Settings = settings;
            _board.LastUpdated = DateTime.Now;
            _board.LastUpdatedBy = updatedBy;
            
            return true;
        }
        
        /// <summary>
        /// Adds a new person to the In/Out board
        /// </summary>
        /// <param name="username">Username of the person to add</param>
        /// <param name="updatedBy">Username of the person making the update</param>
        /// <returns>True if successful, false if person already exists</returns>
        public bool AddPerson(string username, string updatedBy)
        {
            if (string.IsNullOrWhiteSpace(username))
                throw new ArgumentException("Username cannot be empty", nameof(username));
                
            if (_board.Statuses.Any(s => s.Username == username))
                return false;
                
            var now = DateTime.Now;
            
            var newStatus = new PersonnelStatus
            {
                Username = username,
                Status = 0, // In by default
                StatusMessage = "Available",
                LastUpdated = now,
                UpdatedBy = updatedBy,
                ManuallySet = true
            };
            
            // Add initial status history entry
            newStatus.StatusHistory.Add(new StatusHistoryEntry
            {
                PreviousStatus = -1, // -1 indicates initial status
                NewStatus = 0,
                Timestamp = now,
                UpdatedBy = updatedBy,
                PreviousMessage = "",
                NewMessage = "Available",
                WasAutomatic = false
            });
            
            _board.Statuses.Add(newStatus);
            _board.LastUpdated = now;
            _board.LastUpdatedBy = updatedBy;
            
            return true;
        }
        
        /// <summary>
        /// Removes a person from the In/Out board
        /// </summary>
        /// <param name="username">Username of the person to remove</param>
        /// <param name="updatedBy">Username of the person making the update</param>
        /// <returns>True if successful, false if person not found</returns>
        public bool RemovePerson(string username, string updatedBy)
        {
            var status = GetPersonStatus(username);
            if (status == null)
                return false;
                
            _board.Statuses.Remove(status);
            _board.LastUpdated = DateTime.Now;
            _board.LastUpdatedBy = updatedBy;
            
            return true;
        }
        
        /// <summary>
        /// Updates a person's status on the In/Out board
        /// </summary>
        /// <param name="username">Username of the person</param>
        /// <param name="statusId">New status ID</param>
        /// <param name="statusMessage">New status message</param>
        /// <param name="expectedReturn">Expected return time (if applicable)</param>
        /// <param name="location">Location (if applicable)</param>
        /// <param name="contactNumber">Contact number (if applicable)</param>
        /// <param name="availableForCalls">Whether available for calls</param>
        /// <param name="updatedBy">Username of the person making the update</param>
        /// <param name="isAutomatic">Whether this is an automatic update (e.g., from calendar)</param>
        /// <returns>True if successful, false if person not found</returns>
        public bool UpdatePersonStatus(
            string username,
            int statusId,
            string statusMessage,
            DateTime? expectedReturn,
            string location,
            string contactNumber,
            bool availableForCalls,
            string updatedBy,
            bool isAutomatic = false)
        {
            var status = GetPersonStatus(username);
            if (status == null)
                return false;
                
            // Validate status ID
            if (!StandardStatuses.ContainsKey(statusId) && 
                !_board.CustomStatusOptions.Any(o => o.Id == statusId && o.IsActive))
            {
                throw new ArgumentException($"Invalid status ID: {statusId}", nameof(statusId));
            }
            
            // Get the status option to check requirements
            var statusOption = _board.CustomStatusOptions.FirstOrDefault(o => o.Id == statusId);
            
            // Validate required fields based on status option
            if (statusOption != null)
            {
                if (statusOption.RequiresReturnTime && !expectedReturn.HasValue)
                {
                    throw new ArgumentException("Return time is required for this status", nameof(expectedReturn));
                }
                
                if (statusOption.RequiresLocation && string.IsNullOrWhiteSpace(location))
                {
                    throw new ArgumentException("Location is required for this status", nameof(location));
                }
                
                if (statusOption.RequiresContact && string.IsNullOrWhiteSpace(contactNumber))
                {
                    throw new ArgumentException("Contact number is required for this status", nameof(contactNumber));
                }
            }
            
            var now = DateTime.Now;
            
            // Create history entry
            var historyEntry = new StatusHistoryEntry
            {
                PreviousStatus = status.Status,
                NewStatus = statusId,
                Timestamp = now,
                UpdatedBy = updatedBy,
                PreviousMessage = status.StatusMessage,
                NewMessage = statusMessage,
                WasAutomatic = isAutomatic
            };
            
            // Update status
            status.Status = statusId;
            status.StatusMessage = statusMessage;
            status.ExpectedReturn = expectedReturn;
            status.Location = location;
            status.ContactNumber = contactNumber;
            status.AvailableForCalls = availableForCalls;
            status.LastUpdated = now;
            status.UpdatedBy = updatedBy;
            status.ManuallySet = !isAutomatic;
            
            // Update linked event if automatic and not manually overridden
            if (isAutomatic && !status.ManuallySet)
            {
                // In a real implementation, we would update the linked event ID here
            }
            
            // Add history entry
            status.StatusHistory.Add(historyEntry);
            
            // Clean up history if needed
            CleanupStatusHistory(status);
            
            // Update board metadata
            _board.LastUpdated = now;
            _board.LastUpdatedBy = updatedBy;
            
            return true;
        }
        
        /// <summary>
        /// Updates a person's status based on a calendar event
        /// </summary>
        /// <param name="username">Username of the person</param>
        /// <param name="eventId">ID of the calendar event</param>
        /// <param name="eventTitle">Title of the event</param>
        /// <param name="eventLocation">Location of the event</param>
        /// <param name="eventStart">Start time of the event</param>
        /// <param name="eventEnd">End time of the event</param>
        /// <param name="updatedBy">Username of the system making the update</param>
        /// <returns>True if successful, false if person not found or auto-update disabled</returns>
        public bool UpdateStatusFromCalendarEvent(
            string username,
            int eventId,
            string eventTitle,
            string eventLocation,
            DateTime eventStart,
            DateTime eventEnd,
            string updatedBy = "System")
        {
            var status = GetPersonStatus(username);
            if (status == null)
                return false;
                
            // Check if auto-updates are enabled
            if (!_board.Settings.AutoUpdateFromCalendar)
                return false;
                
            // Check if status has been manually overridden
            if (status.ManuallySet)
                return false;
                
            // Determine appropriate status ID based on event title/location
            int statusId = DetermineStatusFromEvent(eventTitle, eventLocation);
            
            // Update the status
            return UpdatePersonStatus(
                username,
                statusId,
                $"At {eventTitle}",
                eventEnd,
                eventLocation,
                status.ContactNumber, // Keep existing contact number
                false, // Not available for calls during an event by default
                updatedBy,
                true // This is an automatic update
            );
        }
        
        /// <summary>
        /// Resets all personnel to "In" status
        /// </summary>
        /// <param name="updatedBy">Username of the person or system making the update</param>
        /// <returns>Number of statuses reset</returns>
        public int ResetAllStatuses(string updatedBy = "System")
        {
            int count = 0;
            var now = DateTime.Now;
            
            foreach (var status in _board.Statuses)
            {
                if (status.Status != 0) // If not already "In"
                {
                    // Create history entry
                    var historyEntry = new StatusHistoryEntry
                    {
                        PreviousStatus = status.Status,
                        NewStatus = 0,
                        Timestamp = now,
                        UpdatedBy = updatedBy,
                        PreviousMessage = status.StatusMessage,
                        NewMessage = "Available",
                        WasAutomatic = true
                    };
                    
                    // Update status
                    status.Status = 0;
                    status.StatusMessage = "Available";
                    status.ExpectedReturn = null;
                    status.Location = "";
                    status.ContactNumber = "";
                    status.AvailableForCalls = false;
                    status.LastUpdated = now;
                    status.UpdatedBy = updatedBy;
                    status.ManuallySet = false;
                    
                    // Add history entry
                    status.StatusHistory.Add(historyEntry);
                    
                    count++;
                }
                
                // Clean up history if needed
                CleanupStatusHistory(status);
            }
            
            if (count > 0)
            {
                _board.LastUpdated = now;
                _board.LastUpdatedBy = updatedBy;
            }
            
            return count;
        }
        
        /// <summary>
        /// Adds a new custom status option
        /// </summary>
        /// <param name="option">The new status option</param>
        /// <param name="updatedBy">Username of the person making the update</param>
        /// <returns>True if successful, false if option with same ID already exists</returns>
        public bool AddCustomStatusOption(CustomStatusOption option, string updatedBy)
        {
            if (option == null)
                throw new ArgumentNullException(nameof(option));
                
            if (_board.CustomStatusOptions.Any(o => o.Id == option.Id))
                return false;
                
            _board.CustomStatusOptions.Add(option);
            _board.LastUpdated = DateTime.Now;
            _board.LastUpdatedBy = updatedBy;
            
            return true;
        }
        
        /// <summary>
        /// Updates an existing custom status option
        /// </summary>
        /// <param name="option">The updated status option</param>
        /// <param name="updatedBy">Username of the person making the update</param>
        /// <returns>True if successful, false if option not found</returns>
        public bool UpdateCustomStatusOption(CustomStatusOption option, string updatedBy)
        {
            if (option == null)
                throw new ArgumentNullException(nameof(option));
                
            var existingOption = _board.CustomStatusOptions.FirstOrDefault(o => o.Id == option.Id);
            if (existingOption == null)
                return false;
                
            // Update the option
            existingOption.Name = option.Name;
            existingOption.Color = option.Color;
            existingOption.Icon = option.Icon;
            existingOption.RequiresReturnTime = option.RequiresReturnTime;
            existingOption.RequiresLocation = option.RequiresLocation;
            existingOption.RequiresContact = option.RequiresContact;
            existingOption.IsActive = option.IsActive;
            
            _board.LastUpdated = DateTime.Now;
            _board.LastUpdatedBy = updatedBy;
            
            return true;
        }
        
        /// <summary>
        /// Enables or disables a custom status option
        /// </summary>
        /// <param name="optionId">ID of the status option</param>
        /// <param name="isActive">Whether the option should be active</param>
        /// <param name="updatedBy">Username of the person making the update</param>
        /// <returns>True if successful, false if option not found</returns>
        public bool SetCustomStatusOptionActive(int optionId, bool isActive, string updatedBy)
        {
            var option = _board.CustomStatusOptions.FirstOrDefault(o => o.Id == optionId);
            if (option == null)
                return false;
                
            option.IsActive = isActive;
            _board.LastUpdated = DateTime.Now;
            _board.LastUpdatedBy = updatedBy;
            
            return true;
        }
        
        /// <summary>
        /// Saves the In/Out board to a file
        /// </summary>
        /// <param name="filePath">Path to save the file</param>
        /// <returns>True if successful</returns>
        public bool SaveToFile(string filePath)
        {
            try
            {
                string json = JsonSerializer.Serialize(_board, new JsonSerializerOptions
                {
                    WriteIndented = true
                });
                
                File.WriteAllText(filePath, json);
                return true;
            }
            catch (Exception)
            {
                return false;
            }
        }
        
        /// <summary>
        /// Loads the In/Out board from a file
        /// </summary>
        /// <param name="filePath">Path to the file</param>
        /// <param name="updatedBy">Username of the person loading the file</param>
        /// <returns>True if successful</returns>
        public bool LoadFromFile(string filePath, string updatedBy)
        {
            try
            {
                if (!File.Exists(filePath))
                    return false;
                    
                string json = File.ReadAllText(filePath);
                
                var board = JsonSerializer.Deserialize<InOutBoard>(json);
                if (board == null)
                    return false;
                    
                _board = board;
                _board.LastUpdated = DateTime.Now;
                _board.LastUpdatedBy = updatedBy;
                
                return true;
            }
            catch (Exception)
            {
                return false;
            }
        }
        
        /// <summary>
        /// Cleans up status history entries older than the retention period
        /// </summary>
        /// <param name="status">The status to clean up</param>
        private void CleanupStatusHistory(PersonnelStatus status)
        {
            if (status == null || _board.Settings.StatusHistoryRetentionDays <= 0)
                return;
                
            var cutoffDate = DateTime.Now.AddDays(-_board.Settings.StatusHistoryRetentionDays);
            
            // Remove entries older than the cutoff date
            status.StatusHistory.RemoveAll(h => h.Timestamp < cutoffDate);
        }
        
        /// <summary>
        /// Determines an appropriate status ID based on a calendar event's title and location
        /// </summary>
        /// <param name="eventTitle">The event title</param>
        /// <param name="eventLocation">The event location</param>
        /// <returns>A status ID</returns>
        private int DetermineStatusFromEvent(string eventTitle, string eventLocation)
        {
            string title = eventTitle.ToLower();
            string location = eventLocation.ToLower();
            
            // Check for specific keywords to determine status
            if (title.Contains("court") || title.Contains("hearing") || title.Contains("trial"))
                return 2; // Court
                
            if (title.Contains("deposition") || title.Contains("depo"))
                return 3; // Deposition
                
            if (title.Contains("meeting") || title.Contains("conference") || title.Contains("consultation"))
                return 4; // Meeting
                
            if (title.Contains("lunch") || title.Contains("dinner") || title.Contains("breakfast"))
                return 5; // Lunch/Meal
                
            if (title.Contains("personal") || title.Contains("appointment"))
                return 6; // Personal
                
            if (title.Contains("remote") || title.Contains("working from home") || title.Contains("wfh"))
                return 7; // Working Remotely
                
            if (title.Contains("vacation") || title.Contains("holiday") || title.Contains("time off") || title.Contains("pto"))
                return 8; // Vacation
                
            if (title.Contains("sick") || title.Contains("doctor") || title.Contains("medical"))
                return 9; // Sick
                
            // Default to "Meeting" if no specific keywords found
            return 4;
        }
        
        /// <summary>
        /// Gets all status history for a specific person
        /// </summary>
        /// <param name="username">Username of the person</param>
        /// <returns>List of status history entries, or empty list if person not found</returns>
        public List<StatusHistoryEntry> GetPersonStatusHistory(string username)
        {
            var status = GetPersonStatus(username);
            return status?.StatusHistory ?? new List<StatusHistoryEntry>();
        }
        
        /// <summary>
        /// Creates a log entry of a board action
        /// </summary>
        /// <param name="actionType">Type of action</param>
        /// <param name="description">Description of the action</param>
        /// <param name="username">Username of the person performing the action</param>
        /// <param name="updatedBy">Username of the person logging the action</param>
        public void LogBoardAction(string actionType, string description, string username, string updatedBy)
        {
            // In a real implementation, this would log to a database or file
            Console.WriteLine($"[{DateTime.Now}] {actionType}: {description} - User: {username} - Logged by: {updatedBy}");
        }
    }
}