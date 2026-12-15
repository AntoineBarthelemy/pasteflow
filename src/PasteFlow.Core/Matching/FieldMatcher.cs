using PasteFlow.Core.Candidates;
using PasteFlow.Core.Forms;

namespace PasteFlow.Core.Matching;

/// <summary>
/// Chooses, among the candidates, the value that fits a field best and tells whether it is sure enough to fill it.
/// </summary>
/// <remarks>
/// <para>Each candidate gets a score made of:</para>
/// <list type="bullet">
/// <item><description>the kind: a value of the kind expected by the field (an email for "Email") scores high,
/// a value of another recognized kind is excluded;</description></item>
/// <item><description>the labels: the more the label of the value talks about the same thing as the field
/// (its label, technical name or help text, see <see cref="FieldClues"/>), the higher;</description></item>
/// <item><description>uniqueness: the only value of the expected kind on screen is very likely the right one;
/// among several, the only one the window being filled points to (see <see cref="ScreenContext"/>) is too;</description></item>
/// <item><description>closeness: values of farther windows score slightly lower.</description></item>
/// </list>
/// <para>The field is filled only when the best value reaches <see cref="ConfidenceThreshold"/> and is ahead of
/// the second best value by at least <see cref="MinimumLead"/>: when in doubt, the field is left to the user.</para>
/// </remarks>
public static class FieldMatcher
{
    /// <summary>
    /// The minimum score to fill a field without asking, with the default prudence (see <see cref="MatchingOptions"/>).
    /// </summary>
    public const double ConfidenceThreshold = 0.6;

    /// <summary>
    /// The minimum lead of the best value over the second best one to fill a field without asking.
    /// </summary>
    public const double MinimumLead = 0.15;

    /// <summary>
    /// The minimum score to propose a value to the user when the field is not filled; a value of the expected kind
    /// reaches it even without label, a value of no particular kind does not.
    /// </summary>
    public const double SuggestionThreshold = 0.4;

    /// <summary>
    /// The maximum number of values proposed for a field.
    /// </summary>
    public const int MaxSuggestions = 3;

    private const double ExpectedKindScore = 0.5;
    private const double TextKindScore = 0.2;
    private const double LabelWeight = 0.5;
    private const double UniqueKindBonus = 0.2;
    private const double ContextBonus = 0.2;
    private const double RankPenalty = 0.03;
    private const double LinkPenalty = 0.05;
    private const double FormerPenalty = 0.3;
    private const double OwnLabelSimilarity = 0.8;
    private const double NamedInFullSimilarity = 0.9;
    private const char TakenSeparator = '\u0001';

    /// <summary>
    /// Tells how a value given to a field is remembered together with the label it was read under, so that the same
    /// value read under another label may still go to another field.
    /// </summary>
    /// <param name="candidate">The value given to a field.</param>
    /// <returns>The entry to add to the values already given.</returns>
    public static string TakenUnder(Candidate candidate)
    {
        ArgumentNullException.ThrowIfNull(candidate);

        return $"{candidate.Value}{TakenSeparator}{candidate.Label}";
    }

    /// <summary>
    /// Finds the best value for a field.
    /// </summary>
    /// <param name="field">The field to fill.</param>
    /// <param name="candidates">The values found in the sources.</param>
    /// <returns>The best candidate and whether it is confident enough.</returns>
    public static FieldMatch Match(FormField field, IReadOnlyList<Candidate> candidates)
    {
        return Match(field, candidates, new HashSet<string>(StringComparer.Ordinal));
    }

    /// <summary>
    /// Finds the best value for a field, among the values not already taken by other fields.
    /// </summary>
    /// <param name="field">The field to fill.</param>
    /// <param name="candidates">The values found in the sources.</param>
    /// <param name="takenValues">
    /// The values already given to other fields: they are never chosen, but they still count when telling whether
    /// a value is the only one of its kind, so that a field is never filled by elimination.
    /// </param>
    /// <returns>The best candidate and whether it is confident enough.</returns>
    public static FieldMatch Match(FormField field, IReadOnlyList<Candidate> candidates, IReadOnlySet<string> takenValues)
    {
        ArgumentNullException.ThrowIfNull(field);

        return Match(field, FieldClues.Of(field), candidates, takenValues);
    }

