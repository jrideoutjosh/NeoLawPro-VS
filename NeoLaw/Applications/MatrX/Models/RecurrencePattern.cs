using System.Linq;
using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Runtime.CompilerServices;

namespace MatrX.Models
{
    /// <summary>
    /// Represents a recurrence pattern for recurring tasks or events
    /// </summary>
    public class RecurrencePattern : INotifyPropertyChanged
    {
        private RecurrenceFrequency _frequency;
        private int _interval;
        private List<DayOfWeek> _daysOfWeek;
        private int _dayOfMonth;
        private int _monthOfYear;
        private int _weekOfMonth;
        private DateTime _endDate;
        private int _occurrences;
        private RecurrenceEndType _endType;
        
        /// <summary>
        /// Gets or sets the frequency of the recurrence pattern
        /// </summary>
        public RecurrenceFrequency Frequency
        {
            get => _frequency;
            set
            {
                if (_frequency != value)
                {
                    _frequency = value;
                    OnPropertyChanged();
                }
            }
        }
        
        /// <summary>
        /// Gets or sets the interval of the recurrence pattern
        /// For example, an interval of 2 with a daily frequency means "every 2 days"
        /// </summary>
        public int Interval
        {
            get => _interval;
            set
            {
                if (_interval != value)
                {
                    _interval = Math.Max(1, value); // Ensure minimum value of 1
                    OnPropertyChanged();
                }
            }
        }
        
        /// <summary>
        /// Gets or sets the days of the week for weekly recurrence
        /// </summary>
        public List<DayOfWeek> DaysOfWeek
        {
            get => _daysOfWeek ?? (_daysOfWeek = new List<DayOfWeek>());
            set
            {
                _daysOfWeek = value;
                OnPropertyChanged();
            }
        }
        
        /// <summary>
        /// Gets or sets the day of the month for monthly recurrence
        /// </summary>
        public int DayOfMonth
        {
            get => _dayOfMonth;
            set
            {
                if (_dayOfMonth != value)
                {
                    _dayOfMonth = Math.Max(1, Math.Min(31, value)); // Clamp between 1-31
                    OnPropertyChanged();
                }
            }
        }
        
        /// <summary>
        /// Gets or sets the month of the year for yearly recurrence (1-12)
        /// </summary>
        public int MonthOfYear
        {
            get => _monthOfYear;
            set
            {
                if (_monthOfYear != value)
                {
                    _monthOfYear = Math.Max(1, Math.Min(12, value)); // Clamp between 1-12
                    OnPropertyChanged();
                }
            }
        }
        
        /// <summary>
        /// Gets or sets the week of the month for monthly recurrence (1-5, where 5 represents the last week)
        /// </summary>
        public int WeekOfMonth
        {
            get => _weekOfMonth;
            set
            {
                if (_weekOfMonth != value)
                {
                    _weekOfMonth = Math.Max(1, Math.Min(5, value)); // Clamp between 1-5
                    OnPropertyChanged();
                }
            }
        }
        
        /// <summary>
        /// Gets or sets the end date of the recurrence pattern
        /// </summary>
        public DateTime EndDate
        {
            get => _endDate;
            set
            {
                if (_endDate != value)
                {
                    _endDate = value;
                    OnPropertyChanged();
                }
            }
        }
        
        /// <summary>
        /// Gets or sets the number of occurrences before the recurrence ends
        /// </summary>
        public int Occurrences
        {
            get => _occurrences;
            set
            {
                if (_occurrences != value)
                {
                    _occurrences = Math.Max(1, value); // Ensure minimum value of 1
                    OnPropertyChanged();
                }
            }
        }
        
        /// <summary>
        /// Gets or sets how the recurrence pattern ends
        /// </summary>
        public RecurrenceEndType EndType
        {
            get => _endType;
            set
            {
                if (_endType != value)
                {
                    _endType = value;
                    OnPropertyChanged();
                }
            }
        }
        
