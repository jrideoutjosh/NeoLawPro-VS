using System;
using System.Globalization;
using System.Windows;
using System.Windows.Data;

namespace MatrX.Converters
{
    /// <summary>
    /// Converts a boolean value to a visibility state
    /// </summary>
    public class BooleanToVisibilityConverter : IValueConverter
    {
        /// <summary>
        /// Gets or sets whether the conversion is inverted (true=Collapsed, false=Visible)
        /// </summary>
        public bool IsInverted { get; set; } = false;

        /// <summary>
        /// Gets or sets whether to use Collapsed or Hidden when hiding the element
        /// </summary>
        public bool UseHidden { get; set; } = false;

        /// <summary>
        /// Converts a boolean to a visibility state
        /// </summary>
        public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
        {
            bool isVisible = value is bool boolValue ? boolValue : false;
            
            // If inverted, invert the boolean value
            if (IsInverted)
            {
                isVisible = !isVisible;
            }
            
            // Convert the boolean to visibility
            if (isVisible)
            {
                return Visibility.Visible;
            }
            else
            {
                return UseHidden ? Visibility.Hidden : Visibility.Collapsed;
            }
        }

        /// <summary>
        /// Converts back from a visibility state to a boolean
        /// </summary>
        public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture)
        {
            if (value is Visibility visibility)
            {
                bool isVisible = visibility == Visibility.Visible;
                
                // If inverted, invert the boolean value
                if (IsInverted)
                {
                    isVisible = !isVisible;
                }
                
                return isVisible;
            }
            
            return false;
        }
    }
}