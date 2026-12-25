using System;
using System.Collections.Generic;
using System.Linq;

namespace Common.Models
{
    /// <summary>
    /// Represents a user's gamification profile
    /// </summary>
    public class GamificationProfile
    {
        /// <summary>
        /// Gets or sets the profile ID
        /// </summary>
        public int Id { get; set; }
        
        /// <summary>
        /// Gets or sets the user ID
        /// </summary>
        public int UserId { get; set; }
        
        /// <summary>
        /// Gets or sets the experience points
        /// </summary>
        public int ExperiencePoints { get; set; }
        
        /// <summary>
        /// Gets or sets the level
        /// </summary>
        public int Level { get; set; }
        
        /// <summary>
        /// Gets or sets the profile creation date
        /// </summary>
        public DateTime CreationDate { get; set; }
        
        /// <summary>
        /// Gets or sets the last updated date
        /// </summary>
        public DateTime LastUpdatedDate { get; set; }
        
        /// <summary>
        /// Gets or sets the achievements
        /// </summary>
        public List<Achievement> Achievements { get; set; }
        
        /// <summary>
        /// Gets or sets the badges
        /// </summary>
        public List<Badge> Badges { get; set; }
        
        /// <summary>
        /// Gets or sets the activity streak in days
        /// </summary>
        public int ActivityStreakDays { get; set; }
        
        /// <summary>
        /// Gets or sets the activity history
        /// </summary>
        public Dictionary<DateTime, int> ActivityHistory { get; set; }
        
        /// <summary>
        /// Gets or sets the document creation statistics
        /// </summary>
        public DocumentCreationStats DocumentCreationStats { get; set; }
        
        /// <summary>
        /// Gets or sets the case management statistics
        /// </summary>
        public CaseManagementStats CaseManagementStats { get; set; }
        
        /// <summary>
        /// Gets or sets the billing statistics
        /// </summary>
        public BillingStats BillingStats { get; set; }
        
        /// <summary>
        /// Gets or sets the challenges
        /// </summary>
        public List<Challenge> Challenges { get; set; }
        
        /// <summary>
        /// Gets or sets the overall rank
        /// </summary>
        public int? OverallRank { get; set; }
        
        /// <summary>
        /// Gets or sets the rank by role
        /// </summary>
        public int? RankByRole { get; set; }
        
        /// <summary>
        /// Gets or sets a value indicating whether the user has opted out of gamification
        /// </summary>
        public bool IsOptedOut { get; set; }
        
        /// <summary>
        /// Gets or sets the GPA (Grade Point Average) for document quality (0.0-4.0)
        /// </summary>
        public double DocumentQualityGpa { get; set; }
        
        /// <summary>
        /// Gets the experience points needed for the next level
        /// </summary>
        public int ExperiencePointsForNextLevel => CalculateExperiencePointsForLevel(Level + 1);
        
        /// <summary>
        /// Gets the progress percentage towards the next level
        /// </summary>
        public int LevelProgressPercentage
        {
            get
            {
                var currentLevelXp = CalculateExperiencePointsForLevel(Level);
                var nextLevelXp = CalculateExperiencePointsForLevel(Level + 1);
                var xpInCurrentLevel = ExperiencePoints - currentLevelXp;
                var xpRequiredForNextLevel = nextLevelXp - currentLevelXp;
                
                return (int)Math.Round((double)xpInCurrentLevel / xpRequiredForNextLevel * 100);
            }
        }
        
        /// <summary>
        /// Gets the total number of achievements completed
        /// </summary>
        public int CompletedAchievementsCount => Achievements?.Count(a => a.IsCompleted) ?? 0;
        
        /// <summary>
        /// Gets the total number of badges earned
        /// </summary>
        public int EarnedBadgesCount => Badges?.Count ?? 0;
        
        /// <summary>
        /// Gets the letter grade based on the document quality GPA
        /// </summary>
        public string DocumentQualityGrade
        {
            get
            {
                if (DocumentQualityGpa >= 3.7) return "A";
                if (DocumentQualityGpa >= 3.3) return "A-";
                if (DocumentQualityGpa >= 3.0) return "B+";
                if (DocumentQualityGpa >= 2.7) return "B";
                if (DocumentQualityGpa >= 2.3) return "B-";
                if (DocumentQualityGpa >= 2.0) return "C+";
                if (DocumentQualityGpa >= 1.7) return "C";
                if (DocumentQualityGpa >= 1.3) return "C-";
                if (DocumentQualityGpa >= 1.0) return "D+";
                if (DocumentQualityGpa >= 0.7) return "D";
                return "F";
            }
        }
        
