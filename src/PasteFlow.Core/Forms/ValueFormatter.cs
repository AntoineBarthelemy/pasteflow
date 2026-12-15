using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using PasteFlow.Core.Candidates;
using PasteFlow.Core.Profile;

namespace PasteFlow.Core.Forms;

/// <summary>
/// Writes a value in the format a field asks for, as shown by its label or its help text: "JJ/MM/AAAA",
/// "ex : 0612345678", "AAAA-MM-JJ"...
/// </summary>
/// <remarks>
/// Only the shape changes, never the value: a date stays the same day, a phone number the same line. Without a
/// format shown, or for a value that cannot be read, the value is written as found.
/// </remarks>
public static partial class ValueFormatter
{
    private const int RegexTimeoutMilliseconds = 1000;
    private const int FrenchPhoneDigits = 10;
    private const int IbanGroupSize = 4;

    private static readonly string[] DayFirstFormats = { "d/M/yyyy", "d.M.yyyy", "d-M-yyyy", "yyyy-M-d" };
    private static readonly string[] DayFirstShortYearFormats = { "d/M/yy", "d.M.yy", "d-M-yy" };
    private static readonly string[] MonthFirstFormats = { "M/d/yyyy" };
    private static readonly char[] DecimalSeparators = { '.', ',' };

    /// <summary>
    /// Adapts a value to the format its field asks for.
    /// </summary>
    /// <param name="value">The value found.</param>
    /// <param name="kind">The kind of the value.</param>
    /// <param name="field">The field to fill.</param>
    /// <returns>The value in the format of the field, or unchanged when the field shows no format.</returns>
    public static string Adapt(string value, CandidateKind kind, FormField field)
    {
        ArgumentNullException.ThrowIfNull(value);
        ArgumentNullException.ThrowIfNull(field);

        var format = $"{field.Label} {field.Hint}";
        try
        {
            return kind switch
            {
                CandidateKind.Date => AdaptDate(value, format) ?? value,
                CandidateKind.Phone => AdaptPhone(value, format) ?? value,
                CandidateKind.Iban => AdaptIban(value, format) ?? value,
                CandidateKind.Amount => AdaptAmount(value, format) ?? value,
                CandidateKind.Number => AdaptSocialSecurityNumber(value, format) ?? value,
                CandidateKind.Measure => AdaptMeasure(value, format) ?? value,
                CandidateKind.Time => AdaptTime(value, format) ?? value,
                _ => value,
            };
        }
        catch (RegexMatchTimeoutException)
        {
            return value;
        }
    }

    // « N° de sécurité sociale (13 chiffres) » asks for the number without its key, which has a box of its own
    private static string? AdaptSocialSecurityNumber(string value, string format)
    {
        return value.Length == 15 && SensitiveFormats.IsFrenchSocialSecurityNumber(value) && ThirteenDigitsRegex().IsMatch(format)
            ? value[..13]
            : null;
    }

    // A time is written « 08:30 », what time fields accept everywhere, or « 08h30 » when the field shows it so
    private static string? AdaptTime(string value, string format)
    {
        var time = TimeValueRegex().Match(value);
        if (!time.Success)
        {
            return null;
        }

        var hours = int.Parse(time.Groups["hours"].Value, CultureInfo.InvariantCulture);
        var minutes = time.Groups["minutes"].Success ? time.Groups["minutes"].Value : "00";
        var separator = TimeWithHRegex().IsMatch(format) ? "h" : ":";
        return $"{hours:00}{separator}{minutes}";
    }

    // « Surface habitable (m²) » already shows the unit: only the number is written
    private static string? AdaptMeasure(string value, string format)
    {
        var measure = MeasureRegex().Match(value);
        if (!measure.Success)
        {
            return null;
        }

        var unit = measure.Groups["unit"].Value;

        // « Kilométrage inscrit au compteur » already says the unit: the field takes the number alone, « 87300 »
        if (unit == "km" && format.Contains("kilométrage", StringComparison.OrdinalIgnoreCase) && !format.Contains("km", StringComparison.OrdinalIgnoreCase))
        {
            return WithoutSpaces(measure.Groups["number"].Value);
        }

        var shown = format.Replace("m2", "m²", StringComparison.Ordinal).Replace("m3", "m³", StringComparison.Ordinal);
        return shown.Contains(unit.Replace("m2", "m²", StringComparison.Ordinal).Replace("m3", "m³", StringComparison.Ordinal), StringComparison.OrdinalIgnoreCase)
            ? (format.Contains("sans espace", StringComparison.OrdinalIgnoreCase) ? WithoutSpaces(measure.Groups["number"].Value) : measure.Groups["number"].Value)
            : null;
    }

