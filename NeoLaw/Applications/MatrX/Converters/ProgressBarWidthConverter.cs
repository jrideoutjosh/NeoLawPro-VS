using System;
using System.Globalization;
using System.Windows.Data;

namespace MatrX.Converters
{
    /// <summary>
    /// Converts a progress value (0-100) to a width for a progress bar
    /// </summary>
    public class ProgressBarWidthConverter : IValueConverter
    {
        /// <summary>
        /// Gets or sets the maximum width for the progress bar
        /// </summary>
        public double MaxWidth { get; set; } = 100;
        
        /// <summary>
        /// Gets or sets the minimum width for the progress bar
        /// </summary>
        public double MinWidth { get; set; } = 0;
        
        /// <summary>
        /// Gets or sets whether to use a logarithmic scale for the progress
        /// </summary>
        public bool UseLogarithmicScale { get; set; } = false;
        
        /// <summary>
        /// Gets or sets whether to invert the value (100% becomes 0%, 0% becomes 100%)
        /// </summary>
        public bool InvertValue { get; set; } = false;

        /// <summary>
        /// Converts a progress value to a width for the progress bar
        /// </summary>
        /// <param name="value">The progress value (0-100) to convert</param>
        /// <param name="targetType">The type of the binding target property</param>
        /// <param name="parameter">Optional parameter (can be used as a multiplier)</param>
        /// <param name="culture">The culture to use in the converter</param>
        /// <returns>A width value for the progress bar</returns>
        public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
        {
            double progressValue = 0;
            
            // Parse the input value
            if (value is double doubleValue)
            {
                progressValue = doubleValue;
            }
            else if (value is int intValue)
            {
                progressValue = intValue;
            }
            else if (value is float floatValue)
            {
                progressValue = floatValue;
            }
            else if (value is string stringValue && double.TryParse(stringValue, out double parsedValue))
            {
                progressValue = parsedValue;
            }
            
            // Ensure the value is between 0 and 100
            progressValue = Math.Max(0, Math.Min(100, progressValue));
            
            // Invert if needed
            if (InvertValue)
            {
                progressValue = 100 - progressValue;
            }
            
            // Apply multiplier if parameter is provided
            if (parameter != null)
            {
                if (parameter is double multiplier)
                {
                    progressValue *= multiplier;
                }
                else if (parameter is int intMultiplier)
                {
                    progressValue *= intMultiplier;
                }
                else if (parameter is string strMultiplier && double.TryParse(strMultiplier, out double parsedMultiplier))
                {
                    progressValue *= parsedMultiplier;
                }
            }
            
            // Calculate the width based on the progress value
            double width;
            
            if (UseLogarithmicScale && progressValue > 0)
            {
                // Logarithmic scale: gives more visual emphasis to small changes in lower values
                // and less emphasis to small changes in higher values
                width = MinWidth + (MaxWidth - MinWidth) * (Math.Log10(progressValue + 1) / Math.Log10(101));
            }
            else
            {
                // Linear scale
                width = MinWidth + (MaxWidth - MinWidth) * (progressValue / 100);
            }
            
            return width;
        }

        /// <summary>
        /// Converts a width value back to a progress value (not implemented)
        /// </summary>
        /// <param name="value">The width to convert back</param>
        /// <param name="targetType">The type of the binding target property</param>
        /// <param name="parameter">Optional parameter (can be used as a divisor)</param>
        /// <param name="culture">The culture to use in the converter</param>
        /// <returns>A progress value if conversion is successful</returns>
        public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture)
        {
            // Return unset value by default
            double progressValue = 0;
            
            if (value is double width)
            {
                // Calculate progress value based on the width
                double range = MaxWidth - MinWidth;
                
                if (Math.Abs(range) < 0.001) // Avoid division by zero
                {
                    return 0;
                }
                
                if (UseLogarithmicScale)
                {
                    // Reverse of logarithmic formula used in Convert method
                    progressValue = Math.Pow(10, (width - MinWidth) / range * Math.Log10(101)) - 1;
                }
                else
                {
                    // Linear conversion
                    progressValue = ((width - MinWidth) / range) * 100;
                }
                
                // Apply divisor if parameter is provided
                if (parameter != null)
                {
                    if (parameter is double divisor && Math.Abs(divisor) > 0.001)
                    {
                        progressValue /= divisor;
                    }
                    else if (parameter is int intDivisor && intDivisor != 0)
                    {
                        progressValue /= intDivisor;
                    }
                    else if (parameter is string strDivisor && 
                             double.TryParse(strDivisor, out double parsedDivisor) && 
                             Math.Abs(parsedDivisor) > 0.001)
                    {
                        progressValue /= parsedDivisor;
                    }
                }
                
                // Invert if needed
                if (InvertValue)
                {
                    progressValue = 100 - progressValue;
                }
                
                // Ensure the result is between 0 and 100
                progressValue = Math.Max(0, Math.Min(100, progressValue));
            }
            
            return progressValue;
        }
    }
}