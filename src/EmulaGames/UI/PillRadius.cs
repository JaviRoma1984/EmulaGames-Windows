using System.Globalization;
using System.Windows;
using System.Windows.Data;

namespace EmulaGames.UI;

/** Esquinas de media altura: botones en forma de píldora (WPF dibuja un óvalo si el radio es mayor que el alto). */
public sealed class PillRadius : IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, CultureInfo culture) =>
        new CornerRadius(value is double h && h > 0 ? h / 2 : 0);

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) => throw new NotSupportedException();
}