    private static string WithoutSpaces(string text) => new(text.Where(character => !char.IsWhiteSpace(character)).ToArray());

    private static string? AdaptDate(string value, string format)
    {
        var target = DateFormatOf(format);
        if (target is null)
        {
            return null;
        }

        var text = value.Trim();
        var hasShortYear = text.Split('/', '.', '-')[^1].Length == 2;
        if (hasShortYear && DateOnly.TryParseExact(text, DayFirstShortYearFormats, CultureInfo.InvariantCulture, DateTimeStyles.None, out var shortYearDate))
        {
            // "15/06/45" may be 1945 or 2045: the century is never guessed, the value stays as found
            return target.Contains("yyyy", StringComparison.Ordinal) ? null : shortYearDate.ToString(target, CultureInfo.InvariantCulture);
        }

        return DateOnly.TryParseExact(text, DayFirstFormats, CultureInfo.InvariantCulture, DateTimeStyles.None, out var date)
            || DateOnly.TryParseExact(text, MonthFirstFormats, CultureInfo.InvariantCulture, DateTimeStyles.None, out date)
            ? date.ToString(target, CultureInfo.InvariantCulture)
            : null;
    }

    /// <summary>
    /// Finds the date format a field asks for, written as a pattern ("JJ/MM/AAAA", "YYYY-MM-DD") or shown by an example
    /// ("ex : 31/12/1990").
    /// </summary>
    /// <param name="format">The label and help text of the field.</param>
    /// <returns>The .NET format, or <see langword="null"/> when none is shown.</returns>
    private static string? DateFormatOf(string format)
    {
        var pattern = DatePatternRegex().Match(format);
        if (pattern.Success)
        {
            // "JJ/MM/AAAA" and "DD/MM/YYYY" become "dd/MM/yyyy"
            return pattern.Value.ToUpperInvariant().Replace('J', 'd').Replace('D', 'd').Replace('A', 'y').Replace('Y', 'y');
        }

        var example = DateExampleRegex().Match(format);
        if (!example.Success)
        {
            return null;
        }

        if (example.Groups["iso"].Success)
        {
            return "yyyy-MM-dd";
        }

        var separator = example.Groups["separator"].Value;
        var year = example.Groups["year"].Value.Length == 2 ? "yy" : "yyyy";
        return $"dd{separator}MM{separator}{year}";
    }

    private static string? AdaptPhone(string value, string format)
    {
        var example = PhoneExampleRegex().Match(format);
        var isCompact = (example.Success && !example.Value.Any(char.IsWhiteSpace))
            || format.Contains("sans espace", StringComparison.OrdinalIgnoreCase);
        var isInternational = example.Success && example.Value.StartsWith('+');
        if (!example.Success && !isCompact)
        {
            return null;
        }

        var national = FrenchNationalDigits(value);
        if (national is null)
        {
            return null;
        }

        var digits = isInternational ? "+33" + national[1..] : national;
        if (isCompact)
        {
            return digits;
        }

        // "06 12 34 56 78" or "+33 6 12 34 56 78"
        var groups = new List<string>();
        var rest = isInternational ? national[1..] : national;
        if (isInternational)
        {
            groups.Add("+33");
            groups.Add(rest[..1]);
            rest = rest[1..];
        }

        for (var index = 0; index < rest.Length; index += 2)
        {
            groups.Add(rest.Substring(index, Math.Min(2, rest.Length - index)));
        }

        return string.Join(' ', groups);
    }

    /// <summary>
    /// Gets the ten digits of a French phone number, starting with 0, whatever the way it is written.
    /// </summary>
    /// <param name="value">The phone number, such as "+33 (0)6 12 34 56 78" or "06.12.34.56.78".</param>
    /// <returns>The ten digits, or <see langword="null"/> for a number that is not French.</returns>
    private static string? FrenchNationalDigits(string value)
    {
        var text = value.Replace("(0)", string.Empty, StringComparison.Ordinal).Trim();
        var digits = string.Concat(text.Where(char.IsAsciiDigit));
        if (text.StartsWith("+33", StringComparison.Ordinal) && digits.Length == FrenchPhoneDigits + 1)
        {
            return "0" + digits[2..];
        }

        return !text.StartsWith('+') && digits.Length == FrenchPhoneDigits && digits[0] == '0' ? digits : null;
    }

