using System;
using System.Globalization;
using System.Windows;
using System.Windows.Data;

namespace MatrX.Converters
{
    /// <summary>
    /// Converts a boolean value to a Visibility enum value (inverted)
    /// </summary>
    public class BoolToVisibilityInverseConverter : IValueConverter
    {
        /// <summary>
        /// Converts a boolean to a Visibility (true = Collapsed, false = Visible)
        /// </summary>
        public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
        {
            if (value is bool isVisible)
            {
                return isVisible ? Visibility.Collapsed : Visibility.Visible;
            }
            
            return Visibility.Visible;
        }

        /// <summary>
        /// Converts from a Visibility to a boolean (inverted)
        /// </summary>
        public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture)
        {
            if (value is Visibility visibility)
            {
                return visibility != Visibility.Visible;
            }
            
            return true;
        }
    }
}