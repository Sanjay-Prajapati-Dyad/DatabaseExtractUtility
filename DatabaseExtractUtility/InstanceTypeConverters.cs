using System;
using System.Globalization;
using System.Windows.Data;
using System.Windows.Media;

namespace DatabaseExtractUtility
{
    public class InstanceTypeToBrushConverter : IValueConverter
    {
        public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
        {
            var type = (value as string) ?? "";
            if (type.IndexOf("prod", StringComparison.OrdinalIgnoreCase) >= 0 ||
                type.IndexOf("live", StringComparison.OrdinalIgnoreCase) >= 0)
                return new SolidColorBrush(Color.FromRgb(0xC0, 0x39, 0x2B)); // deep red

            if (type.IndexOf("uat", StringComparison.OrdinalIgnoreCase) >= 0 ||
                type.IndexOf("staging", StringComparison.OrdinalIgnoreCase) >= 0 ||
                type.IndexOf("stg", StringComparison.OrdinalIgnoreCase) >= 0)
                return new SolidColorBrush(Color.FromRgb(0xD3, 0x7A, 0x07)); // amber

            if (type.IndexOf("dev", StringComparison.OrdinalIgnoreCase) >= 0 ||
                type.IndexOf("test", StringComparison.OrdinalIgnoreCase) >= 0)
                return new SolidColorBrush(Color.FromRgb(0x1E, 0x7E, 0x34)); // green

            return new SolidColorBrush(Color.FromRgb(0x47, 0x55, 0x69)); // slate gray
        }

        public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture)
        {
            throw new NotSupportedException();
        }
    }

    public class InstanceTypeToShortLabelConverter : IValueConverter
    {
        public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
        {
            var type = (value as string) ?? "";
            if (type.IndexOf("prod", StringComparison.OrdinalIgnoreCase) >= 0) return "PROD";
            if (type.IndexOf("live", StringComparison.OrdinalIgnoreCase) >= 0) return "LIVE";
            if (type.IndexOf("staging", StringComparison.OrdinalIgnoreCase) >= 0) return "STAG";
            if (type.IndexOf("stg", StringComparison.OrdinalIgnoreCase) >= 0) return "STAG";
            if (type.IndexOf("uat", StringComparison.OrdinalIgnoreCase) >= 0) return "UAT";
            if (type.IndexOf("test", StringComparison.OrdinalIgnoreCase) >= 0) return "TEST";
            if (type.IndexOf("dev", StringComparison.OrdinalIgnoreCase) >= 0) return "DEV";
            return type.Length >= 3 ? type.Substring(0, 3).ToUpper() : type.ToUpper();
        }

        public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture)
        {
            throw new NotSupportedException();
        }
    }
}
