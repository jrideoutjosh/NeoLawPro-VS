using System.Linq;
using System.Runtime.CompilerServices;
using System.ComponentModel;
using System;
using System.Collections.Generic;

namespace MatrX.Models
{
    /// <summary>
    /// Represents a single day in the calendar view
    /// </summary>
    public class CalendarDay
    {
        /// <summary>
        /// The date this calendar day represents
        /// </summary>
        public DateTime Date { get; set; }
        
        /// <summary>
        /// The day number (1-31)
        /// </summary>
        public int Day => Date.Day;
        
        /// <summary>
        /// Whether this day is in the current month being viewed
        /// </summary>
        public bool IsCurrentMonth { get; set; }
        
        /// <summary>
        /// Whether this day is today
        /// </summary>
        public bool IsToday => Date.Date == DateTime.Today;
        
        /// <summary>
        /// Whether this day is a weekend (Saturday or Sunday)
        /// </summary>
        public bool IsWeekend => Date.DayOfWeek == DayOfWeek.Saturday || Date.DayOfWeek == DayOfWeek.Sunday;
        
        /// <summary>
        /// The events scheduled for this day
        /// </summary>
        public List<CalendarEvent> Events { get; set; } = new List<CalendarEvent>();
    }
}