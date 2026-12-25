using System;
using System.Globalization;
using System.Windows;
using System.Windows.Data;
using System.Windows.Media;

namespace MatrX.Converters
{
    /// <summary>
    /// Converts a boolean value to a foreground brush
    /// </summary>
    public class BoolToForegroundConverter : IValueConverter
    {
        /// <summary>
        /// Gets or sets the brush to use when the value is true
        /// </summary>
        public Brush TrueBrush { get; set; } = new SolidColorBrush(Colors.White); // Default white

        /// <summary>
        /// Gets or sets the brush to use when the value is false
        /// </summary>
        public Brush FalseBrush { get; set; } = new SolidColorBrush(Colors.Black); // Default black

        /// <summary>
        /// Converts a boolean to a foreground brush (true = TrueBrush, false = FalseBrush)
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