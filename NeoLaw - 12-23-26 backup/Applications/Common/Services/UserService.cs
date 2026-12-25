using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Threading.Tasks;
using Common.Models;

namespace Common.Services
{
    /// <summary>
    /// Service for managing users and authentication
    /// </summary>
    public class UserService
    {
        private bool _isInitialized;
        private readonly List<User> _users;
        private readonly List<Contact> _contacts;
        private readonly Dictionary<string, string> _userTokens;
        
        /// <summary>
        /// Initializes a new instance of the UserService class
        /// </summary>
        public UserService()
        {
            _users = new List<User>();
            _contacts = new List<Contact>();
            _userTokens = new Dictionary<string, string>();
        }
        
        /// <summary>
        /// Initializes the user service
        /// </summary>
        /// <returns>Task representing the asynchronous operation</returns>
        public async Task InitializeAsync()
        {
            try
            {
                if (_isInitialized)
                    return;
                
                // In a real implementation, this would load users from a database
                // For demo purposes, we'll create sample users
                
                await Task.Delay(500); // Simulate async loading
                
                // Create sample users
                CreateSampleUsers();
                
                // Create sample contacts
                CreateSampleContacts();
                
                _isInitialized = true;
                
                LogInfo("User service initialized");
            }
            catch (Exception ex)
            {
                LogError($"Error initializing user service: {ex.Message}", ex);
                throw;
            }
        }
        
        /// <summary>
        /// Creates sample users
        /// </summary>
        private void CreateSampleUsers()
        {
            // Administrator
            _users.Add(new User
            {
                Id = 1,
                Username = "admin",
                FirstName = "Admin",
                LastName = "User",
                Email = "admin@example.com",
                Initials = "ADM",
                Role = Role.Administrator,
                IsActive = true,
                TelephonyExtension = "100",
                IsAttorney = false,
                MinimumBillingIncrementMinutes = 6,
                Permissions = new List<string> { "Access.All" },
                CreationDate = DateTime.Now.AddYears(-2),
                LastModifiedDate = DateTime.Now
            });
            
            // Attorney
            _users.Add(new User
            {
                Id = 2,
                Username = "jsmith",
                FirstName = "John",
                LastName = "Smith",
                Email = "jsmith@example.com",
                Initials = "JMS",
                Role = Role.Attorney,
                IsActive = true,
                TelephonyExtension = "101",
                IsAttorney = true,
                BarNumber = "123456",
                Jurisdictions = new List<string> { "California", "New York" },
                RatePerHour = 350m,
                MinimumBillingIncrementMinutes = 6,
                Permissions = new List<string> { "Access.LegalEase", "Access.BuX" },
                CreationDate = DateTime.Now.AddYears(-1),
                LastModifiedDate = DateTime.Now
            });
            
            // Paralegal
            _users.Add(new User
            {
                Id = 3,
                Username = "ajohnson",
                FirstName = "Amy",
                LastName = "Johnson",
                Email = "ajohnson@example.com",
                Initials = "amj",
                Role = Role.Paralegal,
                IsActive = true,
                TelephonyExtension = "102",
                IsAttorney = false,
                RatePerHour = 150m,
                MinimumBillingIncrementMinutes = 6,
                Permissions = new List<string> { "Access.LegalEase" },
                CreationDate = DateTime.Now.AddMonths(-6),
                LastModifiedDate = DateTime.Now
            });
            
            // Office Manager
            _users.Add(new User
            {
                Id = 4,
                Username = "mroberts",
                FirstName = "Mike",
                LastName = "Roberts",
                Email = "mroberts@example.com",
                Initials = "mir",
                Role = Role.OfficeManager,
                IsActive = true,
                TelephonyExtension = "103",
                IsAttorney = false,
                Permissions = new List<string> { "Access.LegalEase", "Access.BuX" },
                CreationDate = DateTime.Now.AddMonths(-3),
                LastModifiedDate = DateTime.Now
            });
            
            // Accountant
            _users.Add(new User
            {
                Id = 5,
                Username = "lwilliams",
                FirstName = "Lisa",
                LastName = "Williams",
                Email = "lwilliams@example.com",
                Initials = "liw",
                Role = Role.Accountant,
                IsActive = true,
                TelephonyExtension = "104",
                IsAttorney = false,
                Permissions = new List<string> { "Access.BuX" },
                CreationDate = DateTime.Now.AddMonths(-2),
                LastModifiedDate = DateTime.Now
            });
            
            LogInfo($"Created {_users.Count} sample users");
        }
        
