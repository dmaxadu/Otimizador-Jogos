using System.Globalization;
using System.Windows;
using System.Windows.Data;
using System.Windows.Media;

namespace OtimizadorJogos;

/// <summary>
/// Fração (0 a 1) → tracejado de um Ellipse, para desenhar o anel de progresso.
/// Parâmetro: "diâmetro;espessura" do Ellipse (ex.: "184;16").
/// </summary>
public sealed class FracaoParaTracejado : IValueConverter
{
    public object? Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        var fracao = Math.Clamp(System.Convert.ToDouble(value ?? 0d, CultureInfo.InvariantCulture), 0, 1);
        var partes = (parameter as string ?? "184;16").Split(';');
        var diametro = double.Parse(partes[0], CultureInfo.InvariantCulture);
        var espessura = double.Parse(partes[1], CultureInfo.InvariantCulture);

        // O traço do Ellipse fica dentro dos limites: o raio do traço é (D - E) / 2.
        // O tracejado é medido em múltiplos da espessura.
        var circunferencia = Math.PI * (diametro - espessura) / espessura;
        return new DoubleCollection { fracao * circunferencia, circunferencia * 2 };
    }

    public object? ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        throw new NotSupportedException();
}

/// <summary>Número maior que zero → Visible; senão Collapsed.</summary>
public sealed class MaiorQueZeroParaVisibilidade : IValueConverter
{
    public object? Convert(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        System.Convert.ToDouble(value ?? 0d, CultureInfo.InvariantCulture) > 0 ? Visibility.Visible : Visibility.Collapsed;

    public object? ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        throw new NotSupportedException();
}

/// <summary>true → Collapsed; false → Visible.</summary>
public sealed class InverterParaVisibilidade : IValueConverter
{
    public object? Convert(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        value is true ? Visibility.Collapsed : Visibility.Visible;

    public object? ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        throw new NotSupportedException();
}
