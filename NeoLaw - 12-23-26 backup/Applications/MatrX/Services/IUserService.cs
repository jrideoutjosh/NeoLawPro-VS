using MatrX.Models;
using System;
using System.Threading.Tasks;

namespace MatrX.Services
{
    public interface IUserService
    {
        System.Threading.Tasks.Task<bool> LoginAsync(string username, string password);
        System.Threading.Tasks.Task<Models.User?> GetCurrentUserAsync();
        System.Threading.Tasks.Task LogoutAsync();
    }
}