        /// <summary>
        /// Gets a human-readable description of the recurrence pattern
        /// </summary>
        public string Description
        {
            get
            {
                string description = "";
                
                switch (Frequency)
                {
                    case RecurrenceFrequency.Daily:
                        description = Interval == 1 ? "Every day" : $"Every {Interval} days";
                        break;
                        
                    case RecurrenceFrequency.Weekly:
                        if (Interval == 1)
                        {
                            description = DaysOfWeek.Count > 0 
                                ? $"Every week on {FormatDaysOfWeek()}" 
                                : "Every week";
                        }
                        else
                        {
                            description = DaysOfWeek.Count > 0 
                                ? $"Every {Interval} weeks on {FormatDaysOfWeek()}" 
                                : $"Every {Interval} weeks";
                        }
                        break;
                        
                    case RecurrenceFrequency.Monthly:
                        if (DayOfMonth > 0)
                        {
                            description = Interval == 1 
                                ? $"Monthly on day {DayOfMonth}" 
                                : $"Every {Interval} months on day {DayOfMonth}";
                        }
                        else if (WeekOfMonth > 0 && DaysOfWeek.Count > 0)
                        {
                            string weekString = WeekOfMonth == 5 ? "last" : GetOrdinalNumber(WeekOfMonth);
                            description = Interval == 1 
                                ? $"Monthly on the {weekString} {FormatDaysOfWeek(true)}" 
                                : $"Every {Interval} months on the {weekString} {FormatDaysOfWeek(true)}";
                        }
                        else
                        {
                            description = Interval == 1 ? "Monthly" : $"Every {Interval} months";
                        }
                        break;
                        
                    case RecurrenceFrequency.Yearly:
                        if (MonthOfYear > 0 && DayOfMonth > 0)
                        {
                            string monthName = new DateTime(2000, MonthOfYear, 1).ToString("MMMM");
                            description = Interval == 1 
                                ? $"Yearly on {monthName} {DayOfMonth}" 
                                : $"Every {Interval} years on {monthName} {DayOfMonth}";
                        }
                        else
                        {
                            description = Interval == 1 ? "Yearly" : $"Every {Interval} years";
                        }
                        break;
                }
                
                // Add end condition
                switch (EndType)
                {
                    case RecurrenceEndType.EndByDate:
                        description += $", until {EndDate.ToString("MMM d, yyyy")}";
                        break;
                        
                    case RecurrenceEndType.EndAfterOccurrences:
                        description += $", {Occurrences} {(Occurrences == 1 ? "occurrence" : "occurrences")}";
                        break;
                }
                
                return description;
            }
        }
        
        /// <summary>
        /// Creates a new RecurrencePattern with default values
        /// </summary>
        public RecurrencePattern()
        {
            Frequency = RecurrenceFrequency.Daily;
            Interval = 1;
            DaysOfWeek = new List<DayOfWeek>();
            DayOfMonth = 1;
            MonthOfYear = 1;
            WeekOfMonth = 1;
            EndDate = DateTime.Now.AddYears(1);
            Occurrences = 10;
            EndType = RecurrenceEndType.Never;
        }
        
        /// <summary>
        /// Formats the list of days of the week as a readable string
        /// </summary>
        /// <param name="singular">If true, returns in singular form (e.g., "Monday" instead of "Mondays")</param>
        /// <returns>A formatted string of days</returns>
        private string FormatDaysOfWeek(bool singular = false)
        {
            if (DaysOfWeek.Count == 0)
            {
                return "";
            }
            
            if (DaysOfWeek.Count == 7)
            {
                return "every day";
            }
            
            List<string> dayNames = new List<string>();
            foreach (DayOfWeek day in DaysOfWeek)
            {
                string dayName = day.ToString();
                if (!singular)
                {
                    dayName += "s";
                }
                dayNames.Add(dayName);
            }
            
            if (dayNames.Count == 1)
            {
                return dayNames[0];
            }
            
            if (dayNames.Count == 2)
            {
                return $"{dayNames[0]} and {dayNames[1]}";
            }
            
            string result = "";
            for (int i = 0; i < dayNames.Count - 1; i++)
            {
                result += dayNames[i] + ", ";
            }
            
            result += "and " + dayNames[dayNames.Count - 1];
            
            return result;
        }
        
        /// <summary>
        /// Gets the ordinal number string (1st, 2nd, 3rd, etc.) for a given number
        /// </summary>
        /// <param name="number">The number to convert to an ordinal string</param>
        /// <returns>The ordinal string</returns>
        private string GetOrdinalNumber(int number)
        {
            if (number <= 0)
            {
                return number.ToString();
            }
            
            switch (number % 100)
            {
                case 11:
                case 12:
                case 13:
                    return number + "th";
            }
            
            switch (number % 10)
            {
                case 1:
                    return number + "st";
                case 2:
                    return number + "nd";
                case 3:
                    return number + "rd";
                default:
                    return number + "th";
            }
        }
        
