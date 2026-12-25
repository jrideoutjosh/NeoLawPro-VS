using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Windows.Data;
using System.Windows.Media;

namespace MatrX.Converters
{
    /// <summary>
    /// Converts a string (like a category name, color code, or username) to a consistent color brush.
    /// - Can directly convert hex color strings (#RRGGBB or #RGB)
    /// - Maps common category names to specific colors
    /// - Generates a consistent color for any other strings
    /// </summary>
    public class StringToBrushConverter : IValueConverter
    {
        // Cache for previously generated colors
        private static readonly Dictionary<string, SolidColorBrush> _brushCache = new Dictionary<string, SolidColorBrush>();

        // Dictionary for predefined categories
        private static readonly Dictionary<string, SolidColorBrush> _categoryBrushes = new Dictionary<string, SolidColorBrush>(StringComparer.OrdinalIgnoreCase)
        {
            // Standard calendar categories
            { "meeting", new SolidColorBrush(Color.FromRgb(25, 118, 210)) },     // Blue
            { "call", new SolidColorBrush(Color.FromRgb(211, 47, 47)) },         // Red
            { "appointment", new SolidColorBrush(Color.FromRgb(123, 31, 162)) }, // Purple
            { "social", new SolidColorBrush(Color.FromRgb(56, 142, 60)) },       // Green
            { "holiday", new SolidColorBrush(Color.FromRgb(245, 124, 0)) },      // Orange
            { "birthday", new SolidColorBrush(Color.FromRgb(230, 74, 25)) },     // Deep Orange
            { "conference", new SolidColorBrush(Color.FromRgb(123, 31, 162)) },  // Purple
            { "training", new SolidColorBrush(Color.FromRgb(0, 131, 143)) },     // Teal
            { "travel", new SolidColorBrush(Color.FromRgb(0, 96, 100)) },        // Dark Teal
            { "deadline", new SolidColorBrush(Color.FromRgb(183, 28, 28)) },     // Dark Red
            { "reminder", new SolidColorBrush(Color.FromRgb(251, 192, 45)) },    // Amber
            { "personal", new SolidColorBrush(Color.FromRgb(224, 64, 251)) },    // Pink
            { "work", new SolidColorBrush(Color.FromRgb(63, 81, 181)) },         // Indigo
            
            // Task categories/priorities (for consistency with task view)
            { "high", new SolidColorBrush(Color.FromRgb(211, 47, 47)) },         // Red for high priority
            { "medium", new SolidColorBrush(Color.FromRgb(251, 192, 45)) },      // Amber for medium priority  
            { "normal", new SolidColorBrush(Color.FromRgb(25, 118, 210)) },      // Blue for normal priority
            { "low", new SolidColorBrush(Color.FromRgb(56, 142, 60)) }           // Green for low priority
        };

        // Predefined set of colors for consistency and readability when no match is found
        private static readonly List<SolidColorBrush> _predefinedBrushes = new List<SolidColorBrush>()
        {
            new SolidColorBrush(Color.FromRgb(26, 188, 156)),    // Turquoise
            new SolidColorBrush(Color.FromRgb(46, 204, 113)),    // Emerald
            new SolidColorBrush(Color.FromRgb(52, 152, 219)),    // Peter River
            new SolidColorBrush(Color.FromRgb(155, 89, 182)),    // Amethyst
            new SolidColorBrush(Color.FromRgb(52, 73, 94)),      // Wet Asphalt
            
            new SolidColorBrush(Color.FromRgb(22, 160, 133)),    // Green Sea
            new SolidColorBrush(Color.FromRgb(39, 174, 96)),     // Nephritis
            new SolidColorBrush(Color.FromRgb(41, 128, 185)),    // Belize Hole
            new SolidColorBrush(Color.FromRgb(142, 68, 173)),    // Wisteria
            new SolidColorBrush(Color.FromRgb(44, 62, 80)),      // Midnight Blue
            
            new SolidColorBrush(Color.FromRgb(241, 196, 15)),    // Sunflower
            new SolidColorBrush(Color.FromRgb(230, 126, 34)),    // Carrot
            new SolidColorBrush(Color.FromRgb(231, 76, 60)),     // Alizarin
            new SolidColorBrush(Color.FromRgb(149, 165, 166)),   // Concrete
            new SolidColorBrush(Color.FromRgb(127, 140, 141))    // Asbestos
        };

        public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
        {
            // Validate input
            bool isValidString = value is string && !string.IsNullOrEmpty((string)value) && !string.IsNullOrWhiteSpace((string)value);
            
            if (!isValidString)
            {
                // Return a default gray if no valid string is provided
                return new SolidColorBrush(Colors.Gray);
            }
            
            string input = ((string)value).Trim();
            
            // Check if it's a direct color value (hex format)
            if (input.StartsWith("#") && (input.Length == 7 || input.Length == 4))
            {
                try
                {
                    Color color;
                    if (input.Length == 7) // #RRGGBB format
                    {
                        color = (Color)ColorConverter.ConvertFromString(input);
                    }
                    else // #RGB format - expand to #RRGGBB
                    {
                        string expandedColor = "#" + 
                            input[1] + input[1] + 
                            input[2] + input[2] + 
                            input[3] + input[3];
                        color = (Color)ColorConverter.ConvertFromString(expandedColor);
                    }
                    return new SolidColorBrush(color);
                }
                catch
                {
                    // Fallthrough to other methods if color parsing fails
                }
            }
            
            // Check the cache first to avoid regenerating colors for the same strings
            if (_brushCache.ContainsKey(input))
            {
                return _brushCache[input];
            }
            
            // Check for predefined category colors
            string categoryKey = input.Split(new[] { ',', ';', ' ' }, StringSplitOptions.RemoveEmptyEntries).FirstOrDefault() ?? input;
            if (_categoryBrushes.TryGetValue(categoryKey, out SolidColorBrush categoryBrush))
            {
                _brushCache[input] = categoryBrush; // Cache for future
                return categoryBrush;
            }
            
            // Generate a consistent color based on the string's hash if no predefined match
            using (MD5 md5 = MD5.Create())
            {
                // Get hash of the string
                byte[] inputBytes = Encoding.UTF8.GetBytes(input.ToLowerInvariant());
                byte[] hashBytes = md5.ComputeHash(inputBytes);
                
                // Safety check for null
                if (hashBytes == null || hashBytes.Length < 4)
                {
                    return new SolidColorBrush(Colors.Gray);
                }
                
                // Use the first 4 bytes of the hash to make a consistent selection from our predefined colors
                int colorIndex = Math.Abs(BitConverter.ToInt32(hashBytes, 0)) % _predefinedBrushes.Count;
                SolidColorBrush brush = _predefinedBrushes[colorIndex];
                
                // Add to cache for future lookups
                _brushCache[input] = brush;
                
                return brush;
            }
        }

        public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture)
        {
            // This converter doesn't support converting back
            throw new NotImplementedException("Cannot convert color back to the original string");
        }
    }
}