using System.Text;
using System.Text.RegularExpressions;
using PasteFlow.Core.Candidates;
using PasteFlow.Core.Forms;

namespace PasteFlow.Core.Matching;

/// <summary>
/// What a field tells about the value it expects, gathered from its label, its technical name and its help text.
/// </summary>
/// <remarks>
/// The label shown to the user is the main clue. The technical name (such as "billing_email") and the help text
/// (such as "JJ/MM/AAAA" or "ex : jean.dupont@exemple.fr") take over when the label says nothing about the kind
/// of value expected.
/// </remarks>
public sealed partial class FieldClues
{
    private const int RegexTimeoutMilliseconds = 1000;

    private readonly IReadOnlySet<string>[] _conceptSets;
    private readonly string? _headConcept;
    private readonly IReadOnlySet<string> _labelConcepts;
    private string _label = string.Empty;
    private IReadOnlySet<string> _acronym = new HashSet<string>(StringComparer.Ordinal);
    private IReadOnlySet<string> _mainConcepts = new HashSet<string>(StringComparer.Ordinal);

    private FieldClues(IReadOnlySet<string>[] conceptSets, IReadOnlySet<CandidateKind> expectedKinds, bool isConfirmation, bool asksForNumber, string? headConcept, IReadOnlySet<string> labelConcepts)
    {
        _labelConcepts = labelConcepts;
        _headConcept = headConcept;
        _conceptSets = conceptSets;
        ExpectedKinds = expectedKinds;
        IsConfirmation = isConfirmation;
        AsksForNumber = asksForNumber;
    }

    /// <summary>
    /// Gets the kinds of values the field expects; empty when no clue tells.
    /// </summary>
    public IReadOnlySet<CandidateKind> ExpectedKinds { get; }

    /// <summary>
    /// Gets a value indicating whether the field asks to type again the value of another field,
    /// such as "Confirmez votre email".
    /// </summary>
    public bool IsConfirmation { get; }

    /// <summary>
    /// Gets a value indicating whether the field asks for a number, such as "Numéro de permis" or "N° de dossier".
    /// </summary>
    public bool AsksForNumber { get; }

    /// <summary>
    /// Gathers the clues of a field.
    /// </summary>
    /// <param name="field">The field to understand.</param>
    /// <returns>The clues of the field.</returns>
    public static FieldClues Of(FormField field)
    {
        return Of(field, firstNameAskedApart: false);
    }

    /// <summary>
    /// Gathers the clues of a field, knowing the rest of the form.
    /// </summary>
    /// <param name="field">The field to understand.</param>
    /// <param name="firstNameAskedApart">
    /// Whether the form has a field for the first name: then a "Nom" field expects the last name only.
    /// </param>
    /// <returns>The clues of the field.</returns>
    public static FieldClues Of(FormField field, bool firstNameAskedApart)
    {
        ArgumentNullException.ThrowIfNull(field);

        var labelConcepts = LabelConcepts.From(field.Label);
        var technicalName = SplitTechnicalName(field.TechnicalName);
        var technicalConcepts = LabelConcepts.From(technicalName);
        var hintConcepts = LabelConcepts.From(field.Hint);

        // The first clue that tells the expected kind wins: label, then technical name, then help text
        var expectedKinds = LabelConcepts.ExpectedKinds(labelConcepts, firstNameAskedApart);
        if (expectedKinds.Count == 0)
        {
            expectedKinds = LabelConcepts.ExpectedKinds(technicalConcepts, firstNameAskedApart);
        }

        if (expectedKinds.Count == 0)
        {
            expectedKinds = KindsShownInHint(field.Hint);
        }

        if (expectedKinds.Count == 0)
        {
            expectedKinds = LabelConcepts.ExpectedKinds(hintConcepts, firstNameAskedApart);
        }

        var conceptSets = new[] { labelConcepts, technicalConcepts, hintConcepts }
            .Where(concepts => concepts.Count > 0)
            .ToArray();

        var isConfirmation = LabelConcepts.IsConfirmation(field.Label) || LabelConcepts.IsConfirmation(technicalName);

        var asksForNumber = LabelConcepts.AsksForNumber(field.Label) || LabelConcepts.AsksForNumber(technicalName);

        // « Adresse pendant l'arrêt (si différente) » : the words in brackets only tell when to fill the field
        var mainConcepts = LabelConcepts.From(BracketsRegex().Replace(field.Label, " "));

        return new FieldClues(conceptSets, expectedKinds, isConfirmation, asksForNumber, LabelConcepts.HeadConcept(field.Label), labelConcepts)
        {
            _mainConcepts = mainConcepts,
            _label = field.Label,
            _acronym = LabelConcepts.From(AcronymRegex().Match(field.Label).Groups["acronym"].Value),
        };
    }

