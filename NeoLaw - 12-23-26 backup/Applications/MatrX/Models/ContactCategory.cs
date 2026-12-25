using System.Linq;
using System.Runtime.CompilerServices;
using System.ComponentModel;
using System.Collections.Generic;
using System;

namespace MatrX.Models
{
    /// <summary>
    /// Represents a category of contacts
    /// </summary>
    public class ContactCategory
    {
        /// <summary>
        /// Unique identifier for the category
        /// </summary>
        public Guid Id { get; set; } = Guid.NewGuid();
        
        /// <summary>
        /// The name of the category
        /// </summary>
        public string Name { get; set; }
        
        /// <summary>
        /// Optional description of the category
        /// </summary>
        public string Description { get; set; }
    }
}