        /// <summary>
        /// Calculates the next occurrence date based on a reference date
        /// </summary>
        /// <param name="referenceDate">The reference date to calculate from</param>
        /// <returns>The next occurrence date</returns>
        public DateTime GetNextOccurrence(DateTime referenceDate)
        {
            DateTime nextDate = referenceDate;
            
            switch (Frequency)
            {
                case RecurrenceFrequency.Daily:
                    nextDate = nextDate.AddDays(Interval);
                    break;
                    
                case RecurrenceFrequency.Weekly:
                    if (DaysOfWeek.Count > 0)
                    {
                        // Find the next day of week that matches one in our list
                        bool found = false;
                        for (int i = 1; i <= 7; i++)
                        {
                            DateTime checkDate = nextDate.AddDays(i);
                            if (DaysOfWeek.Contains(checkDate.DayOfWeek))
                            {
                                nextDate = checkDate;
                                found = true;
                                break;
                            }
                        }
                        
                        // If we didn't find a matching day, add the interval and try again
                        if (!found)
                        {
                            nextDate = nextDate.AddDays(7 * Interval);
                            
                            // Find the first day of week in our list
                            for (int i = 0; i < 7; i++)
                            {
                                DateTime checkDate = nextDate.AddDays(i);
                                if (DaysOfWeek.Contains(checkDate.DayOfWeek))
                                {
                                    nextDate = checkDate;
                                    break;
                                }
                            }
                        }
                    }
                    else
                    {
                        // Simple weekly recurrence
                        nextDate = nextDate.AddDays(7 * Interval);
                    }
                    break;
                    
                case RecurrenceFrequency.Monthly:
                    if (DayOfMonth > 0)
                    {
                        // Month with specific day of month
                        int month = nextDate.Month;
                        int year = nextDate.Year;
                        
                        // Move to the next interval
                        month += Interval;
                        while (month > 12)
                        {
                            month -= 12;
                            year++;
                        }
                        
                        // Create date with the specified day of month
                        int maxDays = DateTime.DaysInMonth(year, month);
                        int day = Math.Min(DayOfMonth, maxDays);
                        nextDate = new DateTime(year, month, day);
                    }
                    else if (WeekOfMonth > 0 && DaysOfWeek.Count > 0)
                    {
                        // Month with specific week and day of week
                        int month = nextDate.Month;
                        int year = nextDate.Year;
                        
                        // Move to the next interval
                        month += Interval;
                        while (month > 12)
                        {
                            month -= 12;
                            year++;
                        }
                        
                        // Find the specified occurrence of the day of week
                        DayOfWeek targetDayOfWeek = DaysOfWeek[0]; // Use the first specified day of week
                        DateTime firstDayOfMonth = new DateTime(year, month, 1);
                        
                        // Find the first occurrence of the day of week
                        int offset = ((int)targetDayOfWeek - (int)firstDayOfMonth.DayOfWeek + 7) % 7;
                        DateTime firstOccurrence = firstDayOfMonth.AddDays(offset);
                        
                        if (WeekOfMonth <= 4)
                        {
                            // Specific week number
                            nextDate = firstOccurrence.AddDays((WeekOfMonth - 1) * 7);
                        }
                        else
                        {
                            // Last occurrence in the month
                            int daysInMonth = DateTime.DaysInMonth(year, month);
                            DateTime lastDayOfMonth = new DateTime(year, month, daysInMonth);
                            
                            // Find the last occurrence of the day of week
                            int lastOffset = ((int)targetDayOfWeek - (int)lastDayOfMonth.DayOfWeek - 7) % 7;
                            if (lastOffset != 0)
                            {
                                lastOffset += 7;
                            }
                            
                            nextDate = lastDayOfMonth.AddDays(lastOffset);
                        }
                    }
                    else
                    {
                        // Simple monthly recurrence
                        nextDate = nextDate.AddMonths(Interval);
                    }
                    break;
                    
                case RecurrenceFrequency.Yearly:
                    if (MonthOfYear > 0 && DayOfMonth > 0)
                    {
                        // Year with specific month and day
                        int year = nextDate.Year + Interval;
                        
                        // Create date with the specified month and day
                        int maxDays = DateTime.DaysInMonth(year, MonthOfYear);
                        int day = Math.Min(DayOfMonth, maxDays);
                        nextDate = new DateTime(year, MonthOfYear, day);
                    }
                    else
                    {
                        // Simple yearly recurrence
                        nextDate = nextDate.AddYears(Interval);
                    }
                    break;
            }
            
            // Check if we've reached the end condition
            if (EndType == RecurrenceEndType.EndByDate && nextDate > EndDate)
            {
                return DateTime.MinValue; // No more occurrences
            }
            
            return nextDate;
        }
        
        /// <summary>
        /// Check if this recurrence pattern should continue after the given occurrence count
        /// </summary>
        /// <param name="occurrenceCount">The current number of occurrences</param>
        /// <returns>True if there should be more occurrences, false otherwise</returns>
        public bool ShouldContinue(int occurrenceCount)
        {
            if (EndType == RecurrenceEndType.Never)
            {
                return true;
            }
            
            if (EndType == RecurrenceEndType.EndAfterOccurrences)
            {
                return occurrenceCount < Occurrences;
            }
            
            // For EndByDate, we'll check in GetNextOccurrence
            return true;
        }

        #region INotifyPropertyChanged

        public event PropertyChangedEventHandler? PropertyChanged;

        protected virtual void OnPropertyChanged([CallerMemberName] string? propertyName = null)
        {
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
        }

        #endregion
    }
    
    /// <summary>
    /// Represents how a recurrence pattern ends
    /// </summary>
    public enum RecurrenceEndType
    {
        Never,
        EndByDate,
        EndAfterOccurrences
    }
    
    /// <summary>
    /// Represents units for a reminder
    /// </summary>
    public enum ReminderUnit
    {
        Minutes,
        Hours,
        Days,
        Weeks
    }
}