    /// <summary>
    /// Finds the best value for a field whose clues are already gathered, among the values not taken by other fields.
    /// </summary>
    /// <param name="field">The field to fill.</param>
    /// <param name="clues">What the field tells about the value it expects, knowing the rest of the form.</param>
    /// <param name="candidates">The values found in the sources.</param>
    /// <param name="takenValues">The values already given to other fields, see <see cref="Match(FormField, IReadOnlyList{Candidate}, IReadOnlySet{string})"/>.</param>
    /// <returns>The best candidate and whether it is confident enough.</returns>
    public static FieldMatch Match(FormField field, FieldClues clues, IReadOnlyList<Candidate> candidates, IReadOnlySet<string> takenValues)
    {
        return Match(field, clues, candidates, takenValues, MatchingOptions.Balanced);
    }

    /// <summary>
    /// Finds the best value for a field whose clues are already gathered, with given thresholds of confidence.
    /// </summary>
    /// <param name="field">The field to fill.</param>
    /// <param name="clues">What the field tells about the value it expects, knowing the rest of the form.</param>
    /// <param name="candidates">The values found in the sources.</param>
    /// <param name="takenValues">The values already given to other fields, see <see cref="Match(FormField, IReadOnlyList{Candidate}, IReadOnlySet{string})"/>.</param>
    /// <param name="options">The thresholds that decide whether the best value is sure enough.</param>
    /// <returns>The best candidate and whether it is confident enough.</returns>
    public static FieldMatch Match(
        FormField field,
        FieldClues clues,
        IReadOnlyList<Candidate> candidates,
        IReadOnlySet<string> takenValues,
        MatchingOptions options)
    {
        return Match(field, clues, candidates, takenValues, options, ScreenContext.Empty);
    }

    /// <summary>
    /// Finds the best value for a field, telling apart values of the same kind with what the window being filled says.
    /// </summary>
    /// <param name="field">The field to fill.</param>
    /// <param name="clues">What the field tells about the value it expects, knowing the rest of the form.</param>
    /// <param name="candidates">The values found in the sources.</param>
    /// <param name="takenValues">The values already given to other fields, see <see cref="Match(FormField, IReadOnlyList{Candidate}, IReadOnlySet{string})"/>.</param>
    /// <param name="options">The thresholds that decide whether the best value is sure enough.</param>
    /// <param name="context">
    /// What the window being filled says: among several values of the expected kind, the only one it points to
    /// scores as high as the only value of its kind would.
    /// </param>
    /// <returns>The best candidate and whether it is confident enough.</returns>
    public static FieldMatch Match(
        FormField field,
        FieldClues clues,
        IReadOnlyList<Candidate> candidates,
        IReadOnlySet<string> takenValues,
        MatchingOptions options,
        ScreenContext context)
    {
        ArgumentNullException.ThrowIfNull(field);
        ArgumentNullException.ThrowIfNull(clues);
        ArgumentNullException.ThrowIfNull(candidates);
        ArgumentNullException.ThrowIfNull(takenValues);
        ArgumentNullException.ThrowIfNull(options);
        ArgumentNullException.ThrowIfNull(context);

        var ranked = RankAll(clues, candidates, takenValues, context);

        if (ranked.Count == 0)
        {
            return new FieldMatch { Field = field, Reason = MatchReasons.NothingFound };
        }

        var best = ranked[0];
        var lead = ranked.Count > 1 ? best.Score - ranked[1].Score : double.MaxValue;
        var isAhead = lead >= options.MinimumLead;

        // « Date et heure de cession » : a date alone or a time alone is only half of the value, never written as if whole
        var isHalfOfDateAndTime = clues.Mentions(LabelConcepts.Date) && clues.Mentions(LabelConcepts.Time)
            && best.Candidate.Kind is CandidateKind.Date or CandidateKind.Time;
        var isSureEnough = best.Score >= options.ConfidenceThreshold && !isHalfOfDateAndTime;

        return new FieldMatch
        {
            Field = field,
            Candidate = best.Candidate,
            Score = best.Score,
            IsConfident = isSureEnough && isAhead,
            Suggestions = ranked
                .Where(scored => scored.Score >= SuggestionThreshold)
                .Take(MaxSuggestions)
                .Select(scored => scored.Candidate)
                .ToList(),
            Reason = ReasonOf(ranked, isSureEnough, isAhead),
        };
    }

