// Назначение: Преобразует финансовый результат в цвет для интерфейса.
using System.Globalization;
using System.Windows.Data;
using System.Windows.Media;

namespace InvestmentPortfolio.Converters;

public class ProfitBrushConverter : IValueConverter
{
    private static readonly SolidColorBrush ProfitBrush = CreateBrush(22, 199, 132);
    private static readonly SolidColorBrush LossBrush = CreateBrush(246, 70, 93);
    private static readonly SolidColorBrush NeutralBrush = CreateBrush(138, 149, 167);

    public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
    {
        if (value is not decimal amount)
        {
            return NeutralBrush;
        }

        if (amount > 0)
        {
            return ProfitBrush;
        }

        return amount < 0 ? LossBrush : NeutralBrush;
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
