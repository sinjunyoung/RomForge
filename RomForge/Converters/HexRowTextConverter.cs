using RomForge.Core.Services.Browser;
using System.Globalization;
using System.Windows.Data;

namespace RomForge.Converters;

public sealed class HexRowTextConverter : IMultiValueConverter
{
    public object Convert(object[] values, Type targetType, object parameter, CultureInfo culture)
    {
        if (values.Length < 2 || values[0] is not HexRow row || values[1] is not HexEncodingOption option)
            return string.Empty;

        return option.Decode(row.Bytes);
    }

    public object[] ConvertBack(object value, Type[] targetTypes, object parameter, CultureInfo culture) => throw new NotSupportedException();
}