    /// <summary>
    /// Ranks the values a field could take, best first, however unsure: the choices to show when nothing is sure.
    /// </summary>
    /// <param name="clues">What the field tells about the value it expects; no clue at all ranks every recognized value.</param>
    /// <param name="candidates">The values found in the sources.</param>
    /// <param name="context">What the window being filled says.</param>
    /// <param name="maxCount">The maximum number of values to return.</param>
    /// <returns>The distinct values, best first; between equal scores, the closest window and the first seen.</returns>
    public static IReadOnlyList<Candidate> Rank(FieldClues clues, IReadOnlyList<Candidate> candidates, ScreenContext context, int maxCount)
    {
        ArgumentNullException.ThrowIfNull(clues);
        ArgumentNullException.ThrowIfNull(candidates);
        ArgumentNullException.ThrowIfNull(context);

        return RankAll(clues, candidates, new HashSet<string>(StringComparer.Ordinal), context)
            .Take(maxCount)
            .Select(scored => scored.Candidate)
            .ToList();
    }

    private static string ReasonOf(List<(Candidate Candidate, double Score)> ranked, bool isSureEnough, bool isAhead)
    {
        if (ranked[0].Score < SuggestionThreshold)
        {
            return MatchReasons.NothingClose;
        }

        // Two values close to each other: naming both says more than "not sure"
        if (!isAhead && ranked[1].Score >= SuggestionThreshold)
        {
            return MatchReasons.Hesitation(ranked[0].Candidate, ranked[1].Candidate);
        }

        return isSureEnough && isAhead ? string.Empty : MatchReasons.Unsure(ranked[0].Candidate);
    }

    private static List<(Candidate Candidate, double Score)> RankAll(
        FieldClues clues,
        IReadOnlyList<Candidate> candidates,
        IReadOnlySet<string> takenValues,
        ScreenContext context)
    {
        // Only the values the field can accept compete, so "the only value of its kind" means the only acceptable one
        var eligible = candidates.Where(candidate => IsEligible(candidate, clues)).ToList();

        // An address behind a link is not seen as such: it never makes a value written on screen less unique
        var distinctValuesByKind = eligible
            .Where(candidate => !candidate.IsLinkAddress)
            .GroupBy(candidate => candidate.Kind)
            .ToDictionary(group => group.Key, group => group.Select(candidate => candidate.Value).Distinct(StringComparer.Ordinal).Count());

        // Among several values of the expected kind, the one the window being filled points to stands out
        var pointedValues = clues.ExpectedKinds.Count > 0
            ? context.ChooseAmong(eligible)
            : new HashSet<string>(StringComparer.Ordinal);

        // « Expéditeur : Verrerie Champenoise » on screen: the name of whoever signs the mail is not the only choice
        var isRoleNamed = eligible.Exists(candidate => IsNameOfTheRole(candidate, clues));

        // The person a letter is sent to is not, for that only reason, the creditor or the sender of that letter
        var addressees = !isRoleNamed && clues.AsksForAPartyOtherThanAddressee()
            ? LetterAddressees(candidates)
            : new HashSet<string>(StringComparer.Ordinal);

        // A value found several times keeps its best score: it is one choice, not several
        return eligible
            .Select(candidate => (Candidate: candidate, Score: Score(candidate, clues, distinctValuesByKind, pointedValues, isRoleNamed || addressees.Contains(candidate.Value))))
            .Where(scored => scored.Score > 0 && (!takenValues.Contains(scored.Candidate.Value) || HasOwnLabel(scored.Candidate, clues, takenValues) || IsOtherUseOfACommune(scored.Candidate, takenValues)))
            .GroupBy(scored => scored.Candidate.Value, StringComparer.Ordinal)
            .Select(group => group.MaxBy(scored => scored.Score))
            .OrderByDescending(scored => scored.Score)
            .ToList();
    }

