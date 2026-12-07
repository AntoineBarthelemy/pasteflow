using System.Text.RegularExpressions;
using PasteFlow.Core.Forms;

namespace PasteFlow.Core.Picking;

/// <summary>
/// Tells whether a field waits for the path of a file or a folder, from its own words or the title of its window.
/// </summary>
public static partial class PathField
{
    private const int RegexTimeoutMilliseconds = 1000;

    /// <summary>
    /// Tells whether a field waits for a path: « Path: », « Chemin », « Fichier », or a box titled « Open a File or Directory ».
    /// </summary>
    /// <param name="field">The field the cursor is in.</param>
    /// <param name="windowTitle">The title of the window in front.</param>
    /// <returns><see langword="true"/> when a path is what the field waits for.</returns>
    public static bool IsAskedBy(FormField field, string windowTitle)
    {
        ArgumentNullException.ThrowIfNull(field);
        ArgumentNullException.ThrowIfNull(windowTitle);

        var words = PassageFinder.Fold(string.Join(' ', field.Label, field.TechnicalName, field.Hint));
        return FieldWordsRegex().IsMatch(words) || DialogTitleRegex().IsMatch(PassageFinder.Fold(windowTitle));
    }

    [GeneratedRegex(
        @"(?<![\p{L}\p{N}])(?:path|chemin|file ?name|file|fichier|dossier|folder|directory|repertoire|emplacement)(?![\p{L}\p{N}])",
        RegexOptions.CultureInvariant,
        RegexTimeoutMilliseconds)]
    private static partial Regex FieldWordsRegex();

    [GeneratedRegex(
        @"^(?:open|ouvrir|save as|enregistrer sous|select|choisir|selectionner|importer|import)\b.*\b(?:file|fichier|folder|dossier|directory|repertoire)s?\b",
        RegexOptions.CultureInvariant,
        RegexTimeoutMilliseconds)]
    private static partial Regex DialogTitleRegex();
}