    /// <summary>
    /// Determines whether one of the clues of the field talks about a concept.
    /// </summary>
    /// <param name="concept">The concept, one of the constants of <see cref="LabelConcepts"/>.</param>
    /// <returns><see langword="true"/> if a clue talks about the concept; otherwise <see langword="false"/>.</returns>
    public bool Mentions(string concept)
    {
        ArgumentNullException.ThrowIfNull(concept);

        return _conceptSets.Any(concepts => concepts.Contains(concept));
    }

    /// <summary>
    /// Tells whether the field can take a phone number: « Téléphone portable » never takes a French landline.
    /// </summary>
    /// <param name="phone">The phone number.</param>
    /// <returns><see langword="true"/> if the number may go to the field.</returns>
    public bool AcceptsPhone(string phone)
    {
        return LabelConcepts.AcceptsPhone(_label, phone);
    }

    /// <summary>
    /// Tells whether the field asks for the same thing as another one about the same person, the names and the birth
    /// aside: « Nom du salarié » and « Date de naissance du salarié », not « Prénom du parent ».
    /// </summary>
    /// <param name="other">The clues of the other field.</param>
    /// <returns><see langword="true"/> if both fields are about the same person.</returns>
    public bool IsAboutTheSamePersonAs(FieldClues other)
    {
        ArgumentNullException.ThrowIfNull(other);

        return LabelConcepts.SubjectOf(_mainConcepts).SetEquals(LabelConcepts.SubjectOf(other._mainConcepts));
    }

    /// <summary>
    /// Tells whether the field says nothing of whose value it asks: « Code postal », not « Code postal de livraison ».
    /// </summary>
    /// <param name="concept">The concept of the value itself.</param>
    /// <returns><see langword="true"/> if the label talks about that value only.</returns>
    public bool HasNoSubjectBesides(string concept)
    {
        // « Code postal » is read as the postal code and the plain word « code »
        return LabelConcepts.SubjectOf(_mainConcepts).All(word => string.Equals(word, concept, StringComparison.Ordinal) || word is "code");
    }

    /// <summary>
    /// Tells whether the label of a value holds every word of the label of the field, as a sentence that names it:
    /// « Pendant l'arrêt je séjourne chez ma sœur » for « Adresse pendant l'arrêt (si différente) ». A label of a
    /// single word, such as « Adresse », is never named in full by a longer one: it may be anyone's.
    /// </summary>
    /// <param name="labelConcepts">The concepts of the label of the value.</param>
    /// <returns><see langword="true"/> if the label holds at least two words of the field and all of them.</returns>
    public bool IsNamedInFull(IReadOnlySet<string> labelConcepts)
    {
        ArgumentNullException.ThrowIfNull(labelConcepts);

        var specific = _mainConcepts.Where(concept => !LabelConcepts.ShapeConcepts.Contains(concept)).ToList();
        return specific.Count >= 2 && specific.Count == _mainConcepts.Count && specific.TrueForAll(labelConcepts.Contains);
    }

    /// <summary>
    /// Tells whether a value is labeled with the role the field asks the name of, and nothing else: « Expéditeur :
    /// Verrerie Champenoise » for « Nom de l'expéditeur ».
    /// </summary>
    /// <param name="label">The label of the value.</param>
    /// <returns><see langword="true"/> if the label names the role of the field.</returns>
    public bool NamesItsRole(string label)
    {
        return LabelConcepts.NamesSameRole(_labelConcepts, label);
    }

    /// <summary>
    /// Tells whether the field asks for the name of a party other than the person a letter is sent to: « Créancier ».
    /// </summary>
    /// <returns><see langword="true"/> if the field asks for such a party.</returns>
    public bool AsksForAPartyOtherThanAddressee()
    {
        return LabelConcepts.AsksForAPartyOtherThanAddressee(_labelConcepts);
    }

    /// <summary>
    /// Measures how much the label of a value talks about the same thing as the field, a place standing for its
    /// address when the field asks for one: « Lieu de chargement » for « Adresse complète du lieu de chargement ».
    /// </summary>
    /// <param name="label">The label of the value.</param>
    /// <returns>A value from 0 (nothing in common) to 1 (same concepts).</returns>
    public double SimilarityOfLabel(string label)
    {
        ArgumentNullException.ThrowIfNull(label);

        var concepts = LabelConcepts.From(label);
        if (Mentions(LabelConcepts.Address) && !Mentions(LabelConcepts.City) && LabelConcepts.NamesAPlace(label))
        {
            concepts = concepts.Where(concept => concept != LabelConcepts.City).Append(LabelConcepts.Address).ToHashSet(StringComparer.Ordinal);
        }

        return Similarity(concepts);
    }

