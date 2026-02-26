using System;
using System.Globalization;
using System.Windows;
using System.Windows.Data;

namespace Labmaster.Converters
{
    public class NullToVisibilityConverter : IValueConverter
    {
        public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
        {
            bool isNull = value == null;
            
            if (value is string str && string.IsNullOrEmpty(str))
                isNull = true;

            bool isInverse = parameter?.ToString() == "Inverse";

            if (isInverse)
                return isNull ? Visibility.Visible : Visibility.Collapsed;
            
            return isNull ? Visibility.Collapsed : Visibility.Visible;
        }

        public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture)
        {
            throw new NotImplementedException();
        }
    }
}