    private static string? AdaptIban(string value, string format)
    {
        var example = IbanExampleRegex().Match(format);
        var isCompact = (example.Success && !example.Value.Contains(' ', StringComparison.Ordinal))
            || format.Contains("sans espace", StringComparison.OrdinalIgnoreCase);
        if (!example.Success && !isCompact)
        {
            return null;
        }

        var compact = value.Replace(" ", string.Empty, StringComparison.Ordinal).ToUpperInvariant();
        if (isCompact)
        {
            return compact;
        }

        var builder = new StringBuilder(compact.Length + (compact.Length / IbanGroupSize));
        for (var index = 0; index < compact.Length; index++)
        {
            if (index > 0 && index % IbanGroupSize == 0)
            {
                _ = builder.Append(' ');
            }

            _ = builder.Append(compact[index]);
        }

        return builder.ToString();
    }

    private static string? AdaptAmount(string value, string format)
    {
        // A field showing a bare number ("0,00", "ex : 1234.50") wants the number only, without currency or spaces
        var example = NumberExampleRegex().Match(format);
        if (!example.Success)
        {
            return null;
        }

        var decimalSeparator = example.Groups["separator"].Value;
        var amount = AmountRegex().Match(value);
        if (!amount.Success)
        {
            return null;
        }

        // The last "." or "," followed by one or two digits separates the cents; the others group thousands:
        // "1 250,00", "1.250,00", "$1,234.56", "€1,234"
        var number = amount.Value;
        var lastSeparator = number.LastIndexOfAny(DecimalSeparators);
        var hasCents = lastSeparator >= 0 && number.Length - lastSeparator - 1 is 1 or 2;
        var integerPart = string.Concat((hasCents ? number[..lastSeparator] : number).Where(char.IsAsciiDigit));
        return hasCents ? $"{integerPart}{decimalSeparator}{number[(lastSeparator + 1)..].PadRight(2, '0')}" : integerPart;
    }

    [GeneratedRegex(@"\b(?:(?:JJ|DD)[/.\-]?MM[/.\-]?(?:AAAA|YYYY|AA|YY)|MM/(?:JJ|DD)/(?:AAAA|YYYY)|(?:AAAA|YYYY)-MM-(?:JJ|DD))\b", RegexOptions.CultureInvariant | RegexOptions.IgnoreCase, RegexTimeoutMilliseconds)]
    private static partial Regex DatePatternRegex();

    [GeneratedRegex(@"(?<!\d)(?:(?<iso>\d{4}-\d{2}-\d{2})|\d{1,2}(?<separator>[/.\-])\d{1,2}\k<separator>(?<year>\d{4}|\d{2}))(?!\d)", RegexOptions.CultureInvariant, RegexTimeoutMilliseconds)]
    private static partial Regex DateExampleRegex();

    [GeneratedRegex(@"(?:\+33[ .]?(?:\(0\)[ .]?)?[1-9]|0[1-9])(?:[ .]?\d{2}){4}(?!\d)", RegexOptions.CultureInvariant, RegexTimeoutMilliseconds)]
    private static partial Regex PhoneExampleRegex();

    [GeneratedRegex(@"\b[A-Z]{2}\d{2}(?: ?[A-Z0-9]{4}){2,7}(?: ?[A-Z0-9]{1,3})?\b", RegexOptions.CultureInvariant, RegexTimeoutMilliseconds)]
    private static partial Regex IbanExampleRegex();

    [GeneratedRegex(@"(?<![\d.,])\d+(?<separator>[.,])\d{2}(?![\d.,])", RegexOptions.CultureInvariant, RegexTimeoutMilliseconds)]
    private static partial Regex NumberExampleRegex();

    [GeneratedRegex(@"\d(?:[\d   .,]*\d)?", RegexOptions.CultureInvariant, RegexTimeoutMilliseconds)]
    private static partial Regex AmountRegex();

    [GeneratedRegex(@"(?<!d)13(?!d)", RegexOptions.CultureInvariant, RegexTimeoutMilliseconds)]
    private static partial Regex ThirteenDigitsRegex();

    [GeneratedRegex(@"^(?<number>(?:\d{1,3}(?:[ \u00A0\u202F]\d{3})+|\d+)(?:[.,]\d+)?)\s?(?<unit>\S+)$", RegexOptions.CultureInvariant, RegexTimeoutMilliseconds)]
    private static partial Regex MeasureRegex();

    [GeneratedRegex(@"^(?<hours>\d{1,2})\s?[:hH]\s?(?<minutes>[0-5]\d)?$", RegexOptions.CultureInvariant, RegexTimeoutMilliseconds)]
    private static partial Regex TimeValueRegex();

    [GeneratedRegex(@"\b(?:hh?\s?h\s?mm|\d{1,2}h\d{2})\b", RegexOptions.CultureInvariant | RegexOptions.IgnoreCase, RegexTimeoutMilliseconds)]
    private static partial Regex TimeWithHRegex();
}
