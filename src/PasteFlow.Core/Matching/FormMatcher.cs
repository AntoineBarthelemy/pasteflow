using System.Text.RegularExpressions;
using PasteFlow.Core.Candidates;
using PasteFlow.Core.Forms;
using PasteFlow.Core.Reference;

namespace PasteFlow.Core.Matching;

/// <summary>
/// Chooses the values of a whole form, so that the same value is never pasted into two fields.
/// </summary>
/// <remarks>
/// <para>Each field is first matched on its own by <see cref="FieldMatcher"/>. The fields are then served from the
/// surest to the least sure: a field takes its value only if no surer field took it before. A field whose best
/// value is taken may still get another value, only if that value fits it on its own merits.</para>
/// <para>A confirmation field, such as "Confirmez votre email", is the exception: it is meant to receive the same
/// value as the field it confirms.</para>
/// <para>The values of the screen come first. The values of the profile of the user then fill the fields that are
/// about the user, see <see cref="ProfileArbiter"/>. The values of the history only fill the fields still left with
/// nothing plausible; elsewhere they are only proposed.</para>
/// <para>A value read from the image of a window (OCR) is only proposed, never written without the user.</para>
/// <para>Last safety net: a postal code and a commune that do not go together according to La Poste are both left
/// to the user.</para>
/// </remarks>
public static partial class FormMatcher
{
    private const string PlaceOfBirthLabel = "Lieu de naissance";
    private const int MaxFieldsFromBirth = 3;

    /// <summary>
    /// Finds the values of the fields of a form.
    /// </summary>
    /// <param name="fields">The fields to fill, in the order of the form.</param>
    /// <param name="candidates">The values found in the sources.</param>
    /// <returns>A match for each field, in the order of the form.</returns>
    public static IReadOnlyList<FieldMatch> MatchAll(IReadOnlyList<FormField> fields, IReadOnlyList<Candidate> candidates)
    {
        return MatchAll(fields, candidates, ReferenceData.Shared);
    }

    /// <summary>
    /// Finds the values of the fields of a form, checking places against given official lists.
    /// </summary>
    /// <param name="fields">The fields to fill, in the order of the form.</param>
    /// <param name="candidates">The values found in the sources.</param>
    /// <param name="data">The official lists used to check that a postal code and a commune go together.</param>
    /// <returns>A match for each field, in the order of the form.</returns>
    public static IReadOnlyList<FieldMatch> MatchAll(IReadOnlyList<FormField> fields, IReadOnlyList<Candidate> candidates, ReferenceData data)
    {
        return MatchAll(fields, candidates, data, MatchingOptions.Balanced);
    }

    /// <summary>
    /// Finds the values of the fields of a form, with given official lists and thresholds of confidence.
    /// </summary>
    /// <param name="fields">The fields to fill, in the order of the form.</param>
    /// <param name="candidates">The values found in the sources.</param>
    /// <param name="data">The official lists used to check that a postal code and a commune go together.</param>
    /// <param name="options">The thresholds that decide whether a value is sure enough, set by the prudence chosen.</param>
    /// <returns>A match for each field, in the order of the form.</returns>
    public static IReadOnlyList<FieldMatch> MatchAll(
        IReadOnlyList<FormField> fields,
        IReadOnlyList<Candidate> candidates,
        ReferenceData data,
        MatchingOptions options)
    {
        return MatchAll(fields, candidates, data, options, fields);
    }