    /// <summary>
    /// Measures how much a label talks about the same thing as the field, through its best matching clue.
    /// </summary>
    /// <remarks>
    /// When the field says more than the shape of its value, only that counts: for "Date d'échéance", "Échéance"
    /// matches and "Date de facture" does not, though both are dates.
    /// </remarks>
    /// <param name="labelConcepts">The concepts of the label to compare.</param>
    /// <returns>A value from 0 (nothing in common) to 1 (same concepts).</returns>
    public double Similarity(IReadOnlySet<string> labelConcepts)
    {
        ArgumentNullException.ThrowIfNull(labelConcepts);

        if (_conceptSets.Length == 0)
        {
            return 0;
        }

        // « Identifiant créancier SEPA (ICS) » is named by its acronym alone: « ICS FR44ZZZ123456 »
        if (_acronym.Count > 0 && _acronym.SetEquals(labelConcepts))
        {
            return 1;
        }

        // A free text field answered by a shorter label made of its own words, its main word first: « Motif » for
        // « Motif de la consultation ». Fields of names or values are left out: « Nom » alone may be anyone's name
        if (ExpectedKinds.Count == 0 && _headConcept is not null && labelConcepts.Contains(_headConcept)
            && labelConcepts.All(_conceptSets[0].Contains))
        {
            return 1;
        }

        return _conceptSets.Max(concepts => SpecificSimilarity(concepts, labelConcepts));
    }

    private static double SpecificSimilarity(IReadOnlySet<string> fieldConcepts, IReadOnlySet<string> labelConcepts)
    {
        var specific = fieldConcepts.Where(concept => !LabelConcepts.ShapeConcepts.Contains(concept)).ToHashSet(StringComparer.Ordinal);
        if (specific.Count == 0 || specific.Count == fieldConcepts.Count)
        {
            return LabelConcepts.Similarity(fieldConcepts, labelConcepts);
        }

        var labelSpecific = labelConcepts.Where(concept => !LabelConcepts.ShapeConcepts.Contains(concept)).ToHashSet(StringComparer.Ordinal);
        return LabelConcepts.Similarity(specific, labelSpecific);
    }

    /// <summary>
    /// Cuts a technical name into words: "billingEmail", "billing_email" and "billing-email" give "billing email".
    /// </summary>
    /// <param name="technicalName">The technical name of the field.</param>
    /// <returns>The words of the name separated by spaces.</returns>
    private static string SplitTechnicalName(string technicalName)
    {
        var builder = new StringBuilder(technicalName.Length * 2);
        for (var index = 0; index < technicalName.Length; index++)
        {
            var character = technicalName[index];
            if (index > 0 && char.IsUpper(character) && char.IsLower(technicalName[index - 1]))
            {
                _ = builder.Append(' ');
            }

            _ = builder.Append(char.IsLetterOrDigit(character) ? character : ' ');
        }

        return builder.ToString();
    }

    /// <summary>
    /// Finds the kinds of values shown in a help text, such as an email in "ex : jean.dupont@exemple.fr"
    /// or a date in "JJ/MM/AAAA".
    /// </summary>
    /// <param name="hint">The help text of the field.</param>
    /// <returns>The kinds shown in the help text.</returns>
    private static HashSet<CandidateKind> KindsShownInHint(string hint)
    {
        var kinds = TextSegmenter.Segment(hint)
            .Select(piece => piece.Kind)
            .Where(kind => kind != CandidateKind.Text)
            .ToHashSet();

        // "ex : Jean Dupont" shows a whole name, its first and last names are only parts of the example
        if (kinds.Contains(CandidateKind.FullName))
        {
            _ = kinds.Remove(CandidateKind.FirstName);
            _ = kinds.Remove(CandidateKind.LastName);
        }

        if (DatePatternRegex().IsMatch(hint))
        {
            _ = kinds.Add(CandidateKind.Date);
        }

        if (TimePatternRegex().IsMatch(hint))
        {
            _ = kinds.Add(CandidateKind.Time);
        }

        // "0,00" shows an amount without its currency
        if (AmountPatternRegex().IsMatch(hint))
        {
            _ = kinds.Add(CandidateKind.Amount);
        }

        return kinds;
    }

    [GeneratedRegex(@"\b(?:(?:jj|dd)[/.\-]mm[/.\-](?:aaaa|yyyy|aa|yy)|(?:aaaa|yyyy)-mm-(?:jj|dd))\b", RegexOptions.CultureInvariant | RegexOptions.IgnoreCase, RegexTimeoutMilliseconds)]
    private static partial Regex DatePatternRegex();

    [GeneratedRegex(@"^s*(?:exs*:s*)?0[,.]00s*(?:€|EUR)?s*$", RegexOptions.CultureInvariant | RegexOptions.IgnoreCase, RegexTimeoutMilliseconds)]
    private static partial Regex AmountPatternRegex();

    [GeneratedRegex(@"\bhh?\s?[:h]\s?mm\b", RegexOptions.CultureInvariant | RegexOptions.IgnoreCase, RegexTimeoutMilliseconds)]
    private static partial Regex TimePatternRegex();

    [GeneratedRegex(@"\((?<acronym>[A-Z]{3,6})\)", RegexOptions.CultureInvariant, RegexTimeoutMilliseconds)]
    private static partial Regex AcronymRegex();

    [GeneratedRegex(@"\([^()]*\)", RegexOptions.CultureInvariant, RegexTimeoutMilliseconds)]
    private static partial Regex BracketsRegex();
}
