using System.Globalization;
using System.Windows;
using System.Windows.Data;
using System.Windows.Media;

namespace InvestmentPortfolio.Converters;

public class ProfitBrushConverter : IValueConverter
{
    private static readonly SolidColorBrush ProfitBrush = CreateBrush(47, 125, 80);
    private static readonly SolidColorBrush LossBrush = CreateBrush(181, 74, 74);
    private static readonly SolidColorBrush NeutralBrush = CreateBrush(104, 113, 109);

    public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
    {
        if (value is not decimal amount)
        {
            return NeutralBrush;
        }

        if (amount > 0)
        {
            return Application.Current.Resources["ProfitBrush"] as Brush ?? ProfitBrush;
        }

        if (amount < 0)
        {
            return Application.Current.Resources["LossBrush"] as Brush ?? LossBrush;
        }

        return Application.Current.Resources["MutedBrush"] as Brush ?? NeutralBrush;
    }

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture)
    {
        throw new NotSupportedException();
    }

    private static SolidColorBrush CreateBrush(byte red, byte green, byte blue)
    {
        var brush = new SolidColorBrush(Color.FromRgb(red, green, blue));
        brush.Freeze();
        return brush;
    }
}