    /// <summary>
    /// Finds the values of some fields of a form, knowing all its fields.
    /// </summary>
    /// <param name="fields">The fields to fill, in the order of the form.</param>
    /// <param name="candidates">The values found in the sources.</param>
    /// <param name="data">The official lists used to check that a postal code and a commune go together.</param>
    /// <param name="options">The thresholds that decide whether a value is sure enough, set by the prudence chosen.</param>
    /// <param name="formFields">
    /// All the fields of the form, including those already filled: they tell what the other fields mean, such as a
    /// "Prénom" field already filled that makes "Nom" the last name.
    /// </param>
    /// <returns>A match for each field to fill, in the order of the form.</returns>
    public static IReadOnlyList<FieldMatch> MatchAll(
        IReadOnlyList<FormField> fields,
        IReadOnlyList<Candidate> candidates,
        ReferenceData data,
        MatchingOptions options,
        IReadOnlyList<FormField> formFields)
    {
        return MatchAll(fields, candidates, data, options, formFields, PageContext.Empty);
    }

    /// <summary>
    /// Finds the values of some fields of a form, knowing all its fields and the page that shows it.
    /// </summary>
    /// <param name="fields">The fields to fill, in the order of the form.</param>
    /// <param name="candidates">The values found in the sources.</param>
    /// <param name="data">The official lists used to check that a postal code and a commune go together.</param>
    /// <param name="options">The thresholds that decide whether a value is sure enough, set by the prudence chosen.</param>
    /// <param name="formFields">All the fields of the form, including those already filled.</param>
    /// <param name="page">
    /// What the window being filled tells: whether the form is about the user ("Créer un compte") or someone else
    /// ("Nouveau client"), and on which site, to choose among several values of the profile.
    /// </param>
    /// <returns>A match for each field to fill, in the order of the form.</returns>
    public static IReadOnlyList<FieldMatch> MatchAll(
        IReadOnlyList<FormField> fields,
        IReadOnlyList<Candidate> candidates,
        ReferenceData data,
        MatchingOptions options,
        IReadOnlyList<FormField> formFields,
        PageContext page)
    {
        ArgumentNullException.ThrowIfNull(page);
        ArgumentNullException.ThrowIfNull(fields);
        ArgumentNullException.ThrowIfNull(candidates);
        ArgumentNullException.ThrowIfNull(data);
        ArgumentNullException.ThrowIfNull(options);
        ArgumentNullException.ThrowIfNull(formFields);

        // "Nom" means the last name when the form asks the first name elsewhere, the whole name otherwise
        var firstNameAskedApart = formFields.Concat(fields).Any(field => AsksFirstNameOnly(FieldClues.Of(field)));

        // « Informations sur l'acquéreur » above « Prénom »: the first name of the buyer, when the screen says who buys
        var pageRole = LabelConcepts.SingleRoleOf(page.Title) ?? LabelConcepts.SingleRoleOf(TextAboveTheForm(page, formFields.Concat(fields)));

        // « N° SIREN » next to « NOM »: the name of a company, or of whoever has the role of the page
        var isAboutACompany = !firstNameAskedApart && formFields.Concat(fields).Any(field => AsksCompanyNumber(FieldClues.Of(field)));
        var clues = fields
            .Select(field => FieldClues.Of(WithRoleOfThePage(WithPlaceOfBirth(field, formFields), pageRole, candidates, firstNameAskedApart || isAboutACompany), firstNameAskedApart))
            .ToArray();

        // The screen comes first, then the profile for the fields about the user; the history only fills the gaps left
        var screenCandidates = candidates.Where(candidate => !candidate.IsFromHistory && !candidate.IsFromProfile).ToList();
        var profileCandidates = candidates.Where(candidate => candidate.IsFromProfile).ToList();
        var historyCandidates = candidates.Where(candidate => candidate.IsFromHistory).ToList();
        var noTakenValue = new HashSet<string>(StringComparer.Ordinal);
        var context = ScreenContext.From(screenCandidates, formFields.Concat(fields).Select(field => field.Label));
        var firstMatches = fields
            .Select((field, index) => FieldMatcher.Match(field, clues[index], screenCandidates, noTakenValue, options, context))
            .ToArray();
        var matches = new FieldMatch[fields.Count];
        var takenValues = new HashSet<string>(StringComparer.Ordinal);

        // The surest fields choose first; the order of the form decides between equal scores
        var surestFirst = Enumerable.Range(0, fields.Count)
            .OrderByDescending(index => firstMatches[index].IsConfident)
            .ThenByDescending(index => firstMatches[index].Score);
        foreach (var index in surestFirst)
        {
            if (clues[index].IsConfirmation)
            {
                // Safety net exception: a confirmation repeats a value on purpose and takes nothing from others
                matches[index] = firstMatches[index];
                continue;
            }

            var match = takenValues.Count == 0
                ? firstMatches[index]
                : FieldMatcher.Match(fields[index], clues[index], screenCandidates, takenValues, options, context);
            if (match is { IsConfident: true, Candidate: not null })
            {
                _ = takenValues.Add(match.Candidate.Value);

                // The label it was read under is kept too: the same value under another label may still go elsewhere
                _ = takenValues.Add(FieldMatcher.TakenUnder(match.Candidate));
            }

            matches[index] = match;
        }

        NameThePersonBornThatDay(matches, clues, formFields);
        if (isAboutACompany && screenCandidates.Exists(candidate => candidate.Kind == CandidateKind.Company))
        {
            LeavePersonInTheNameOfACompany(matches, clues);
        }

        if (profileCandidates.Count > 0)
        {
            ProfileArbiter.Apply(fields, clues, matches, profileCandidates, takenValues, options, page);
        }

        if (historyCandidates.Count > 0)
        {
            FillGapsFromHistory(fields, clues, matches, historyCandidates, takenValues, options);
        }

        SplitAddresses(matches, clues, formFields.Concat(fields).Select(FieldClues.Of).ToList());
        CheckPostalCodeAndCommune(matches, clues, data);
        LeaveCommuneOfAnUnsureAddress(matches, clues, data, screenCandidates);
        TakeTheAddressOfThePersonOfTheForm(matches, clues, data, screenCandidates, formFields);
        LeaveValuesReadFromImagesToTheUser(matches);
        return matches;
    }

