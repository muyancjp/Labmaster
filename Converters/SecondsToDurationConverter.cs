using System;
using System.Globalization;
using System.Windows.Data;

namespace Labmaster.Converters
{
    public class SecondsToDurationConverter : IValueConverter
    {
        public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
        {
            if (value == null) return "--";

            int seconds = 0;

            if (value is int intValue)
            {
                seconds = intValue;
            }
            else if (value is long longValue)
            {
                seconds = (int)longValue;
            }
            else if (value is short shortValue)
            {
                seconds = shortValue;
            }
            else if (value is double doubleValue)
            {
                seconds = (int)doubleValue;
            }
            else if (value is float floatValue)
            {
                seconds = (int)floatValue;
            }
            else if (int.TryParse(value.ToString(), out int parsedValue))
            {
                seconds = parsedValue;
            }
            else
            {
                return "--";
            }

            if (seconds == 0) return "--";

            var ts = TimeSpan.FromSeconds(seconds);
            if (ts.TotalHours >= 1)
            {
                return $"{(int)ts.TotalHours}h {ts.Minutes}m";
            }
            else if (ts.TotalMinutes >= 1)
            {
                return $"{ts.Minutes}m {ts.Seconds}s";
            }
            else
            {
                return $"{ts.Seconds}s";
            }
        }

        public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture)
        {
            throw new NotImplementedException();
        }
    }
}
