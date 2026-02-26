using System;
using System.Globalization;
using System.Windows.Data;

namespace Labmaster.Converters
{
    public class RecordCountConverter : IValueConverter
    {
        public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
        {
            if (value == null || value.ToString() == "")
            {
                return "0条";
            }

            if (int.TryParse(value.ToString(), out int count))
            {
                return $"{count:N0}条";
            }
            return "0条";
        }

        public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture)
        {
            throw new NotImplementedException();
        }
    }
}
