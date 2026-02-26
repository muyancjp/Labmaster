using System;
using System.Collections.Generic;
using System.Globalization;
using System.Windows.Data;

namespace Labmaster.Converters
{
    public class TagsConverter : IValueConverter
    {
        public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
        {
            if (value == null)
            {
                return new List<string>();
            }

            var tagsString = value.ToString();
            if (string.IsNullOrEmpty(tagsString))
            {
                return new List<string>();
            }

            var tags = tagsString.Split(new[] { ',', ';' }, StringSplitOptions.RemoveEmptyEntries);
            var result = new List<string>();
            foreach (var tag in tags)
            {
                result.Add(tag.Trim());
            }
            return result;
        }

        public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture)
        {
            throw new NotImplementedException();
        }
    }
}
