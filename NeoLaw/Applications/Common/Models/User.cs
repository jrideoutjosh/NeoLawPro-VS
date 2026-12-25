using System;
using System.Collections.Generic;

namespace Common.Models
{
    /// <summary>
    /// Represents a user in the system
    /// </summary>
    public class User
    {
        /// <summary>
        /// Gets or sets the user ID
        /// </summary>
        public int Id { get; set; }
        
        /// <summary>
        /// Gets or sets the username
        /// </summary>
        public string Username { get; set; }
        
        /// <summary>
        /// Gets or sets the first name
        /// </summary>
        public string FirstName { get; set; }
        
        /// <summary>
        /// Gets or sets the last name
        /// </summary>
        public string LastName { get; set; }
        
        /// <summary>
        /// Gets or sets the email address
        /// </summary>
        public string Email { get; set; }
        
        /// <summary>
        /// Gets or sets the initials
        /// </summary>
        /// <remarks>
        /// Attorneys will be referenced by 3 uppercase initials, while other staff will be referenced by 3 lowercase initials
        /// </remarks>
        public string Initials { get; set; }
        
        /// <summary>
        /// Gets or sets the role
        /// </summary>
        public Role Role { get; set; }
        
        /// <summary>
        /// Gets or sets the roles in string format
        /// </summary>
        public string RolesString { get; set; }
        
        /// <summary>
        /// Gets or sets a value indicating whether the user is active
        /// </summary>
        public bool IsActive { get; set; }
        
        /// <summary>
        /// Gets or sets the last login date
        /// </summary>
        public DateTime? LastLoginDate { get; set; }
        
        /// <summary>
        /// Gets or sets the last login IP
        /// </summary>
        public string LastLoginIp { get; set; }
        
        /// <summary>
        /// Gets or sets the telephony extension
        /// </summary>
        public string TelephonyExtension { get; set; }
        
        /// <summary>
        /// Gets or sets the profile image URL
        /// </summary>
        public string ProfileImageUrl { get; set; }
        
        /// <summary>
        /// Gets or sets a value indicating whether the user is an attorney
        /// </summary>
        public bool IsAttorney { get; set; }
        
        /// <summary>
        /// Gets or sets the attorney bar number
        /// </summary>
        public string BarNumber { get; set; }
        
        /// <summary>
        /// Gets or sets the jurisdictions
        /// </summary>
        public List<string> Jurisdictions { get; set; }
        
        /// <summary>
        /// Gets or sets the rate per hour
        /// </summary>
        public decimal? RatePerHour { get; set; }
        
        /// <summary>
        /// Gets or sets the minimum billing increment in minutes
        /// </summary>
        public int MinimumBillingIncrementMinutes { get; set; } = 6;
        
        /// <summary>
        /// Gets or sets a value indicating whether multifactor authentication is enabled
        /// </summary>
        public bool IsMfaEnabled { get; set; }
        
        /// <summary>
        /// Gets or sets a value indicating whether proximity authentication is enabled
        /// </summary>
        public bool IsProximityAuthEnabled { get; set; }
        
        /// <summary>
        /// Gets or sets the proximity device ID
        /// </summary>
        public string ProximityDeviceId { get; set; }
        
        /// <summary>
        /// Gets or sets the proximity card ID
        /// </summary>
        public string ProximityCardId { get; set; }
        
        /// <summary>
        /// Gets or sets the user permissions
        /// </summary>
        public List<string> Permissions { get; set; }
        
        /// <summary>
        /// Gets or sets the gamification profile
        /// </summary>
        public GamificationProfile GamificationProfile { get; set; }
        
        /// <summary>
        /// Gets or sets the user preferences
        /// </summary>
        public Dictionary<string, object> Preferences { get; set; }
        
        /// <summary>
        /// Gets or sets the creation date
        /// </summary>
        public DateTime CreationDate { get; set; }
        
        /// <summary>
        /// Gets or sets the last modified date
        /// </summary>
        public DateTime LastModifiedDate { get; set; }
        
        /// <summary>
        /// Gets the full name
        /// </summary>
        public string FullName => $"{FirstName} {LastName}";
        
        /// <summary>
        /// Gets the display name
        /// </summary>
        public string DisplayName => $"{FullName} ({Initials})";
        
        /// <summary>
        /// Gets a value indicating whether the user is an administrator
        /// </summary>
        public bool IsAdmin => Role == Role.Administrator || RolesString?.Contains("Administrator") == true;
        
        /// <summary>
        /// Initializes a new instance of the User class
        /// </summary>
        public User()
        {
            Jurisdictions = new List<string>();
            Permissions = new List<string>();
            Preferences = new Dictionary<string, object>();
            IsActive = true;
            CreationDate = DateTime.Now;
            LastModifiedDate = DateTime.Now;
        }
        
        /// <summary>
        /// Determines whether the user has a specific permission
        /// </summary>
        /// <param name="permission">Permission to check</param>
        /// <returns>True if the user has the permission; otherwise, false</returns>
        public bool HasPermission(string permission)
        {
            // Administrators have all permissions
            if (IsAdmin)
                return true;
                
            // Check if the user has the specific permission
            return Permissions.Contains(permission);
        }
        
        /// <summary>
        /// Determines whether the user has permission to use an application
        /// </summary>
        /// <param name="appName">Application name</param>
        /// <returns>True if the user has permission to use the application; otherwise, false</returns>
        public bool HasAppPermission(string appName)
        {
            // Administrators have access to all applications
            if (IsAdmin)
                return true;
                
            // Check app-specific permissions
            switch (appName)
            {
                case "LegalEase":
                    return HasPermission("Access.LegalEase");
                    
                case "BuX":
                    return HasPermission("Access.BuX");
                    
                case "AdminConsole":
                    return IsAdmin;
                    
                case "MatrX":
                    return true; // All users have access to MatrX
                    
                default:
                    return false; // Unknown application
            }
        }
    }
    
    /// <summary>
    /// Represents a user role
    /// </summary>
    public enum Role
    {
        /// <summary>
        /// Administrator role
        /// </summary>
        Administrator,
        
        /// <summary>
        /// Attorney role
        /// </summary>
        Attorney,
        
        /// <summary>
        /// Paralegal role
        /// </summary>
        Paralegal,
        
        /// <summary>
        /// Legal assistant role
        /// </summary>
        LegalAssistant,
        
        /// <summary>
        /// Office manager role
        /// </summary>
        OfficeManager,
        
        /// <summary>
        /// Receptionist role
        /// </summary>
        Receptionist,
        
        /// <summary>
        /// Accountant role
        /// </summary>
        Accountant,
        
        /// <summary>
        /// IT support role
        /// </summary>
        ITSupport,
        
        /// <summary>
        /// Human resources role
        /// </summary>
        HumanResources,
        
        /// <summary>
        /// Standard user role
        /// </summary>
        User
    }
}