        /// <summary>
        /// Creates sample contacts
        /// </summary>
        private void CreateSampleContacts()
        {
            // Client contact
            _contacts.Add(new Contact
            {
                Id = 1,
                FirstName = "David",
                LastName = "Johnson",
                Email = "djohnson@example.com",
                PhoneNumber = "555-123-4567",
                MobilePhoneNumber = "555-987-6543",
                Title = "CEO",
                Company = "Johnson Enterprises",
                Address = "123 Main St",
                City = "San Francisco",
                State = "CA",
                PostalCode = "94105",
                Country = "USA",
                ClientId = 1,
                Type = ContactType.Client,
                IsActive = true,
                CreationDate = DateTime.Now.AddMonths(-5),
                LastModifiedDate = DateTime.Now,
                LastContactDate = DateTime.Now.AddDays(-3)
            });
            
            // Opposing counsel
            _contacts.Add(new Contact
            {
                Id = 2,
                FirstName = "Sarah",
                LastName = "Davis",
                Email = "sdavis@example.com",
                PhoneNumber = "555-234-5678",
                MobilePhoneNumber = "555-876-5432",
                Title = "Partner",
                Company = "Davis & Associates",
                Address = "456 Market St",
                City = "San Francisco",
                State = "CA",
                PostalCode = "94105",
                Country = "USA",
                Type = ContactType.OpposingCounsel,
                IsActive = true,
                CreationDate = DateTime.Now.AddMonths(-4),
                LastModifiedDate = DateTime.Now,
                LastContactDate = DateTime.Now.AddDays(-7)
            });
            
            // Judge
            _contacts.Add(new Contact
            {
                Id = 3,
                FirstName = "Robert",
                LastName = "Wilson",
                Email = "rwilson@courts.gov",
                PhoneNumber = "555-345-6789",
                Title = "Judge",
                Company = "Superior Court of California",
                Address = "400 McAllister St",
                City = "San Francisco",
                State = "CA",
                PostalCode = "94102",
                Country = "USA",
                Type = ContactType.Judge,
                IsActive = true,
                CreationDate = DateTime.Now.AddMonths(-3),
                LastModifiedDate = DateTime.Now
            });
            
            // Expert witness
            _contacts.Add(new Contact
            {
                Id = 4,
                FirstName = "Jennifer",
                LastName = "Brown",
                Email = "jbrown@experts.com",
                PhoneNumber = "555-456-7890",
                MobilePhoneNumber = "555-765-4321",
                Title = "Senior Consultant",
                Company = "Expert Consulting Group",
                Address = "789 Pine St",
                City = "San Francisco",
                State = "CA",
                PostalCode = "94104",
                Country = "USA",
                Type = ContactType.Expert,
                IsActive = true,
                CreationDate = DateTime.Now.AddMonths(-2),
                LastModifiedDate = DateTime.Now,
                LastContactDate = DateTime.Now.AddDays(-14)
            });
            
            // Another client contact
            _contacts.Add(new Contact
            {
                Id = 5,
                FirstName = "Michael",
                LastName = "Thompson",
                Email = "mthompson@example.com",
                PhoneNumber = "555-567-8901",
                MobilePhoneNumber = "555-654-3210",
                Title = "CFO",
                Company = "Thompson Holdings",
                Address = "101 California St",
                City = "San Francisco",
                State = "CA",
                PostalCode = "94111",
                Country = "USA",
                ClientId = 2,
                Type = ContactType.Client,
                IsActive = true,
                CreationDate = DateTime.Now.AddMonths(-1),
                LastModifiedDate = DateTime.Now,
                LastContactDate = DateTime.Now.AddDays(-1)
            });
            
            LogInfo($"Created {_contacts.Count} sample contacts");
        }
        
        /// <summary>
        /// Authenticates a user
        /// </summary>
        /// <param name="username">Username</param>
        /// <param name="password">Password</param>
        /// <returns>User if authentication is successful; otherwise, null</returns>
        public async Task<User> AuthenticateAsync(string username, string password)
        {
            try
            {
                if (string.IsNullOrEmpty(username) || string.IsNullOrEmpty(password))
                {
                    LogWarning("Invalid username or password");
                    return null;
                }
                
                // In a real implementation, this would validate credentials against a database
                // For demo purposes, we'll accept any password for sample users
                
                await Task.Delay(500); // Simulate async validation
                
                var user = _users.FirstOrDefault(u => u.Username.Equals(username, StringComparison.OrdinalIgnoreCase) && u.IsActive);
                
                if (user != null)
                {
                    // In a real implementation, this would hash the password and compare to the stored hash
                    // For demo purposes, we'll accept any password
                    
                    // Update last login information
                    user.LastLoginDate = DateTime.Now;
                    user.LastLoginIp = "127.0.0.1"; // Local IP for demo
                    
                    LogInfo($"User {username} authenticated successfully");
                    
                    return user;
                }
                
                LogWarning($"Authentication failed for user {username}");
                return null;
            }
            catch (Exception ex)
            {
                LogError($"Error authenticating user: {ex.Message}", ex);
                return null;
            }
        }
        
