using System.Linq;
using System.Runtime.CompilerServices;
using System.ComponentModel;
using System.Collections.Generic;
using System;

namespace MatrX.Models
{
    public class UserSession
    {
        public int UserId { get; set; }
        public string Username { get; set; } = string.Empty;
        public string DisplayName { get; set; } = string.Empty;
        public string Role { get; set; } = string.Empty;
        public DateTime LoginTime { get; set; }
    }
}
