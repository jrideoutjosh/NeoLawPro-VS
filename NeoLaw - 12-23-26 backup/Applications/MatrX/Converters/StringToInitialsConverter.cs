using System;
using System.Globalization;
using System.Linq;
using System.Windows.Data;

namespace MatrX.Converters
{
    /// <summary>
    /// Converts a string (like a username or name) to initials
    /// for display in the avatar control
    /// </summary>
    public class StringToInitialsConverter : IValueConverter
    {
        public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
        {
            // Validate input
            bool isValidString = value is string && !string.IsNullOrEmpty((string)value) && !string.IsNullOrWhiteSpace((string)value);
            
            if (!isValidString)
            {
                return "?";
            }
            
            string input = (string)value;
            
            // Single word (just use first two characters)
            if (!input.Contains(" "))
            {
                char firstChar = char.ToUpper(input[0]);
                
                // If it's a single character, just return it
                if (input.Length == 1 || string.IsNullOrWhiteSpace(input.Substring(1)))
                {
                    return firstChar.ToString();
                }
                
                // For first.last@domain.com email format
                if (input.Contains("@") && input.Contains("."))
                {
                    string[] parts = input.Split(new char[] { '@', '.' }, StringSplitOptions.RemoveEmptyEntries);
                    
                    // Ensure we have enough parts for processing
                    if (parts.Length >= 2)
                    {
                        // Try to get email username initials (first.last@domain.com -> FL)
                        if (parts[0].Contains(".") && parts[0].Length > 2)
                        {
                            string[] nameParts = parts[0].Split('.');
                            
                            if (nameParts.Length > 1)
                            {
                                // Check if we have actual name parts (not empty or single char)
                                bool hasValidFirstPart = !string.IsNullOrWhiteSpace(nameParts[0]) && nameParts[0].Length > 0;
                                bool hasValidLastPart = nameParts.Length > 1 && !string.IsNullOrWhiteSpace(nameParts[1]) && nameParts[1].Length > 0;
                                
                                if (hasValidFirstPart && hasValidLastPart)
                                {
                                    return (char.ToUpper(nameParts[0][0]).ToString() + char.ToUpper(nameParts[1][0]).ToString());
                                }
                            }
                        }
                        
                        // Use first two characters of email username if first.last format didn't work
                        int maxInitials = Math.Min(2, parts[0].Length);
                        return parts[0].Substring(0, maxInitials).ToUpper();
                    }
                }
                
                // For username or single-word name, use up to 2 characters
                if (input.Length == 1)
                {
                    return input.ToUpper();
                }
                
                return (firstChar.ToString() + input[1].ToString()).ToUpper();
            }
            
            // Multi-word name (use first letter of first and last words)
            string[] words = input.Split(' ').Where(w => !string.IsNullOrWhiteSpace(w)).ToArray();
            
            if (words.Length > 0)
            {
                char firstInitial = char.ToUpper(words[0][0]);
                
                if (words.Length == 1)
                {
                    // If there's only one word, try to use first two characters
                    return words[0].Length > 1 ? 
                           (firstInitial.ToString() + words[0][1].ToString()).ToUpper() : 
                           firstInitial.ToString();
                }
                
                // Get the last non-empty word
                int lastIndex = words.Length - 1;
                string lastWord = words[lastIndex];
                
                while (string.IsNullOrWhiteSpace(lastWord) && lastIndex > 0)
                {
                    lastIndex--;
                    lastWord = words[lastIndex];
                }
                
                char lastInitial = char.ToUpper(lastWord[0]);
                
                // If it's a multi-part name, return first and last initials
                return firstInitial.ToString() + lastInitial.ToString();
            }
            
            // Default fallback (should never reach here based on validation)
            return "?";
        }

        public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture)
        {
            // Converting back from initials to the original string is not possible
            throw new NotImplementedException("Cannot convert initials back to the original string");
        }
    }
}