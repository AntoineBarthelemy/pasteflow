using System.Globalization;
using System.Text;
using PasteFlow.Core.Forms;
using PasteFlow.Core.Matching;
using PasteFlow.Core.Profile;

namespace PasteFlow.Core.Activation;

/// <summary>
/// What the last press of the shortcut did, kept in memory only so that the user can report it in one gesture: the
/// window, the windows read, what was written, what was left empty and why.
/// </summary>
/// <remarks>
/// Directive of 29/11/2026: a report must cost almost nothing to the user. It is never sent anywhere: the menu only
/// puts its text in the clipboard, for the user to paste where they want. Sensitive values are hidden.
/// </remarks>
public sealed record UseReport
{
    /// <summary>
    /// The text that stands for a sensitive value in the report.
    /// </summary>
    public const string HiddenValue = "(valeur sensible masquée)";

    /// <summary>
    /// The longest value written in full in the report.
    /// </summary>
    public const int MaxValueLength = 120;

    /// <summary>
    /// Gets the moment of the press.
    /// </summary>
    public required DateTimeOffset At { get; init; }

    /// <summary>
    /// Gets what the shortcut did, such as "remplir un formulaire" or "coller au curseur".
    /// </summary>
    public required string Gesture { get; init; }

    /// <summary>
    /// Gets the window the shortcut was pressed in.
    /// </summary>
    public PageContext Window { get; init; } = PageContext.Empty;

    /// <summary>
    /// Gets the result of the fill of a form, or <see langword="null"/> for a paste at the cursor.
    /// </summary>
    public FillReport? Fill { get; init; }

    /// <summary>
    /// Gets the value pasted at the cursor, or an empty text when nothing was pasted.
    /// </summary>
    public string Pasted { get; init; } = string.Empty;

    /// <summary>
    /// Gets the window the value pasted at the cursor was read in.
    /// </summary>
    public string PastedFrom { get; init; } = string.Empty;

    /// <summary>
    /// Gets what happened at the cursor when nothing was pasted, such as "liste fermée sans choix".
    /// </summary>
    public string Outcome { get; init; } = string.Empty;

    /// <summary>
    /// Writes the report, in French, ready to be pasted in a message.
    /// </summary>
    /// <param name="version">The version of the application.</param>
    /// <returns>The text of the report, which ends with a line for the user to say what went wrong.</returns>
    public string Describe(string version)
    {
        ArgumentNullException.ThrowIfNull(version);

        var text = new StringBuilder();
        var culture = CultureInfo.GetCultureInfo("fr-FR");
        _ = text.AppendLine(culture, $"Relevé PasteFlow {version}, le {At.ToLocalTime().ToString("dd/MM/yyyy 'à' HH:mm", culture)}");
        _ = text.AppendLine(culture, $"Geste : {Gesture}");
        _ = text.AppendLine(culture, $"Logiciel : {Or(Window.Program)}");
        _ = text.AppendLine(culture, $"Fenêtre : {Or(Window.Title)}{(Window.Site.Length > 0 ? $" ({Window.Site})" : string.Empty)}");

        if (Fill is { } fill)
        {
            _ = text.AppendLine(culture, $"Lu dans : {Or(string.Join(", ", fill.Sources.Select(source => source.Name)))}");
            _ = text.AppendLine(culture, $"Résultat : {fill.Summary()}");
            AppendList(text, culture, "Écrit", fill.FilledValues.Select(value => $"{value.FieldLabel} : {Show(value.Value)} (lu dans {value.SourceName})"));
            AppendList(text, culture, "Laissé vide", fill.FieldsToCheck
                .Where(field => !fill.FailedFields.Contains(field.Field))
                .Select(field => $"{field.Field.Label}{Reason(field)}"));
            AppendList(text, culture, "Pas pu écrire", fill.FailedFields.Select(field => field.Label));
            if (fill.AlreadyFilledCount > 0)
            {
                _ = text.AppendLine(culture, $"Déjà remplis, laissés tels quels : {fill.AlreadyFilledCount}");
            }

            AppendList(text, culture, "Remarques", fill.Notes);
            if (Pasted.Length > 0 || Outcome.Length > 0)
            {
                _ = text.AppendLine(culture, $"Puis, au curseur : {(Pasted.Length > 0 ? $"collé {Show(Pasted)} ({PastedFrom})" : Outcome)}");
            }
        }
        else
        {
            _ = text.AppendLine(culture, $"Résultat : {(Pasted.Length > 0 ? $"collé {Show(Pasted)}{(PastedFrom.Length > 0 ? $" (lu dans {PastedFrom})" : string.Empty)}" : Or(Outcome))}");
        }

        _ = text.AppendLine("Ce qui n'a pas marché : ");
        return text.ToString();
    }

    private static void AppendList(StringBuilder text, CultureInfo culture, string title, IEnumerable<string> lines)
    {
        var items = lines.ToList();
        if (items.Count == 0)
        {
            return;
        }

        _ = text.AppendLine(culture, $"{title} :");
        foreach (var item in items)
        {
            _ = text.AppendLine(culture, $"- {item}");
        }
    }

    private static string Reason(FieldToCheck field)
    {
        var reason = field.Reason.Length > 0 ? $" : {field.Reason}" : string.Empty;
        var proposed = field.Suggestions.Count > 0
            ? $" ; proposé : {string.Join(" / ", field.Suggestions.Take(3).Select(suggestion => Show(suggestion.Value)))}"
            : string.Empty;
        return reason + proposed;
    }

    // A sensitive value is never written in the report; a long one is cut
    private static string Show(string value)
    {
        if (SensitiveFormats.IsSensitiveValue(value) || (value.Length > 0 && value.All(character => character == '•')))
        {
            return HiddenValue;
        }

        var line = value.ReplaceLineEndings(" ").Trim();
        return $"« {(line.Length > MaxValueLength ? string.Concat(line.AsSpan(0, MaxValueLength), "…") : line)} »";
    }

    private static string Or(string text)
    {
        return text.Trim().Length > 0 ? text.Trim() : "inconnu";
    }
}