    /// <summary>
    /// Safety net: a value read from the image of a window (OCR) may hold a misread character, such as a 8 read as a 3:
    /// it is proposed, never written without the user.
    /// </summary>
    /// <param name="matches">The matches of the form, changed in place.</param>
    private static void LeaveValuesReadFromImagesToTheUser(FieldMatch[] matches)
    {
        for (var index = 0; index < matches.Length; index++)
        {
            if (matches[index] is { IsConfident: true, Candidate.IsReadFromImage: true } match)
            {
                matches[index] = match with { IsConfident = false, Reason = MatchReasons.ReadFromImage(match.Candidate) };
            }
        }
    }

    /// <summary>
    /// Fills from the history the fields the screen offered nothing plausible for, and adds the values of the history
    /// to the suggestions of the other fields left to the user.
    /// </summary>
    /// <param name="fields">The fields of the form.</param>
    /// <param name="clues">The clues of each field.</param>
    /// <param name="matches">The matches found on screen, changed in place.</param>
    /// <param name="historyCandidates">The values of the history.</param>
    /// <param name="takenValues">The values already given to fields, completed in place.</param>
    /// <param name="options">The thresholds of confidence.</param>
    private static void FillGapsFromHistory(
        IReadOnlyList<FormField> fields,
        FieldClues[] clues,
        FieldMatch[] matches,
        List<Candidate> historyCandidates,
        HashSet<string> takenValues,
        MatchingOptions options)
    {
        var noTakenValue = new HashSet<string>(StringComparer.Ordinal);
        for (var index = 0; index < matches.Length; index++)
        {
            var screenMatch = matches[index];
            if (screenMatch.IsConfident)
            {
                continue;
            }

            var isConfirmation = clues[index].IsConfirmation;
            var historyMatch = FieldMatcher.Match(fields[index], clues[index], historyCandidates, isConfirmation ? noTakenValue : takenValues, options);
            if (screenMatch.Suggestions.Count == 0 && historyMatch is { IsConfident: true, Candidate: not null })
            {
                matches[index] = historyMatch;
                if (!isConfirmation)
                {
                    _ = takenValues.Add(historyMatch.Candidate.Value);
                }

                continue;
            }

            // The screen hesitates: the history does not decide, it only proposes
            matches[index] = screenMatch with
            {
                Suggestions = screenMatch.Suggestions
                    .Concat(historyMatch.Suggestions)
                    .DistinctBy(candidate => candidate.Value, StringComparer.Ordinal)
                    .Take(FieldMatcher.MaxSuggestions)
                    .ToList(),
                Reason = screenMatch.Suggestions.Count == 0 && historyMatch.Suggestions.Count > 0 ? historyMatch.Reason : screenMatch.Reason,
            };
        }
    }