    /// <summary>
    /// Determines whether a field can accept a candidate at all, whatever its score.
    /// </summary>
    /// <param name="candidate">The candidate to check.</param>
    /// <param name="clues">The clues of the field.</param>
    /// <returns><see langword="true"/> if the candidate may compete for the field; otherwise <see langword="false"/>.</returns>
    private static bool IsEligible(Candidate candidate, FieldClues clues)
    {
        var expectedKinds = clues.ExpectedKinds;
        if (expectedKinds.Count > 0 && !expectedKinds.Contains(candidate.Kind))
        {
            return false;
        }

        // The address behind a link only goes where a link is expected; elsewhere, the text of the link is the value
        if (candidate.IsLinkAddress && !expectedKinds.Contains(CandidateKind.Url))
        {
            return false;
        }

        // « Téléphone portable » took the landline of the signature when no mobile was recognized (seen on 15/12/2026)
        if (candidate.Kind == CandidateKind.Phone && !clues.AcceptsPhone(candidate.Value))
        {
            return false;
        }

        // The commune of an address is not a place of birth, nor the other way round
        if (candidate.Kind == CandidateKind.City
            && NamesABirth(candidate.Label) != clues.Mentions(LabelConcepts.Birth))
        {
            return false;
        }

        // A last name field does not take a whole name read as plain text, such as "Nom : Wei Zhang"
        if (candidate.Kind == CandidateKind.Text && expectedKinds.Contains(CandidateKind.LastName)
            && candidate.Value.Trim().Contains(' ', StringComparison.Ordinal)
            && !LabelConcepts.From(candidate.Label).Contains(LabelConcepts.FamilyName))
        {
            return false;
        }

        // An info of the profile named by the user, such as "Permis : B, véhiculé", never fills a field that asks
        // for a number, such as "Numéro de permis"
        if (candidate is { IsFromProfile: true, Kind: CandidateKind.Text } && clues.AsksForNumber && !candidate.Value.Any(char.IsDigit))
        {
            return false;
        }

        // A bare number that could be a postal code, as in "22 avenue de Laon, 51100 Reims", only goes to another
        // field, such as "N° de la facture", when its label talks about that field
        if (candidate.Kind == CandidateKind.Number && !clues.Mentions(LabelConcepts.PostalCode)
            && ValueValidator.IsFrenchPostalCode(candidate.Value)
            && clues.Similarity(LabelConcepts.From(candidate.Label)) == 0)
        {
            return false;
        }

        // A SIRET field never takes the 9 digits of a SIREN, nor a SIREN field the 14 digits of a SIRET: « SIRET 812 345
        // 676 00017, » gave 812345676 to « Numéro SIRET » (seen on 14/12/2026)
        if (candidate.Kind == CandidateKind.Number && !FitsCompanyNumber(candidate.Value, clues))
        {
            return false;
        }

        // Safety net: a postal code field only takes a real French postal code
        return candidate.Kind != CandidateKind.Number
            || !clues.Mentions(LabelConcepts.PostalCode)
            || ValueValidator.IsFrenchPostalCode(candidate.Value);
    }

    // 14 digits for a SIRET, 9 for a SIREN; a field that names both, such as « SIREN ou SIRET », takes either, and another
    // number, such as the AM number in « N° de la structure (AM, FINESS, ou SIRET) », is left to the other rules
    private static bool FitsCompanyNumber(string value, FieldClues clues)
    {
        var asksSiret = clues.Mentions("siret");
        var asksSiren = clues.Mentions("siren");
        if (asksSiret == asksSiren || !ValueValidator.IsSirenOrSiret(value))
        {
            return true;
        }

        var digits = value.Count(char.IsAsciiDigit);
        return asksSiret ? digits == 14 : digits == 9;
    }

    // A value read on screen and already given to another field may go to this one too when it was read again under
    // another label that names this field: « Dépôt de garantie : 720,00 € » after « Loyer : 720,00 € »
    private static bool HasOwnLabel(Candidate candidate, FieldClues clues, IReadOnlySet<string> takenValues)
    {
        var prefix = $"{candidate.Value}{TakenSeparator}";
        return !candidate.IsFromHistory && !candidate.IsFromProfile && candidate.Label.Length > 0
            && takenValues.Any(taken => taken.StartsWith(prefix, StringComparison.Ordinal))
            && !takenValues.Contains(TakenUnder(candidate))
            && clues.Similarity(LabelConcepts.From(candidate.Label)) >= OwnLabelSimilarity;
    }

    // Born and living in Épernay: the place of birth does not take the commune away from the address, nor the other way
    private static bool IsOtherUseOfACommune(Candidate candidate, IReadOnlySet<string> takenValues)
    {
        var prefix = $"{candidate.Value}{TakenSeparator}";
        var takenLabels = takenValues.Where(taken => taken.StartsWith(prefix, StringComparison.Ordinal)).Select(taken => taken[prefix.Length..]).ToList();
        return candidate.Kind == CandidateKind.City && takenLabels.Count > 0
            && takenLabels.TrueForAll(label => NamesABirth(label) != NamesABirth(candidate.Label));
    }