        /// <summary>
        /// Gets a user by ID
        /// </summary>
        /// <param name="userId">User ID</param>
        /// <returns>User if found; otherwise, null</returns>
        public User GetUser(int userId)
        {
            try
            {
                return _users.FirstOrDefault(u => u.Id == userId && u.IsActive);
            }
            catch (Exception ex)
            {
                LogError($"Error getting user: {ex.Message}", ex);
                return null;
            }
        }
        
        /// <summary>
        /// Gets a user by username
        /// </summary>
        /// <param name="username">Username</param>
        /// <returns>User if found; otherwise, null</returns>
        public User GetUserByUsername(string username)
        {
            try
            {
                if (string.IsNullOrEmpty(username))
                {
                    return null;
                }
                
                return _users.FirstOrDefault(u => u.Username.Equals(username, StringComparison.OrdinalIgnoreCase) && u.IsActive);
            }
            catch (Exception ex)
            {
                LogError($"Error getting user by username: {ex.Message}", ex);
                return null;
            }
        }
        
        /// <summary>
        /// Gets all users
        /// </summary>
        /// <returns>List of users</returns>
        public List<User> GetAllUsers()
        {
            try
            {
                return _users.Where(u => u.IsActive).ToList();
            }
            catch (Exception ex)
            {
                LogError($"Error getting all users: {ex.Message}", ex);
                return new List<User>();
            }
        }
        
        /// <summary>
        /// Gets users by role
        /// </summary>
        /// <param name="role">Role</param>
        /// <returns>List of users with the specified role</returns>
        public List<User> GetUsersByRole(Role role)
        {
            try
            {
                return _users.Where(u => u.IsActive && u.Role == role).ToList();
            }
            catch (Exception ex)
            {
                LogError($"Error getting users by role: {ex.Message}", ex);
                return new List<User>();
            }
        }
        
        /// <summary>
        /// Gets a contact by ID
        /// </summary>
        /// <param name="contactId">Contact ID</param>
        /// <returns>Contact if found; otherwise, null</returns>
        public Contact GetContact(int contactId)
        {
            try
            {
                return _contacts.FirstOrDefault(c => c.Id == contactId && c.IsActive);
            }
            catch (Exception ex)
            {
                LogError($"Error getting contact: {ex.Message}", ex);
                return null;
            }
        }
        
        /// <summary>
        /// Gets a contact by phone number
        /// </summary>
        /// <param name="phoneNumber">Phone number</param>
        /// <returns>Contact if found; otherwise, null</returns>
        public Contact GetContactByPhoneNumber(string phoneNumber)
        {
            try
            {
                if (string.IsNullOrEmpty(phoneNumber))
                {
                    return null;
                }
                
                // Normalize phone number by removing non-digit characters
                var normalizedPhoneNumber = new string(phoneNumber.Where(char.IsDigit).ToArray());
                
                return _contacts.FirstOrDefault(c => c.IsActive && 
                    (new string(c.PhoneNumber?.Where(char.IsDigit).ToArray() ?? Array.Empty<char>()) == normalizedPhoneNumber ||
                     new string(c.MobilePhoneNumber?.Where(char.IsDigit).ToArray() ?? Array.Empty<char>()) == normalizedPhoneNumber));
            }
            catch (Exception ex)
            {
                LogError($"Error getting contact by phone number: {ex.Message}", ex);
                return null;
            }
        }
        
        /// <summary>
        /// Gets contacts by client ID
        /// </summary>
        /// <param name="clientId">Client ID</param>
        /// <returns>List of contacts for the specified client</returns>
        public List<Contact> GetContactsByClientId(int clientId)
        {
            try
            {
                return _contacts.Where(c => c.IsActive && c.ClientId == clientId).ToList();
            }
            catch (Exception ex)
            {
                LogError($"Error getting contacts by client ID: {ex.Message}", ex);
                return new List<Contact>();
            }
        }
        