    // A site keeps its own name as title: the heading that says whose form it is comes above the first field
    private static string TextAboveTheForm(PageContext page, IEnumerable<FormField> fields)
    {
        var first = fields
            .Select(field => field.Label.Trim())
            .Where(label => label.Length > 0)
            .Select(label => page.Text.IndexOf(label, StringComparison.Ordinal))
            .Where(index => index >= 0)
            .DefaultIfEmpty(-1)
            .Min();
        return first > 0 ? page.Text[..first] : string.Empty;
    }

    // « Prénom » on a page about « l'acquéreur » is read as « Prénom de l'acquéreur », only when the screen names that
    // role and the field asks a first name or a last name: a whole « Nom » could otherwise take a company
    private static FormField WithRoleOfThePage(FormField field, string? pageRole, IReadOnlyList<Candidate> candidates, bool isNameClear)
    {
        if (pageRole is null)
        {
            return field;
        }

        var concepts = LabelConcepts.From(field.Label);
        var asksPartOfAName = concepts.Contains(LabelConcepts.FirstName) || isNameClear;
        if (!asksPartOfAName || !LabelConcepts.AsksOnlyForAPersonName(concepts))
        {
            return field;
        }

        var withRole = field with { Label = field.Label + " " + pageRole };
        var roleConcepts = LabelConcepts.From(withRole.Label);
        var isRoleOnScreen = candidates.Any(candidate => candidate is { IsFromHistory: false, IsFromProfile: false }
            && LabelConcepts.NamesSameRole(roleConcepts, candidate.Label));
        return isRoleOnScreen ? withRole : field;
    }

    private static bool IsCommuneOfAnAddress(FieldClues clue)
    {
        return clue.ExpectedKinds.Contains(CandidateKind.City) && !clue.Mentions(LabelConcepts.Address) && !clue.Mentions(LabelConcepts.Birth);
    }

    // « Né(e) le » then « à » : the official forms ask the place of birth with that single letter, elsewhere the
    // recipient of a message
    private static FormField WithPlaceOfBirth(FormField field, IReadOnlyList<FormField> formFields)
    {
        if (field.Label.Trim(' ', ':', '*') is not ("à" or "À"))
        {
            return field;
        }

        var position = formFields.Select((item, index) => (item.Id, Index: index)).FirstOrDefault(item => item.Id == field.Id).Index;
        return position > 0 && LabelConcepts.From(formFields[position - 1].Label).Contains(LabelConcepts.Birth)
            ? field with { Label = PlaceOfBirthLabel }
            : field;
    }

