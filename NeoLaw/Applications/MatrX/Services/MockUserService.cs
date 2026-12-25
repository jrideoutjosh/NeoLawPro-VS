using System;
using System.Threading.Tasks;
using MatrX.Models;

namespace MatrX.Services
{
    public class MockUserService : IUserService
    {
        private User? _currentUser;
        
        public async System.Threading.Tasks.Task<bool> LoginAsync(string username, string password)
        {
            // Simulate network delay
            await System.Threading.Tasks.Task.Delay(500);
            
            // Check login credentials (Demo only - In production this would validate against a database)
            if (username == "admin" && password == "admin123")
            {
                _currentUser = new User
                {
                    Id = 1,
                    Username = "admin",
                    FirstName = "Admin",
                    LastName = "User",
                    Email = "admin@example.com",
                    Role = "Administrator",
                    CreatedAt = DateTime.Now.AddDays(-30),
                    LastLogin = DateTime.Now
                };
                
                return true;
            }
            
            return false;
        }
        
        public async System.Threading.Tasks.Task<User?> GetCurrentUserAsync()
        {
            // Simulate network delay
            await System.Threading.Tasks.Task.Delay(100);
            
            return _currentUser;
        }
        
        public async System.Threading.Tasks.Task LogoutAsync()
        {
            // Simulate network delay
            await System.Threading.Tasks.Task.Delay(100);
            
            _currentUser = null;
            // No need to return Task.CompletedTask in async method
        }
    }
}