        /// <summary>
        /// Initializes a new instance of the GamificationProfile class
        /// </summary>
        public GamificationProfile()
        {
            Achievements = new List<Achievement>();
            Badges = new List<Badge>();
            ActivityHistory = new Dictionary<DateTime, int>();
            DocumentCreationStats = new DocumentCreationStats();
            CaseManagementStats = new CaseManagementStats();
            BillingStats = new BillingStats();
            Challenges = new List<Challenge>();
            CreationDate = DateTime.Now;
            LastUpdatedDate = DateTime.Now;
            Level = 1;
            ExperiencePoints = 0;
            ActivityStreakDays = 0;
            DocumentQualityGpa = 0.0;
        }
        
        /// <summary>
        /// Calculates the experience points required for a specific level
        /// </summary>
        /// <param name="level">Level</param>
        /// <returns>Experience points required</returns>
        private int CalculateExperiencePointsForLevel(int level)
        {
            // Formula: 100 * (level^2 - level)
            return 100 * (level * level - level);
        }
        
        /// <summary>
        /// Adds experience points to the profile
        /// </summary>
        /// <param name="points">Points to add</param>
        /// <param name="reason">Reason for adding points</param>
        /// <returns>True if the user leveled up; otherwise, false</returns>
        public bool AddExperiencePoints(int points, string reason = null)
        {
            if (IsOptedOut || points <= 0)
                return false;
                
            var originalLevel = Level;
            
            ExperiencePoints += points;
            
            // Check if the user has leveled up
            while (ExperiencePoints >= CalculateExperiencePointsForLevel(Level + 1))
            {
                Level++;
            }
            
            LastUpdatedDate = DateTime.Now;
            
            // Record activity for today
            var today = DateTime.Now.Date;
            if (ActivityHistory.ContainsKey(today))
            {
                ActivityHistory[today] += points;
            }
            else
            {
                ActivityHistory[today] = points;
                
                // Check if we need to update the streak
                var yesterday = today.AddDays(-1);
                if (ActivityHistory.ContainsKey(yesterday))
                {
                    ActivityStreakDays++;
                }
                else
                {
                    ActivityStreakDays = 1;
                }
            }
            
            return Level > originalLevel;
        }
        
        /// <summary>
        /// Adds an achievement to the profile
        /// </summary>
        /// <param name="achievement">Achievement to add</param>
        public void AddAchievement(Achievement achievement)
        {
            if (IsOptedOut || achievement == null)
                return;
                
            // Check if the achievement already exists
            var existingAchievement = Achievements.FirstOrDefault(a => a.Name == achievement.Name);
            
            if (existingAchievement != null)
            {
                // Update existing achievement
                existingAchievement.IsCompleted = achievement.IsCompleted;
                existingAchievement.CompletionDate = achievement.CompletionDate;
                existingAchievement.Progress = achievement.Progress;
            }
            else
            {
                // Add new achievement
                Achievements.Add(achievement);
            }
            
            LastUpdatedDate = DateTime.Now;
        }
        
        /// <summary>
        /// Adds a badge to the profile
        /// </summary>
        /// <param name="badge">Badge to add</param>
        public void AddBadge(Badge badge)
        {
            if (IsOptedOut || badge == null)
                return;
                
            // Check if the badge already exists
            var existingBadge = Badges.FirstOrDefault(b => b.Name == badge.Name);
            
            if (existingBadge == null)
            {
                // Add new badge
                Badges.Add(badge);
                LastUpdatedDate = DateTime.Now;
            }
        }
        
        /// <summary>
        /// Updates the document quality GPA
        /// </summary>
        /// <param name="documentQualityScore">Document quality score (0.0-4.0)</param>
        public void UpdateDocumentQualityGpa(double documentQualityScore)
        {
            if (IsOptedOut || documentQualityScore < 0 || documentQualityScore > 4.0)
                return;
                
            // Calculate the new GPA as a weighted average
            var totalDocuments = DocumentCreationStats.TotalDocumentsCreated;
            
            if (totalDocuments <= 0)
            {
                DocumentQualityGpa = documentQualityScore;
            }
            else
            {
                // Weight the existing GPA by the number of documents already created
                var weightedExistingGpa = DocumentQualityGpa * totalDocuments;
                
                // Add the new score
                var newTotalScore = weightedExistingGpa + documentQualityScore;
                
                // Calculate the new GPA
                DocumentQualityGpa = newTotalScore / (totalDocuments + 1);
            }
            
            // Ensure the GPA is within bounds
            DocumentQualityGpa = Math.Max(0.0, Math.Min(4.0, DocumentQualityGpa));
            
            LastUpdatedDate = DateTime.Now;
        }
        
