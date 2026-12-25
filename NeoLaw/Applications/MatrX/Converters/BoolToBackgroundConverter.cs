using System;
using System.Globalization;
using System.Windows;
using System.Windows.Data;
using System.Windows.Media;

namespace MatrX.Converters
{
    /// <summary>
    /// Converts a boolean value to a background brush
    /// </summary>
    public class BoolToBackgroundConverter : IValueConverter
    {
        /// <summary>
        /// Gets or sets the brush to use when the value is true
        /// </summary>
        public Brush TrueBrush { get; set; } = new SolidColorBrush(Color.FromRgb(41, 128, 185)); // Default blue

        /// <summary>
        /// Gets or sets the brush to use when the value is false
        /// </summary>
        public Brush FalseBrush { get; set; } = new SolidColorBrush(Color.FromRgb(236, 240, 241)); // Default light gray

        /// <summary>
        /// Converts a boolean to a background brush (true = TrueBrush, false = FalseBrush)
        /// </summary>
        public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
        {
            if (value is bool isSelected)
            {
                return isSelected ? TrueBrush : FalseBrush;
            }
            
            return FalseBrush;
        }

        /// <summary>
        /// Converts back from a brush to a boolean
        /// </summary>
        public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture)
        {
            // This is a one-way converter
            throw new NotImplementedException("Two-way conversion is not supported.");
        }
    }
}