    // « … de Thomas Lambert (né le 02/06/1990) » signed by someone else: the form that takes that date of birth asks,
    // right next to it, the first name and the last name of the same person
    private static void NameThePersonBornThatDay(FieldMatch[] matches, FieldClues[] clues, IReadOnlyList<FormField> formFields)
    {
        var births = Enumerable.Range(0, clues.Length)
            .Where(index => clues[index].Mentions(LabelConcepts.Birth) && clues[index].ExpectedKinds.Contains(CandidateKind.Date))
            .ToList();
        if (births.Count != 1 || formFields.Count(field => AsksFirstNameOnly(FieldClues.Of(field))) > 1
            || matches[births[0]] is not { IsConfident: true, Candidate: { BornPerson.Length: > 0 } birth })
        {
            return;
        }

        var person = NameRecognizer.RecognizeSpan(birth.BornPerson, string.Empty, ReferenceData.Shared);
        for (var index = 0; index < matches.Length; index++)
        {
            if (matches[index].IsConfident || Math.Abs(index - births[0]) > MaxFieldsFromBirth
                || clues[index].Mentions(LabelConcepts.Birth) || !clues[index].IsAboutTheSamePersonAs(clues[births[0]]))
            {
                continue;
            }

            var part = person.FirstOrDefault(piece => piece.Kind is CandidateKind.FirstName or CandidateKind.LastName && clues[index].ExpectedKinds.Contains(piece.Kind));
            if (part is not null)
            {
                matches[index] = matches[index] with
                {
                    Candidate = birth with { Value = part.Value, Kind = part.Kind, Label = string.Empty },
                    IsConfident = true,
                    Score = Math.Max(matches[index].Score, FieldMatcher.ConfidenceThreshold),
                    Reason = string.Empty,
                };
            }
        }
    }

    private static bool AsksCompanyNumber(FieldClues clues)
    {
        return clues.Mentions("siren") || clues.Mentions("siret");
    }

    // « Contact : Karim Belaïd » under a company: the « NOM » next to « N° SIREN » is not the one of the person to call
    // (seen on 17/12/2026 on the waste tracking form). It stays proposed, never written alone.
    private static void LeavePersonInTheNameOfACompany(FieldMatch[] matches, FieldClues[] clues)
    {
        for (var index = 0; index < matches.Length; index++)
        {
            if (matches[index] is { IsConfident: true, Candidate: { Kind: CandidateKind.FullName } person }
                && clues[index].HasNoSubjectBesides(LabelConcepts.Name)
                && !clues[index].NamesItsRole(person.Label)
                && !LabelConcepts.From(person.Label).Contains(LabelConcepts.Name))
            {
                matches[index] = matches[index] with { IsConfident = false, Reason = MatchReasons.Unsure(person) };
            }
        }
    }

    private static bool AsksFirstNameOnly(FieldClues clues)
    {
        return clues.ExpectedKinds.Contains(CandidateKind.FirstName);
    }

    // « 9 allée des Tilleuls, Bâtiment B, 51430 Tinqueux » in « Adresse », next to « Code postal » and « Commune »: the
    // address keeps the street, the two fields take the postal code and the commune of that same address
    private static void SplitAddresses(FieldMatch[] matches, FieldClues[] clues, List<FieldClues> formClues)
    {
        var formAsksPostalCode = formClues.Exists(clue => clue.Mentions(LabelConcepts.PostalCode));
        var formAsksCommune = formClues.Exists(clue => IsCommuneOfAnAddress(clue));
        if (!formAsksPostalCode || !formAsksCommune)
        {
            return;
        }

        for (var index = 0; index < matches.Length; index++)
        {
            if (!clues[index].Mentions(LabelConcepts.Address) || clues[index].Mentions(LabelConcepts.PostalCode)
                || matches[index] is not { IsConfident: true, Candidate: { } address }
                || AddressEndRegex().Match(address.Value) is not { Success: true } end)
            {
                continue;
            }

            matches[index] = matches[index] with { Candidate = address with { Value = end.Groups["street"].Value.Trim() } };
            FillFromAddress(matches, clues, address, end.Groups["postalCode"].Value, CandidateKind.Number, clue => clue.Mentions(LabelConcepts.PostalCode));
            FillFromAddress(matches, clues, address, end.Groups["commune"].Value.Trim(), CandidateKind.City, IsCommuneOfAnAddress);
        }
    }