        /// <summary>
        /// Records a document creation event
        /// </summary>
        /// <param name="documentType">Document type</param>
        /// <param name="wordCount">Word count</param>
        /// <param name="qualityScore">Quality score (0.0-4.0)</param>
        /// <param name="completionTimeMinutes">Completion time in minutes</param>
        public void RecordDocumentCreation(string documentType, int wordCount, double qualityScore, int completionTimeMinutes)
        {
            if (IsOptedOut || string.IsNullOrEmpty(documentType) || wordCount <= 0 || completionTimeMinutes <= 0)
                return;
                
            // Update document creation stats
            DocumentCreationStats.TotalDocumentsCreated++;
            DocumentCreationStats.TotalWordsWritten += wordCount;
            
            // Update document type-specific stats
            if (DocumentCreationStats.DocumentTypeStats.ContainsKey(documentType))
            {
                DocumentCreationStats.DocumentTypeStats[documentType].Count++;
                DocumentCreationStats.DocumentTypeStats[documentType].TotalWordCount += wordCount;
                DocumentCreationStats.DocumentTypeStats[documentType].TotalCompletionTimeMinutes += completionTimeMinutes;
            }
            else
            {
                DocumentCreationStats.DocumentTypeStats[documentType] = new DocumentTypeStats
                {
                    Count = 1,
                    TotalWordCount = wordCount,
                    TotalCompletionTimeMinutes = completionTimeMinutes
                };
            }
            
            // Update document quality GPA
            UpdateDocumentQualityGpa(qualityScore);
            
            // Add experience points (10 points per 100 words)
            AddExperiencePoints((int)(wordCount / 100.0 * 10), "Document Creation");
            
            LastUpdatedDate = DateTime.Now;
        }
        
        /// <summary>
        /// Records a billing event
        /// </summary>
        /// <param name="hoursLogged">Hours logged</param>
        /// <param name="amount">Billing amount</param>
        public void RecordBilling(double hoursLogged, decimal amount)
        {
            if (IsOptedOut || hoursLogged <= 0 || amount <= 0)
                return;
                
            // Update billing stats
            BillingStats.TotalHoursLogged += hoursLogged;
            BillingStats.TotalBillingAmount += amount;
            BillingStats.BillingEventsCount++;
            
            // Add experience points (5 points per hour logged)
            AddExperiencePoints((int)(hoursLogged * 5), "Billing");
            
            LastUpdatedDate = DateTime.Now;
        }
        
        /// <summary>
        /// Records a case management event
        /// </summary>
        /// <param name="eventType">Event type</param>
        public void RecordCaseManagementEvent(string eventType)
        {
            if (IsOptedOut || string.IsNullOrEmpty(eventType))
                return;
                
            // Update case management stats
            CaseManagementStats.TotalCaseActivities++;
            
            // Update event type-specific stats
            if (CaseManagementStats.ActivityTypeStats.ContainsKey(eventType))
            {
                CaseManagementStats.ActivityTypeStats[eventType]++;
            }
            else
            {
                CaseManagementStats.ActivityTypeStats[eventType] = 1;
            }
            
            // Add experience points (3 points per case activity)
            AddExperiencePoints(3, "Case Management");
            
            LastUpdatedDate = DateTime.Now;
        }
    }
    
    /// <summary>
    /// Represents an achievement
    /// </summary>
    public class Achievement
    {
        /// <summary>
        /// Gets or sets the achievement ID
        /// </summary>
        public int Id { get; set; }
        
        /// <summary>
        /// Gets or sets the achievement name
        /// </summary>
        public string Name { get; set; }
        
        /// <summary>
        /// Gets or sets the achievement description
        /// </summary>
        public string Description { get; set; }
        
        /// <summary>
        /// Gets or sets the achievement category
        /// </summary>
        public string Category { get; set; }
        
