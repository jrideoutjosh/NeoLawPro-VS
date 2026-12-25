using System;
using System.Windows;
using System.Windows.Data;
using System.Globalization;

namespace MatrX.Converters
{
    /// <summary>
    /// Converts a boolean value to a font weight
    /// </summary>
    public class BoolToFontWeightConverter : IValueConverter
    {
        /// <summary>
        /// Gets or sets the font weight to use when the value is true
        /// </summary>
        public FontWeight TrueWeight { get; set; } = FontWeights.Bold;
        
        /// <summary>
        /// Gets or sets the font weight to use when the value is false
        /// </summary>
        public FontWeight FalseWeight { get; set; } = FontWeights.Normal;
        
        /// <summary>
        /// Gets or sets whether to invert the conversion
        /// </summary>
        public bool IsInverted { get; set; } = false;
        
        /// <summary>
        /// Converts a boolean value to a font weight
        /// </summary>
        /// <param name="value">The boolean value to convert</param>
        /// <param name="targetType">The type of the binding target property</param>
        /// <param name="parameter">Optional parameter (can be used to invert the conversion)</param>
        /// <param name="culture">The culture to use in the converter</param>
        /// <returns>A font weight based on the boolean value</returns>
        public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
        {
            bool boolValue = false;
            
            // Parse the input value
            if (value is bool boolean)
            {
                boolValue = boolean;
            }
            else if (value is string stringValue && bool.TryParse(stringValue, out bool parsedValue))
            {
                boolValue = parsedValue;
            }
            else if (value is int intValue)
            {
                boolValue = intValue != 0;
            }
            
            // Check if we need to invert the value
            if (IsInverted || (parameter is bool paramBool && paramBool) || 
                (parameter is string paramString && (paramString.Equals("invert", StringComparison.OrdinalIgnoreCase) || 
                                                    paramString.Equals("true", StringComparison.OrdinalIgnoreCase))))
            {
                boolValue = !boolValue;
            }
            
            return boolValue ? TrueWeight : FalseWeight;
        }
        
        /// <summary>
        /// Converts a font weight back to a boolean value
        /// </summary>
        /// <param name="value">The font weight to convert back</param>
        /// <param name="targetType">The type of the binding target property</param>
        /// <param name="parameter">Optional parameter (can be used to invert the conversion)</param>
        /// <param name="culture">The culture to use in the converter</param>
        /// <returns>A boolean value based on the font weight</returns>
        public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture)
        {
            bool result = false;
            
            if (value is FontWeight fontWeight)
            {
                // Compare the font weight to the TrueWeight
                result = fontWeight.Equals(TrueWeight);
            }
            
            // Check if we need to invert the value
            if (IsInverted || (parameter is bool paramBool && paramBool) || 
                (parameter is string paramString && (paramString.Equals("invert", StringComparison.OrdinalIgnoreCase) || 
                                                    paramString.Equals("true", StringComparison.OrdinalIgnoreCase))))
            {
                result = !result;
            }
            
            return result;
        }
    }
}