        /// <summary>
        /// Gets all contacts
        /// </summary>
        /// <returns>List of contacts</returns>
        public List<Contact> GetAllContacts()
        {
            try
            {
                return _contacts.Where(c => c.IsActive).ToList();
            }
            catch (Exception ex)
            {
                LogError($"Error getting all contacts: {ex.Message}", ex);
                return new List<Contact>();
            }
        }
        
        /// <summary>
        /// Gets contacts by type
        /// </summary>
        /// <param name="type">Contact type</param>
        /// <returns>List of contacts of the specified type</returns>
        public List<Contact> GetContactsByType(ContactType type)
        {
            try
            {
                return _contacts.Where(c => c.IsActive && c.Type == type).ToList();
            }
            catch (Exception ex)
            {
                LogError($"Error getting contacts by type: {ex.Message}", ex);
                return new List<Contact>();
            }
        }
        
        /// <summary>
        /// Determines whether a user has permission to use an application
        /// </summary>
        /// <param name="user">User</param>
        /// <param name="appName">Application name</param>
        /// <returns>True if the user has permission; otherwise, false</returns>
        public bool HasAppPermission(User user, string appName)
        {
            try
            {
                if (user == null || string.IsNullOrEmpty(appName))
                {
                    return false;
                }
                
                return user.HasAppPermission(appName);
            }
            catch (Exception ex)
            {
                LogError($"Error checking app permission: {ex.Message}", ex);
                return false;
            }
        }
        
        /// <summary>
        /// Generates a user token
        /// </summary>
        /// <param name="user">User</param>
        /// <returns>Generated token</returns>
        public string GenerateUserToken(User user)
        {
            try
            {
                if (user == null)
                {
                    return null;
                }
                
                // Generate a unique token
                var tokenBytes = new byte[32];
                using (var rng = RandomNumberGenerator.Create())
                {
                    rng.GetBytes(tokenBytes);
                }
                
                var token = Convert.ToBase64String(tokenBytes);
                
                // Store the token
                _userTokens[token] = user.Username;
                
                return token;
            }
            catch (Exception ex)
            {
                LogError($"Error generating user token: {ex.Message}", ex);
                return null;
            }
        }
        
        /// <summary>
        /// Validates a user token
        /// </summary>
        /// <param name="token">Token to validate</param>
        /// <returns>User if token is valid; otherwise, null</returns>
        public User ValidateUserToken(string token)
        {
            try
            {
                if (string.IsNullOrEmpty(token) || !_userTokens.TryGetValue(token, out var username))
                {
                    return null;
                }
                
                return GetUserByUsername(username);
            }
            catch (Exception ex)
            {
                LogError($"Error validating user token: {ex.Message}", ex);
                return null;
            }
        }
        
        /// <summary>
        /// Revokes a user token
        /// </summary>
        /// <param name="token">Token to revoke</param>
        /// <returns>True if the token was revoked; otherwise, false</returns>
        public bool RevokeUserToken(string token)
        {
            try
            {
                if (string.IsNullOrEmpty(token))
                {
                    return false;
                }
                
                return _userTokens.Remove(token);
            }
            catch (Exception ex)
            {
                LogError($"Error revoking user token: {ex.Message}", ex);
                return false;
            }
        }
        