        /// <summary>
        /// Gets or sets the achievement icon
        /// </summary>
        public string Icon { get; set; }
        
        /// <summary>
        /// Gets or sets a value indicating whether the achievement is completed
        /// </summary>
        public bool IsCompleted { get; set; }
        
        /// <summary>
        /// Gets or sets the completion date
        /// </summary>
        public DateTime? CompletionDate { get; set; }
        
        /// <summary>
        /// Gets or sets the achievement progress (0-100)
        /// </summary>
        public int Progress { get; set; }
        
        /// <summary>
        /// Gets or sets the target value
        /// </summary>
        public int TargetValue { get; set; }
        
        /// <summary>
        /// Gets or sets the current value
        /// </summary>
        public int CurrentValue { get; set; }
        
        /// <summary>
        /// Gets or sets the experience points reward
        /// </summary>
        public int ExperiencePointsReward { get; set; }
        
        /// <summary>
        /// Gets or sets the badge reward
        /// </summary>
        public Badge BadgeReward { get; set; }
    }
    
    /// <summary>
    /// Represents a badge
    /// </summary>
    public class Badge
    {
        /// <summary>
        /// Gets or sets the badge ID
        /// </summary>
        public int Id { get; set; }
        
        /// <summary>
        /// Gets or sets the badge name
        /// </summary>
        public string Name { get; set; }
        
        /// <summary>
        /// Gets or sets the badge description
        /// </summary>
        public string Description { get; set; }
        
        /// <summary>
        /// Gets or sets the badge category
        /// </summary>
        public string Category { get; set; }
        
        /// <summary>
        /// Gets or sets the badge icon
        /// </summary>
        public string Icon { get; set; }
        
        /// <summary>
        /// Gets or sets the badge rarity
        /// </summary>
        public BadgeRarity Rarity { get; set; }
        
        /// <summary>
        /// Gets or sets the earned date
        /// </summary>
        public DateTime EarnedDate { get; set; }
    }
    
    /// <summary>
    /// Represents a badge rarity
    /// </summary>
    public enum BadgeRarity
    {
        /// <summary>
        /// Common rarity
        /// </summary>
        Common,
        
        /// <summary>
        /// Uncommon rarity
        /// </summary>
        Uncommon,
        
        /// <summary>
        /// Rare rarity
        /// </summary>
        Rare,
        
        /// <summary>
        /// Epic rarity
        /// </summary>
        Epic,
        
        /// <summary>
        /// Legendary rarity
        /// </summary>
        Legendary
    }
    
    /// <summary>
    /// Represents document creation statistics
    /// </summary>
    public class DocumentCreationStats
    {
        /// <summary>
        /// Gets or sets the total number of documents created
        /// </summary>
        public int TotalDocumentsCreated { get; set; }
        
        /// <summary>
        /// Gets or sets the total number of words written
        /// </summary>
        public int TotalWordsWritten { get; set; }
        
        /// <summary>
        /// Gets or sets the document type statistics
        /// </summary>
        public Dictionary<string, DocumentTypeStats> DocumentTypeStats { get; set; }
        
        /// <summary>
        /// Gets the average word count per document
        /// </summary>
        public int AverageWordCount => TotalDocumentsCreated > 0 ? TotalWordsWritten / TotalDocumentsCreated : 0;
        
        /// <summary>
        /// Initializes a new instance of the DocumentCreationStats class
        /// </summary>
        public DocumentCreationStats()
        {
            DocumentTypeStats = new Dictionary<string, DocumentTypeStats>();
        }
    }
    
    /// <summary>
    /// Represents document type statistics
    /// </summary>
    public class DocumentTypeStats
    {
        /// <summary>
        /// Gets or sets the count
        /// </summary>
        public int Count { get; set; }
        
        /// <summary>
        /// Gets or sets the total word count
        /// </summary>
        public int TotalWordCount { get; set; }
        
        /// <summary>
        /// Gets or sets the total completion time in minutes
        /// </summary>
        public int TotalCompletionTimeMinutes { get; set; }
        
        /// <summary>
        /// Gets the average word count
        /// </summary>
        public int AverageWordCount => Count > 0 ? TotalWordCount / Count : 0;
        
        /// <summary>
        /// Gets the average completion time in minutes
        /// </summary>
        public int AverageCompletionTimeMinutes => Count > 0 ? TotalCompletionTimeMinutes / Count : 0;
        