    private static bool NamesABirth(string label)
    {
        return LabelConcepts.From(label).Contains(LabelConcepts.Birth);
    }

    // A letter opened by a bare « Madame, » or « Monsieur, » is sent to the person named with that title above it:
    // « Madame Claire Fontaine » on the mise en demeure is the debtor, never the creditor (seen on 16/11/2026)
    private static HashSet<string> LetterAddressees(IReadOnlyList<Candidate> candidates)
    {
        var addressees = new HashSet<string>(StringComparer.Ordinal);
        foreach (var window in candidates.GroupBy(candidate => (candidate.SourceRank, candidate.SourceName)))
        {
            if (!window.Any(candidate => candidate.Kind == CandidateKind.Text && IsBareSalutation(candidate.Value)))
            {
                continue;
            }

            addressees.UnionWith(window
                .Where(candidate => candidate.Kind is CandidateKind.FullName or CandidateKind.FirstName or CandidateKind.LastName
                    && StartsWithTitle(candidate.Context))
                .Select(candidate => candidate.Value));
        }

        return addressees;
    }

    private static bool IsBareSalutation(string text)
    {
        var words = Reference.ReferenceText.Normalize(text).Split(' ', StringSplitOptions.RemoveEmptyEntries);
        return words.Length is > 0 and <= 4
            && text.TrimEnd().EndsWith(',')
            && words.All(word => word is "MADAME" or "MONSIEUR" or "MADEMOISELLE" or "MAITRE" or "DOCTEUR" or "CHER" or "CHERE");
    }

    private static bool StartsWithTitle(string context)
    {
        var first = Reference.ReferenceText.Normalize(context).Split(' ', StringSplitOptions.RemoveEmptyEntries).FirstOrDefault();
        return first is "MADAME" or "MONSIEUR" or "MADEMOISELLE" or "MME" or "MLLE" or "M" or "MAITRE" or "ME";
    }

    // « Expéditeur : Verrerie Champenoise » names who has the role; a value with digits is an address or a number
    private static bool IsNameOfTheRole(Candidate candidate, FieldClues clues)
    {
        return !candidate.Value.Any(char.IsDigit) && clues.NamesItsRole(candidate.Label);
    }

    private static double Score(
        Candidate candidate,
        FieldClues clues,
        Dictionary<CandidateKind, int> distinctValuesByKind,
        IReadOnlySet<string> pointedValues,
        bool isRoleNamed)
    {
        var labelConcepts = LabelConcepts.From(candidate.Label);
        var isNameOfTheRole = IsNameOfTheRole(candidate, clues);
        var isOtherThanRole = isRoleNamed && !isNameOfTheRole;
        double score;
        if (clues.ExpectedKinds.Count == 0 || candidate.Kind == CandidateKind.Text)
        {
            // No clue about the expected value, or plain text: only the labels can tell
            score = TextKindScore;
        }
        else
        {
            score = ExpectedKindScore;

            // An address behind a link is only sure when the text of its link talks about the field
            if (candidate.IsLinkAddress)
            {
                score -= LinkPenalty;
            }
            else if (!isOtherThanRole && distinctValuesByKind.GetValueOrDefault(candidate.Kind) == 1)
            {
                // When the screen says who has the role and it is not this value, it is neither unique nor pointed to
                score += UniqueKindBonus;
            }
            else if (!isOtherThanRole && pointedValues.Contains(candidate.Value))
            {
                score += ContextBonus;
            }
        }

        // A plain text whose label is a sentence holding every word of the field names it, however long the sentence
        var similarity = isNameOfTheRole ? 1 : clues.SimilarityOfLabel(candidate.Label);
        if (candidate.Kind == CandidateKind.Text && clues.ExpectedKinds.All(kind => kind == CandidateKind.Text) && clues.IsNamedInFull(labelConcepts))
        {
            similarity = Math.Max(similarity, NamedInFullSimilarity);
        }

        score += LabelWeight * similarity;
        score -= RankPenalty * candidate.SourceRank;

        // A value said to be no longer true ("Ancienne adresse : …") is never sure, unless the field asks for it
        if (labelConcepts.Contains(LabelConcepts.Former) && !clues.Mentions(LabelConcepts.Former))
        {
            score -= FormerPenalty;
        }

        // Without matching label, a plain text is just a line of the screen, never a sure value
        return candidate.Kind == CandidateKind.Text && score <= TextKindScore ? 0 : Math.Max(score, 0);
    }
}