        /// <summary>
        /// Gets a user's gamification profile
        /// </summary>
        /// <param name="userId">User ID</param>
        /// <returns>Gamification profile if found; otherwise, null</returns>
        public async Task<GamificationProfile> GetGamificationProfileAsync(int userId)
        {
            try
            {
                // In a real implementation, this would load the profile from a database
                // For demo purposes, we'll create a sample profile
                
                var user = GetUser(userId);
                
                if (user == null)
                {
                    return null;
                }
                
                await Task.Delay(300); // Simulate async loading
                
                // Create a sample profile
                var profile = new GamificationProfile
                {
                    Id = userId,
                    UserId = userId,
                    Level = userId + 2, // Just to have different levels for testing
                    ExperiencePoints = (userId + 2) * 150,
                    CreationDate = DateTime.Now.AddMonths(-6),
                    LastUpdatedDate = DateTime.Now.AddDays(-2),
                    ActivityStreakDays = (int)(userId * 1.5) + 3,
                    DocumentQualityGpa = Math.Min(4.0, 2.5 + (userId * 0.3))
                };
                
                // Add some achievements
                profile.Achievements.Add(new Achievement
                {
                    Id = 1,
                    Name = "Document Master",
                    Description = "Create 50 documents",
                    Category = "Documents",
                    Icon = "document",
                    IsCompleted = true,
                    CompletionDate = DateTime.Now.AddDays(-15),
                    Progress = 100,
                    TargetValue = 50,
                    CurrentValue = 72,
                    ExperiencePointsReward = 100
                });
                
                profile.Achievements.Add(new Achievement
                {
                    Id = 2,
                    Name = "Billing Expert",
                    Description = "Log 100 hours of billable time",
                    Category = "Billing",
                    Icon = "money",
                    IsCompleted = userId > 2,
                    CompletionDate = userId > 2 ? DateTime.Now.AddDays(-5) : null,
                    Progress = userId > 2 ? 100 : 65,
                    TargetValue = 100,
                    CurrentValue = userId > 2 ? 100 : 65,
                    ExperiencePointsReward = 150
                });
                
                // Add some badges
                profile.Badges.Add(new Badge
                {
                    Id = 1,
                    Name = "Early Adopter",
                    Description = "One of the first users of the system",
                    Category = "System",
                    Icon = "star",
                    Rarity = BadgeRarity.Rare,
                    EarnedDate = DateTime.Now.AddMonths(-5)
                });
                
                if (userId > 1)
                {
                    profile.Badges.Add(new Badge
                    {
                        Id = 2,
                        Name = "Power User",
                        Description = "Used the system extensively for a month",
                        Category = "System",
                        Icon = "lightning",
                        Rarity = BadgeRarity.Uncommon,
                        EarnedDate = DateTime.Now.AddMonths(-3)
                    });
                }
                
                // Add document creation stats
                profile.DocumentCreationStats = new DocumentCreationStats
                {
                    TotalDocumentsCreated = 72,
                    TotalWordsWritten = 45000,
                    DocumentTypeStats = new Dictionary<string, DocumentTypeStats>
                    {
                        ["Motion"] = new DocumentTypeStats
                        {
                            Count = 24,
                            TotalWordCount = 18500,
                            TotalCompletionTimeMinutes = 720
                        },
                        ["Brief"] = new DocumentTypeStats
                        {
                            Count = 15,
                            TotalWordCount = 12000,
                            TotalCompletionTimeMinutes = 450
                        },
                        ["Letter"] = new DocumentTypeStats
                        {
                            Count = 33,
                            TotalWordCount = 14500,
                            TotalCompletionTimeMinutes = 330
                        }
                    }
                };
                
                // Add case management stats
                profile.CaseManagementStats = new CaseManagementStats
                {
                    TotalCaseActivities = 120,
                    ActivityTypeStats = new Dictionary<string, int>
                    {
                        ["Filing"] = 35,
                        ["CaseNote"] = 42,
                        ["ClientCommunication"] = 28,
                        ["CourtAppearance"] = 15
                    }
                };
                
                // Add billing stats
                profile.BillingStats = new BillingStats
                {
                    TotalHoursLogged = 85.5,
                    TotalBillingAmount = 26700m,
                    BillingEventsCount = 64
                };
                
                // Add challenges
                profile.Challenges.Add(new Challenge
                {
                    Id = 1,
                    Name = "Document Sprint",
                    Description = "Create 10 documents in one week",
                    Category = "Documents",
                    Icon = "sprint",
                    StartDate = DateTime.Now.AddDays(-5),
                    EndDate = DateTime.Now.AddDays(2),
                    IsActive = true,
                    IsCompleted = false,
                    Progress = 40,
                    TargetValue = 10,
                    CurrentValue = 4,
                    ExperiencePointsReward = 50
                });
                
                return profile;
            }
            catch (Exception ex)
            {
                LogError($"Error getting gamification profile: {ex.Message}", ex);
                return null;
            }
        }
        
        #region Logging Methods
        
        /// <summary>
        /// Logs an informational message
        /// </summary>
        /// <param name="message">Message to log</param>
        private void LogInfo(string message)
        {
            // In a real implementation, this would use a proper logging system
            Debug.WriteLine($"[USER-INFO] {message}");
        }
        
        /// <summary>
        /// Logs a warning message
        /// </summary>
        /// <param name="message">Message to log</param>
        private void LogWarning(string message)
        {
            // In a real implementation, this would use a proper logging system
            Debug.WriteLine($"[USER-WARNING] {message}");
        }
        
        /// <summary>
        /// Logs an error message
        /// </summary>
        /// <param name="message">Message to log</param>
        /// <param name="exception">Exception to log</param>
        private void LogError(string message, Exception exception = null)
        {
            // In a real implementation, this would use a proper logging system
            Debug.WriteLine($"[USER-ERROR] {message}");
            
            if (exception != null)
            {
                Debug.WriteLine($"Exception: {exception}");
            }
        }
        
        #endregion
    }
}