        /// <summary>
        /// Gets the average words per minute
        /// </summary>
        public double AverageWordsPerMinute => TotalCompletionTimeMinutes > 0 ? (double)TotalWordCount / TotalCompletionTimeMinutes : 0;
    }
    
    /// <summary>
    /// Represents case management statistics
    /// </summary>
    public class CaseManagementStats
    {
        /// <summary>
        /// Gets or sets the total number of case activities
        /// </summary>
        public int TotalCaseActivities { get; set; }
        
        /// <summary>
        /// Gets or sets the activity type statistics
        /// </summary>
        public Dictionary<string, int> ActivityTypeStats { get; set; }
        
        /// <summary>
        /// Initializes a new instance of the CaseManagementStats class
        /// </summary>
        public CaseManagementStats()
        {
            ActivityTypeStats = new Dictionary<string, int>();
        }
    }
    
    /// <summary>
    /// Represents billing statistics
    /// </summary>
    public class BillingStats
    {
        /// <summary>
        /// Gets or sets the total hours logged
        /// </summary>
        public double TotalHoursLogged { get; set; }
        
        /// <summary>
        /// Gets or sets the total billing amount
        /// </summary>
        public decimal TotalBillingAmount { get; set; }
        
        /// <summary>
        /// Gets or sets the number of billing events
        /// </summary>
        public int BillingEventsCount { get; set; }
        
        /// <summary>
        /// Gets the average hours per billing event
        /// </summary>
        public double AverageHoursPerEvent => BillingEventsCount > 0 ? TotalHoursLogged / BillingEventsCount : 0;
        
        /// <summary>
        /// Gets the average billing amount per event
        /// </summary>
        public decimal AverageAmountPerEvent => BillingEventsCount > 0 ? TotalBillingAmount / BillingEventsCount : 0;
        
        /// <summary>
        /// Gets the average billing rate per hour
        /// </summary>
        public decimal AverageBillingRate => TotalHoursLogged > 0 ? TotalBillingAmount / (decimal)TotalHoursLogged : 0;
    }
    
    /// <summary>
    /// Represents a challenge
    /// </summary>
    public class Challenge
    {
        /// <summary>
        /// Gets or sets the challenge ID
        /// </summary>
        public int Id { get; set; }
        
        /// <summary>
        /// Gets or sets the challenge name
        /// </summary>
        public string Name { get; set; }
        
        /// <summary>
        /// Gets or sets the challenge description
        /// </summary>
        public string Description { get; set; }
        
        /// <summary>
        /// Gets or sets the challenge category
        /// </summary>
        public string Category { get; set; }
        
        /// <summary>
        /// Gets or sets the challenge icon
        /// </summary>
        public string Icon { get; set; }
        
        /// <summary>
        /// Gets or sets the challenge start date
        /// </summary>
        public DateTime StartDate { get; set; }
        
        /// <summary>
        /// Gets or sets the challenge end date
        /// </summary>
        public DateTime EndDate { get; set; }
        
        /// <summary>
        /// Gets or sets a value indicating whether the challenge is active
        /// </summary>
        public bool IsActive { get; set; }
        
        /// <summary>
        /// Gets or sets a value indicating whether the challenge is completed
        /// </summary>
        public bool IsCompleted { get; set; }
        
        /// <summary>
        /// Gets or sets the completion date
        /// </summary>
        public DateTime? CompletionDate { get; set; }
        
        /// <summary>
        /// Gets or sets the challenge progress (0-100)
        /// </summary>
        public int Progress { get; set; }
        
        /// <summary>
        /// Gets or sets the target value
        /// </summary>
        public int TargetValue { get; set; }
        
        /// <summary>
        /// Gets or sets the current value
        /// </summary>
        public int CurrentValue { get; set; }
        
        /// <summary>
        /// Gets or sets the experience points reward
        /// </summary>
        public int ExperiencePointsReward { get; set; }
        
        /// <summary>
        /// Gets or sets the badge reward
        /// </summary>
        public Badge BadgeReward { get; set; }
        
        /// <summary>
        /// Gets a value indicating whether the challenge is expired
        /// </summary>
        public bool IsExpired => EndDate < DateTime.Now && !IsCompleted;
        
        /// <summary>
        /// Gets the days remaining
        /// </summary>
        public int DaysRemaining => IsExpired ? 0 : (EndDate - DateTime.Now).Days;
    }
}