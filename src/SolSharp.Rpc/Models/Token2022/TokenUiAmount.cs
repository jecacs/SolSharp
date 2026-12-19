using System.Globalization;

namespace SolSharp.Rpc.Models.Token2022;

internal static class TokenUiAmount
{
    internal static double DecimalScale(byte decimals)
    {
        // Match num_traits::pow's multiplication order; Math.Pow can round differently.
        var exponent = (int)decimals;
        if (exponent == 0)
            return 1;

        var value = 10d;
        while ((exponent & 1) == 0)
        {
            value *= value;
            exponent >>= 1;
        }

        var result = value;
        while (exponent > 1)
        {
            exponent >>= 1;
            value *= value;
            if ((exponent & 1) != 0)
                result *= value;
        }

        return result;
    }

    internal static string Format(double value, byte decimals)
    {
        if (double.IsPositiveInfinity(value))
            return "inf";
        if (double.IsNegativeInfinity(value))
            return "-inf";
        if (double.IsNaN(value))
            return "NaN";

        var text = value.ToString($"F{decimals}", CultureInfo.InvariantCulture);
        return decimals == 0 ? text : text.TrimEnd('0').TrimEnd('.');
    }

    internal static bool TryParse(string? text, out double value)
    {
        value = 0;
        if (string.IsNullOrEmpty(text))
            return false;

        var unsigned = text.AsSpan();
        var negative = unsigned[0] == '-';
        if (unsigned[0] is '+' or '-')
            unsigned = unsigned[1..];

        if (unsigned.Equals("inf", StringComparison.OrdinalIgnoreCase) || unsigned.Equals("infinity", StringComparison.OrdinalIgnoreCase))
        {
            value = negative ? double.NegativeInfinity : double.PositiveInfinity;
            return true;
        }

        if (unsigned.Equals("nan", StringComparison.OrdinalIgnoreCase))
        {
            value = double.NaN;
            return true;
        }

        foreach (var character in text)
            if (character is not (>= '0' and <= '9') and not '+' and not '-' and not '.' and not 'e' and not 'E')
                return false;

        return double.TryParse(text, NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint | NumberStyles.AllowExponent, CultureInfo.InvariantCulture, out value);
    }

    internal static bool TryToAmount(double value, bool round, out ulong amount)
    {
        amount = 0;
        if (value > ulong.MaxValue || value < 0 || double.IsNaN(value))
            return false;

        value = round ? Math.Round(value, MidpointRounding.AwayFromZero) : Math.Truncate(value);
        // Rust's float-to-integer cast saturates, including the accepted rounded 2^64 boundary.
        amount = value >= ulong.MaxValue ? ulong.MaxValue : checked((ulong)value);
        return true;
    }
}