    // A field still unsure takes the value of the address chosen for the form; a sure one is left as it is
    private static void FillFromAddress(FieldMatch[] matches, FieldClues[] clues, Candidate address, string value, CandidateKind kind, Func<FieldClues, bool> isTarget)
    {
        for (var index = 0; index < matches.Length; index++)
        {
            if (isTarget(clues[index]) && !matches[index].IsConfident)
            {
                matches[index] = matches[index] with
                {
                    Candidate = address with { Value = value, Kind = kind },
                    IsConfident = true,
                    Score = Math.Max(matches[index].Score, FieldMatcher.ConfidenceThreshold),
                    Reason = string.Empty,
                };
            }
        }
    }

    [GeneratedRegex(@"^(?<street>.+?),\s*(?<postalCode>\d{5})\s+(?<commune>[^,]+)$", RegexOptions.CultureInvariant, 1000)]
    private static partial Regex AddressEndRegex();

    // « Commune » next to an empty « Code postal », with two addresses on screen: the commune is the one of an address
    // nobody chose. « Moi : Bernard Collin, …, 51370 Saint-Brice-Courcelles » gave the seller's commune to the buyer's
    // form (seen on 14/12/2026). It stays proposed, never written alone.
    private static void LeaveCommuneOfAnUnsureAddress(FieldMatch[] matches, FieldClues[] clues, ReferenceData data, List<Candidate> screenCandidates)
    {
        var postalCodeIndex = Array.FindIndex(clues, clue => clue.Mentions(LabelConcepts.PostalCode) && !clue.Mentions(LabelConcepts.Address));
        if (postalCodeIndex < 0 || matches[postalCodeIndex].IsConfident)
        {
            return;
        }

        var postalCodes = screenCandidates
            .Where(candidate => candidate.Kind == CandidateKind.Number && data.IsPostalCode(candidate.Value))
            .Select(candidate => candidate.Value)
            .Distinct(StringComparer.Ordinal)
            .ToList();
        if (postalCodes.Count < 2)
        {
            return;
        }

        for (var index = 0; index < matches.Length; index++)
        {
            if (index != postalCodeIndex && clues[index].Mentions(LabelConcepts.City) && !clues[index].Mentions(LabelConcepts.Address) && !clues[index].Mentions(LabelConcepts.Birth)
                && matches[index] is { IsConfident: true, Candidate: { Kind: CandidateKind.City } commune })
            {
                matches[index] = matches[index] with { IsConfident = false, Reason = MatchReasons.CommuneOfUnsureAddress(commune) };
            }
        }
    }

    // Two addresses on screen, and a form that already names one person: its « Code postal » and « Commune » are those
    // of the « Adresse : … » written right under that person, never those of the association or of the seller
    private static void TakeTheAddressOfThePersonOfTheForm(FieldMatch[] matches, FieldClues[] clues, ReferenceData data, List<Candidate> screenCandidates, IReadOnlyList<FormField> formFields)
    {
        var formClues = formFields.Select(FieldClues.Of).ToList();
        var postalCodes = Enumerable.Range(0, clues.Length).Where(index => IsPlainPostalCode(clues[index])).ToList();
        var communes = Enumerable.Range(0, clues.Length).Where(index => IsPlainCommune(clues[index])).ToList();

        // A second place, a second person or a company in the form: the address asked may be theirs
        if (postalCodes.Count != 1 || communes.Count != 1
            || matches[postalCodes[0]].IsConfident || matches[communes[0]].IsConfident
            || formClues.Count(clue => clue.Mentions(LabelConcepts.PostalCode)) != 1
            || formClues.Count(AsksFirstNameOnly) > 1
            || formClues.Exists(clue => clue.ExpectedKinds.Contains(CandidateKind.Company))
            || PersonOfTheForm(matches, clues, screenCandidates) is not { } person)
        {
            return;
        }

        var lines = screenCandidates.Where(candidate => string.Equals(ReferenceText.Normalize(candidate.AddressPerson), person, StringComparison.Ordinal)).ToList();
        var codes = lines.Where(candidate => candidate.Kind == CandidateKind.Number && data.IsPostalCode(candidate.Value)).DistinctBy(candidate => candidate.Value, StringComparer.Ordinal).ToList();
        var cities = lines.Where(candidate => candidate.Kind == CandidateKind.City).DistinctBy(candidate => candidate.Value, StringComparer.Ordinal).ToList();
        if (codes.Count != 1 || cities.Count != 1 || !data.IsCommuneOf(codes[0].Value, cities[0].Value))
        {
            return;
        }

        matches[postalCodes[0]] = Sure(matches[postalCodes[0]], codes[0]);
        matches[communes[0]] = Sure(matches[communes[0]], cities[0]);

        // « Son adresse » above them: the street of that same address
        var streets = lines.Where(candidate => candidate.Kind == CandidateKind.Text && candidate.Label.Length > 0)
            .Select(candidate => (Candidate: candidate, End: AddressEndRegex().Match(candidate.Value)))
            .Where(found => found.End.Success && string.Equals(found.End.Groups["postalCode"].Value, codes[0].Value, StringComparison.Ordinal))
            .DistinctBy(found => found.Candidate.Value, StringComparer.Ordinal)
            .ToList();
        var addresses = Enumerable.Range(0, clues.Length).Where(index => clues[index].Mentions(LabelConcepts.Address) && clues[index].HasNoSubjectBesides(LabelConcepts.Address)).ToList();
        if (streets.Count == 1 && addresses.Count == 1 && !matches[addresses[0]].IsConfident)
        {
            matches[addresses[0]] = Sure(matches[addresses[0]], streets[0].Candidate with { Value = streets[0].End.Groups["street"].Value.Trim() });
        }
    }

    private static FieldMatch Sure(FieldMatch match, Candidate candidate)
    {
        return match with
        {
            Candidate = candidate,
            IsConfident = true,
            Score = Math.Max(match.Score, FieldMatcher.ConfidenceThreshold),
            Reason = string.Empty,
        };
    }

    private static bool IsPlainPostalCode(FieldClues clue)
    {
        return clue.Mentions(LabelConcepts.PostalCode) && clue.HasNoSubjectBesides(LabelConcepts.PostalCode);
    }

    private static bool IsPlainCommune(FieldClues clue)
    {
        return IsCommuneOfAnAddress(clue) && clue.HasNoSubjectBesides(LabelConcepts.City);
    }

    // The only person the sure fields talk about, by the date of birth or by the first name and the last name; none
    // when they do not all name the same one
    private static string? PersonOfTheForm(FieldMatch[] matches, FieldClues[] clues, List<Candidate> screenCandidates)
    {
        var people = new HashSet<string>(StringComparer.Ordinal);
        Candidate? firstName = null;
        string? lastName = null;
        for (var index = 0; index < matches.Length; index++)
        {
            if (matches[index] is not { IsConfident: true, Candidate: { } candidate })
            {
                continue;
            }

            if (clues[index].Mentions(LabelConcepts.Birth) && candidate.BornPerson.Length > 0)
            {
                _ = people.Add(ReferenceText.Normalize(candidate.BornPerson));
            }
            else if (candidate.Kind == CandidateKind.FullName)
            {
                _ = people.Add(ReferenceText.Normalize(candidate.Value));
            }
            else if (candidate.Kind == CandidateKind.FirstName)
            {
                firstName = candidate;
            }
            else if (candidate.Kind == CandidateKind.LastName && !clues[index].Mentions(LabelConcepts.Birth))
            {
                lastName = candidate.Value;
            }
        }

        if (firstName is not null && lastName is not null)
        {
            _ = people.Add(ReferenceText.Normalize($"{firstName.Value} {lastName}"));
        }
        else if (firstName is { Label.Length: > 0 })
        {
            // The first name alone, read under « Défendeur »: the whole name written under that same label
            people.UnionWith(screenCandidates
                .Where(candidate => candidate.Kind == CandidateKind.FullName && string.Equals(candidate.Label, firstName.Label, StringComparison.Ordinal)
                    && candidate.Value.StartsWith(firstName.Value + " ", StringComparison.OrdinalIgnoreCase))
                .Select(candidate => ReferenceText.Normalize(candidate.Value)));
        }

        return people.Count == 1 ? people.First() : null;
    }

    /// <summary>
    /// Safety net: a postal code and a commune that do not go together according to La Poste are both left to the
    /// user, since one of them is wrong.
    /// </summary>
    /// <param name="matches">The matches of the form, changed in place.</param>
    /// <param name="clues">The clues of each field.</param>
    /// <param name="data">The official lists.</param>
    private static void CheckPostalCodeAndCommune(FieldMatch[] matches, FieldClues[] clues, ReferenceData data)
    {
        var postalCodeIndex = -1;
        var communeIndex = -1;
        for (var index = 0; index < matches.Length; index++)
        {
            if (!matches[index].IsConfident)
            {
                continue;
            }

            if (clues[index].Mentions(LabelConcepts.PostalCode))
            {
                postalCodeIndex = postalCodeIndex < 0 ? index : postalCodeIndex;
            }
            else if (clues[index].Mentions(LabelConcepts.City) && !clues[index].Mentions(LabelConcepts.Birth))
            {
                communeIndex = communeIndex < 0 ? index : communeIndex;
            }
        }

        LeavePostalCodeOfAnUnsureCommune(matches, clues, data, postalCodeIndex);

        if (postalCodeIndex < 0 || communeIndex < 0
            || matches[postalCodeIndex].Candidate is not { } postalCode
            || matches[communeIndex].Candidate is not { } commune)
        {
            return;
        }

        if (data.IsPostalCode(postalCode.Value) && data.IsCommune(commune.Value) && !data.IsCommuneOf(postalCode.Value, commune.Value))
        {
            var reason = MatchReasons.PostalCodeAndCommune(postalCode.Value, commune.Value);
            matches[postalCodeIndex] = matches[postalCodeIndex] with { IsConfident = false, Reason = reason };
            matches[communeIndex] = matches[communeIndex] with { IsConfident = false, Reason = reason };
        }
    }

    /// <summary>
    /// Safety net: with two addresses on screen (a new one and an old one), the commune left to the user hesitates
    /// between the two; the postal code must not be written alone from one of them, since it may be the old one.
    /// </summary>
    /// <param name="matches">The matches of the form, changed in place.</param>
    /// <param name="clues">The clues of each field.</param>
    /// <param name="data">The official lists.</param>
    /// <param name="postalCodeIndex">The index of the sure postal code, or -1.</param>
    private static void LeavePostalCodeOfAnUnsureCommune(FieldMatch[] matches, FieldClues[] clues, ReferenceData data, int postalCodeIndex)
    {
        if (postalCodeIndex < 0 || matches[postalCodeIndex].Candidate is not { } postalCode || !data.IsPostalCode(postalCode.Value))
        {
            return;
        }

        for (var index = 0; index < matches.Length; index++)
        {
            if (matches[index].IsConfident || !clues[index].Mentions(LabelConcepts.City) || clues[index].Mentions(LabelConcepts.PostalCode) || clues[index].Mentions(LabelConcepts.Birth))
            {
                continue;
            }

            var otherCommune = matches[index].Suggestions
                .Select(candidate => candidate.Value)
                .FirstOrDefault(value => data.IsCommune(value) && !data.IsCommuneOf(postalCode.Value, value));
            if (otherCommune is not null)
            {
                matches[postalCodeIndex] = matches[postalCodeIndex] with
                {
                    IsConfident = false,
                    Suggestions = matches[postalCodeIndex].Suggestions.Count > 0 ? matches[postalCodeIndex].Suggestions : new[] { postalCode },
                    Reason = MatchReasons.PostalCodeAndCommune(postalCode.Value, otherCommune),
                };
                return;
            }
        }
    }
}
