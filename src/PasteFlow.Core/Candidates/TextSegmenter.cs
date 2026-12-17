using System.Text.RegularExpressions;
using PasteFlow.Core.Matching;
using PasteFlow.Core.Profile;
using PasteFlow.Core.Reference;

namespace PasteFlow.Core.Candidates;

/// <summary>
/// Cuts a text into units of meaning that could be pasted: recognized values (emails, phone numbers, dates,
/// amounts, references...) with the label that introduces them, "label: value" pairs and plain lines.
/// </summary>
/// <remarks>
/// The rules run line by line. A line made only of a label ending with ":" labels the value of the next line.
/// People, communes, countries and companies are recognized through the official lists (see <see cref="NameRecognizer"/>).
/// </remarks>
public static partial class TextSegmenter
{
    /// <summary>
    /// The maximum length of a plain line kept as a piece; longer lines are paragraphs, not values to paste.
    /// </summary>
    public const int MaxPieceLength = 200;

    /// <summary>
    /// The maximum length of a label.
    /// </summary>
    public const int MaxLabelLength = 40;

    private const int RegexTimeoutMilliseconds = 1000;
    private const int MinReferenceLength = 4;

    private const int SocialSecurityLength = 15;
    private const int SocialSecurityBodyLength = 13;
    private const string SocialSecurityKeyLabel = "Clé";
    private const string BirthPlaceLabel = "Lieu de naissance";

    private static readonly HashSet<CandidateKind> PersonKinds = new() { CandidateKind.FirstName, CandidateKind.LastName, CandidateKind.FullName };

    // The small words between two values of the same thing: « le 23/11/2026 à 08:30 »
    private static readonly HashSet<string> LinkingWords = new(StringComparer.Ordinal) { "à", "a", "le", "la", "de", "du", "au", "vers", "dès", "et", "puis" };

    private static readonly char[] LineBreaks = { '\r', '\n' };
    private static readonly char[] LabelTrimmedChars = { ' ', '\t', ':', '-', '–', '—', '|', '(', '[', ',', ';', '<', '"' };
    private static readonly char[] UrlTrimmedEndChars = { '.', ',', ';', ':', '!', '?', ')', ']', '\'', '"' };

    /// <summary>
    /// Recognizers in priority order: a span taken by one recognizer is not seen by the next ones.
    /// </summary>
    private static readonly (Func<Regex> Pattern, CandidateKind Kind)[] Recognizers =
    {
        (EmailRegex, CandidateKind.Email),
        (UrlRegex, CandidateKind.Url),
        (IbanRegex, CandidateKind.Iban),
        (SpacedVatRegex, CandidateKind.Reference),
        (SocialSecurityRegex, CandidateKind.Number),
        (CarPlateRegex, CandidateKind.Reference),
        (CompanyNumberRegex, CandidateKind.Number),
        (PhoneRegex, CandidateKind.Phone),
        (DateRegex, CandidateKind.Date),
        (TimeRegex, CandidateKind.Time),
        (AmountRegex, CandidateKind.Amount),
        (NumberedReferenceRegex, CandidateKind.Reference),
        (MeasureRegex, CandidateKind.Measure),
        (ReferenceRegex, CandidateKind.Reference),
        (NumberRegex, CandidateKind.Number),
        (CollectiveAgreementRegex, CandidateKind.Text),
    };

    /// <summary>
    /// Cuts a text into units of meaning, in their order of appearance, without duplicates.
    /// </summary>
    /// <param name="text">The text to cut.</param>
    /// <returns>The pieces of the text.</returns>
    public static IReadOnlyList<TextPiece> Segment(string text)
    {
        return Segment(text, ReferenceData.Shared);
    }

    /// <summary>
    /// Cuts a text into units of meaning, in their order of appearance, without duplicates, with given official lists.
    /// </summary>
    /// <param name="text">The text to cut.</param>
    /// <param name="data">The official lists used to recognize people, communes, countries and companies.</param>
    /// <returns>The pieces of the text.</returns>
    public static IReadOnlyList<TextPiece> Segment(string text, ReferenceData data)
    {
        ArgumentNullException.ThrowIfNull(text);
        ArgumentNullException.ThrowIfNull(data);

        var pieces = new List<TextPiece>();
        var pendingLabel = string.Empty;
        var personAbove = string.Empty;
        var personOnlyAbove = string.Empty;
        foreach (var line in text.Split(LineBreaks, StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries).Select(WithoutListMarker).SelectMany(SplitPairs))
        {
            if (IsLabelOnly(line))
            {
                pendingLabel = CleanLabel(line);
                continue;
            }

            // « Nom de la Page : copie-colle » then the value alone on the next line: the words after the colon only
            // say what to do with the value, which is the next line
            if (CopyInstructionLabel(line) is { } instructed)
            {
                pendingLabel = instructed;
                continue;
            }

            var linePieces = SegmentLine(line, pendingLabel, data);

            // « Demandeuse : Mme Camille Perrot, née Vidal », then « Née le 17/05/1991 » alone on the next line
            if (personAbove.Length > 0 && BornLineRegex().IsMatch(line))
            {
                linePieces = linePieces.Select(piece => piece.Kind == CandidateKind.Date && BornLineRegex().IsMatch(piece.Label + " ") ? piece with { BornPerson = personAbove } : piece).ToList();
            }

            // « Donateur : M. Philippe Gaillard », then « Adresse : 31 rue des Moissons, 51200 Épernay » on the next line
            if (personOnlyAbove.Length > 0 && PlainAddressLineRegex().IsMatch(line))
            {
                var resident = personOnlyAbove;
                linePieces = linePieces.Select(piece => piece with { AddressPerson = resident }).ToList();
            }

            var people = linePieces.Where(piece => piece.Kind == CandidateKind.FullName).Select(piece => piece.Value).Distinct(StringComparer.Ordinal).ToList();
            personAbove = people.Count == 1 ? people[0] : string.Empty;

            // « Kevin Roussel, Garage Martin SARL »: the address below may be the one of the company
            personOnlyAbove = linePieces.Exists(piece => piece.Kind == CandidateKind.Company) ? string.Empty : personAbove;
            pieces.AddRange(linePieces);
            pendingLabel = string.Empty;
        }

        return RemoveDuplicates(pieces);
    }

    /// <summary>
    /// Recognizes people, communes, countries and companies, keeping only what the label allows: after
    /// "Prénom :", "Maurice" is a first name, not the country.
    /// </summary>
    /// <param name="span">The text to recognize.</param>
    /// <param name="label">The label of the text.</param>
    /// <param name="data">The official lists.</param>
    /// <returns>The pieces recognized that fit the label.</returns>
    private static IEnumerable<TextPiece> RecognizeFitting(string span, string label, ReferenceData data)
    {
        return NameRecognizer.RecognizeSpan(span, label, data).Where(piece => FitsLabel(piece.Kind, label));
    }

    private static bool FitsLabel(CandidateKind kind, string label)
    {
        var expected = LabelConcepts.ExpectedKinds(LabelConcepts.From(label));
        return expected.Count == 0
            || expected.Contains(kind)
            || (PersonKinds.Contains(kind) && expected.Overlaps(PersonKinds));
    }

    /// <summary>
    /// Cuts a line holding several "label: value" pairs side by side into one line per pair:
    /// « Salarié : Julien Marchand - Emploi : chauffeur livreur » gives the name alone to « Salarié ».
    /// </summary>
    /// <param name="line">The line to cut.</param>
    /// <returns>The pairs of the line, or the line itself.</returns>
    private static IEnumerable<string> SplitPairs(string line)
    {
        if (!LabelValueRegex().IsMatch(line))
        {
            return new[] { line };
        }

        var parts = new List<string>();
        var start = 0;
        foreach (Match next in NextPairRegex().Matches(line))
        {
            parts.Add(line[start..next.Index].Trim());
            start = next.Index + next.Length;
        }

        parts.Add(line[start..].Trim());
        return parts.Count > 1 && parts.TrueForAll(part => part.Length > 0) ? parts : new[] { line };
    }

    /// <summary>
    /// Removes the number or the bullet of a list before a pair « label : value »: « 7. Nom de la Page : … ».
    /// </summary>
    /// <param name="line">The line read.</param>
    /// <returns>The line without its list marker when a label follows it; otherwise the line.</returns>
    private static string WithoutListMarker(string line)
    {
        var marker = ListMarkerRegex().Match(line);
        return marker.Success ? line[marker.Length..] : line;
    }

    /// <summary>
    /// Finds the label of a line whose value is only an instruction to copy it, such as « Bio : copie-colle ».
    /// </summary>
    /// <param name="line">The line read.</param>
    /// <returns>The label, or <see langword="null"/> when the line holds a value.</returns>
    private static string? CopyInstructionLabel(string line)
    {
        var pair = LabelValueRegex().Match(line);
        return pair.Success && CopyInstructionRegex().IsMatch(pair.Groups["value"].Value.Trim())
            ? CleanLabel(pair.Groups["label"].Value)
            : null;
    }

    private static bool IsLabelOnly(string line)
    {
        return line.Length <= MaxLabelLength + 1 && line.EndsWith(':') && char.IsLetter(line[0]);
    }

    private static List<TextPiece> SegmentLine(string line, string contextLabel, ReferenceData data)
    {
        var pieces = new List<TextPiece>();
        try
        {
            // « Locataire : Mme Sophie Garnier, sophie@…, 06 … »: the role before the colon labels every value of the
            // line, and the person right after it is recognized as on a line holding nothing else
            if (RoleOf(line) is { } role)
            {
                pieces.AddRange(SegmentLine(role.Values, role.Label, data).Select(piece => piece with { Label = WithRole(role.Label, piece.Label) }));

                // The person or the company named first, before its address: « M. Julien Masson, 22 avenue de Laon… »
                var first = role.Values.Split(',')[0].Trim();
                var named = RecognizeFitting(first, role.Label, data).ToList();
                pieces.AddRange(named);

                // A name that no list knows, before its address: « Transporteur : Transports Vallée de la Vesle, 14 route… »
                if (named.Count == 0 && first.Length > 0 && first.Length < role.Values.Trim().Length
                    && !first.Any(char.IsDigit) && !StreetRegex().IsMatch(first))
                {
                    pieces.Add(Piece(first, CandidateKind.Text, role.Label));
                }

                // Its postal address, from the street to the postal code and the commune: « 22 avenue de Laon, 51100 Reims »
                if (AddressIn(role.Values) is { } address)
                {
                    pieces.Add(Piece(address, CandidateKind.Text, $"{role.Label} adresse"));
                }

                if (line.Length <= MaxPieceLength)
                {
                    pieces.Add(Piece(line, CandidateKind.Text, contextLabel));
                }

                return pieces;
            }

            var values = FindValues(line);
            if (values.Count > 0)
            {
                var previousEnd = 0;
                foreach (var (start, value, kind) in values)
                {
                    // A person or a company before a value, as in "Antoine Barthélémy <antoine@example.com>"
                    var before = line[previousEnd..start];
                    pieces.AddRange(RecognizeFitting(before, contextLabel, data));

                    var label = CleanLabel(before);

                    // « Atelier Vitrail Champagne SAS, ICS FR44ZZZ123456 » : the acronym just before the value names it alone
                    if (AcronymLabelRegex().Match(label) is { Success: true } acronym)
                    {
                        label = acronym.Groups["acronym"].Value;
                    }

                    // « Arrêt du 18/11/2026 au 29/11/2026 » : the first date is the start of the period, the second its end
                    if (kind == CandidateKind.Date && previousEnd > 0 && IsPeriodEnd(label)
                        && pieces.FindLastIndex(piece => piece.Kind != CandidateKind.Text) is var startIndex and >= 0
                        && pieces[startIndex].Kind == CandidateKind.Date && PeriodSubject(pieces[startIndex].Label) is { } subject)
                    {
                        pieces[startIndex] = pieces[startIndex] with { Label = $"Début {subject}".TrimEnd() };
                        label = $"Fin {subject}".TrimEnd();
                    }

                    // « Prise de poste : 23/11/2026 à 08:30 » : a time or a date after another value of the line, with
                    // only a small word between them, belongs to the same label
                    if (previousEnd > 0 && label.Length > 0 && (kind == CandidateKind.Time || kind == CandidateKind.Date)
                        && LinkingWords.Contains(label.ToLowerInvariant()) && pieces.LastOrDefault(piece => piece.Kind != CandidateKind.Text) is { } previous)
                    {
                        label = previous.Label;
                    }

                    // « Montant versé le 05/11/2026 : 500,00 € », « montant principal (facture F-1 du 12/08/2026) : 389,00 € »:
                    // the value after the colon is labelled by the words before it, without the values they hold
                    if (previousEnd > 0 && label.Length == 0 && before.Contains(':', StringComparison.Ordinal))
                    {
                        label = WordsBeforeColon(line[..(previousEnd + before.IndexOf(':', StringComparison.Ordinal))]);
                    }

                    var pieceValue = kind switch
                    {
                        CandidateKind.Number => value.Replace(" ", string.Empty, StringComparison.Ordinal),
                        CandidateKind.Reference when CarPlateRegex().IsMatch(value) => CarPlate(value),
                        CandidateKind.Reference when SpacedVatRegex().IsMatch(value) => value.Replace(" ", string.Empty, StringComparison.Ordinal),
                        _ => value,
                    };
                    pieces.Add(Piece(pieceValue, kind, label.Length > 0 || previousEnd > 0 ? label : contextLabel) with
                    {
                        BornPerson = kind == CandidateKind.Date ? BornPersonIn(before, data) : string.Empty,
                    });

                    // « né le 19/11/1992 à Châlons-en-Champagne » : the commune after a date of birth is the place of birth
                    if (kind == CandidateKind.Date && BirthPlaceIn(before, line[(start + value.Length)..], data) is { } birthPlace)
                    {
                        pieces.Add(Piece(birthPlace, CandidateKind.City, BirthPlaceLabel));
                    }

                    // The key of a social security number is often asked in a box of its own
                    if (kind == CandidateKind.Number && pieceValue.Length == SocialSecurityLength && SensitiveFormats.IsFrenchSocialSecurityNumber(pieceValue))
                    {
                        pieces.Add(Piece(pieceValue[SocialSecurityBodyLength..], CandidateKind.Text, SocialSecurityKeyLabel));
                    }

                    previousEnd = start + value.Length;

                    if (kind == CandidateKind.Number && ValueValidator.IsFrenchPostalCode(value)
                        && NameRecognizer.CommuneNextToPostalCode(before, value, line[previousEnd..], data) is { } commune
                        && (FitsLabel(CandidateKind.City, contextLabel) || LabelConcepts.From(contextLabel).Contains(LabelConcepts.Address)))
                    {
                        pieces.Add(Piece(commune, CandidateKind.City, contextLabel));
                    }
                }

                // The whole line stays available, for example a postal code with its city
                if (line.Length <= MaxPieceLength && !string.Equals(line, values[0].Value, StringComparison.Ordinal))
                {
                    pieces.Add(Piece(line, CandidateKind.Text, contextLabel));
                }

                return pieces;
            }

            var pair = LabelValueRegex().Match(line);
            if (pair.Success)
            {
                var value = pair.Groups["value"].Value.Trim();
                var label = CleanLabel(pair.Groups["label"].Value);
                pieces.AddRange(RecognizeFitting(value, label, data));
                pieces.Add(Piece(value, CandidateKind.Text, label));
                return pieces;
            }

            pieces.AddRange(RecognizeFitting(line, contextLabel, data));
        }
        catch (RegexMatchTimeoutException)
        {
            // Pathological text: the line is kept as is
            pieces.Clear();
        }

        if (line.Length <= MaxPieceLength)
        {
            pieces.Add(Piece(line, CandidateKind.Text, contextLabel));
        }

        return pieces;
    }

    /// <summary>
    /// Finds the recognized values of a line, ordered by position.
    /// </summary>
    /// <param name="line">The line to analyze.</param>
    /// <returns>The start, text and kind of each value.</returns>
    private static List<(int Start, string Value, CandidateKind Kind)> FindValues(string line)
    {
        var values = new List<(int Start, string Value, CandidateKind Kind)>();
        foreach (var (pattern, kind) in Recognizers)
        {
            foreach (Match match in pattern().Matches(line))
            {
                var value = kind == CandidateKind.Url ? match.Value.TrimEnd(UrlTrimmedEndChars) : match.Value;
                if (kind == CandidateKind.Reference && value.Length < MinReferenceLength)
                {
                    continue;
                }

                // Safety net: a value with the right shape but an impossible content (wrong IBAN key, 31/02...)
                // is not taken for that kind, its text stays available to the next recognizers
                if (!ValueValidator.IsValid(kind, value))
                {
                    continue;
                }

                // « FR94 844 710 236 » is one VAT number only when its key is right; otherwise its SIREN stays a number
                if (kind == CandidateKind.Reference && value.Contains(' ', StringComparison.Ordinal)
                    && SpacedVatRegex().IsMatch(value) && !ValueValidator.IsFrenchVatNumber(value))
                {
                    continue;
                }

                // A number written by groups, as « 812 345 676 », is only a number when it is a real SIREN or SIRET,
                // or a social security number with its key
                if (kind == CandidateKind.Number && value.Contains(' ', StringComparison.Ordinal)
                    && !ValueValidator.IsSirenOrSiret(value) && !SensitiveFormats.IsFrenchSocialSecurityNumber(value))
                {
                    continue;
                }

                var end = match.Index + value.Length;
                var isFree = values.TrueForAll(taken => end <= taken.Start || match.Index >= taken.Start + taken.Value.Length);
                if (isFree)
                {
                    values.Add((match.Index, value, kind));
                }
            }
        }

        values.Sort((first, second) => first.Start.CompareTo(second.Start));
        return values;
    }

    // A label of words only, before a colon, followed by several values: « Débiteur : M. Julien Masson, 22 avenue… »
    private static (string Label, string Values)? RoleOf(string line)
    {
        var pair = LabelValueRegex().Match(line);
        if (!pair.Success)
        {
            return null;
        }

        var label = CleanLabel(pair.Groups["label"].Value);
        var rest = pair.Groups["value"].Value.Trim();
        var isRole = label.Length > 0 && !label.Any(char.IsDigit) && !rest.StartsWith('/')
            && FindValues(rest) is { Count: > 0 } values
            && rest[..values[0].Start].Any(char.IsLetter);
        return isRole ? (label, rest) : null;
    }

    private static string? AddressIn(string values)
    {
        var parts = values.Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
        var street = Array.FindIndex(parts, part => StreetRegex().IsMatch(part));
        if (street < 0)
        {
            return null;
        }

        var end = Array.FindIndex(parts, street, part => PostalCodeAndCommuneRegex().IsMatch(part));
        var address = string.Join(", ", parts[street..(end < 0 ? street + 1 : end + 1)]);

        // « … 23 avenue Foch, 08000 Charleville-Mézières. » : the full stop ends the sentence, not the commune
        return end >= 0 && address.EndsWith('.') ? address[..^1] : address;
    }

    private static string BornPersonIn(string before, ReferenceData data)
    {
        var born = BornPersonRegex().Match(before);
        return born.Success
            ? NameRecognizer.RecognizeSpan(born.Groups["person"].Value, string.Empty, data).FirstOrDefault(piece => piece.Kind == CandidateKind.FullName)?.Value ?? string.Empty
            : string.Empty;
    }

    private static string? BirthPlaceIn(string before, string after, ReferenceData data)
    {
        if (!BornRegex().IsMatch(before) || BirthPlaceRegex().Match(after) is not { Success: true } place)
        {
            return null;
        }

        // The longest run of words that is a commune: « à Reims et domicilié… » gives « Reims »
        var words = place.Groups["place"].Value.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        for (var count = words.Length; count > 0; count--)
        {
            var name = string.Join(' ', words.Take(count));
            if (data.IsCommune(name))
            {
                return name;
            }
        }

        return null;
    }

    private static string WithRole(string role, string label)
    {
        return label.Length == 0 || label.Contains(role, StringComparison.Ordinal) ? (label.Length == 0 ? role : label) : $"{role} : {label}";
    }

    // « au », « jusqu'au » : the word before the last date of a period
    private static bool IsPeriodEnd(string label)
    {
        return label.ToLowerInvariant().Replace('’', '\'') is "au" or "jusqu'au" or "jusqu au";
    }

    // « Arrêt du » before the first date of a period gives « Arrêt », what the period is about; « du » alone gives nothing
    private static string? PeriodSubject(string label)
    {
        var words = label.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        return words.Length > 0 && string.Equals(words[^1], "du", StringComparison.OrdinalIgnoreCase)
            ? string.Join(' ', words[..^1])
            : null;
    }

    // The words that name a value, in the text before its colon: the values written inside it (a date, a
    // reference, a parenthesis) and the small words left at its end are not part of the name
    private static string WordsBeforeColon(string text)
    {
        var parenthesis = text.IndexOf('(', StringComparison.Ordinal);
        var words = (parenthesis >= 0 ? text[..parenthesis] : text)
            .Split(' ', StringSplitOptions.RemoveEmptyEntries)
            .TakeWhile(word => !word.Any(char.IsAsciiDigit))
            .ToList();
        while (words.Count > 0 && LinkingWords.Contains(words[^1].ToLowerInvariant()))
        {
            words.RemoveAt(words.Count - 1);
        }

        return CleanLabel(string.Join(' ', words));
    }

    /// <summary>
    /// Removes the punctuation around a label and keeps its last words when it is too long.
    /// </summary>
    /// <param name="text">The text before a value.</param>
    /// <returns>The label, or an empty string if the text holds no letter.</returns>
    private static string CleanLabel(string text)
    {
        var label = text.Trim(LabelTrimmedChars);
        if (!label.Any(char.IsLetter))
        {
            return string.Empty;
        }

        if (label.Length <= MaxLabelLength)
        {
            return label;
        }

        var start = label.IndexOf(' ', label.Length - MaxLabelLength);
        return start < 0 ? label[^MaxLabelLength..] : label[(start + 1)..];
    }

    // A plate is written as the registration certificate shows it: « AB-123-CD »
    private static string CarPlate(string value)
    {
        var compact = value.Replace(" ", string.Empty, StringComparison.Ordinal).Replace("-", string.Empty, StringComparison.Ordinal);
        return $"{compact[..2]}-{compact[2..5]}-{compact[5..]}";
    }

    private static TextPiece Piece(string value, CandidateKind kind, string label)
    {
        return new TextPiece { Value = value, Kind = kind, Label = label };
    }

    /// <summary>
    /// Keeps the first occurrence of each value, completed by the first label found for it.
    /// </summary>
    /// <param name="pieces">The pieces in order of appearance.</param>
    /// <returns>The pieces without duplicates.</returns>
    private static List<TextPiece> RemoveDuplicates(List<TextPiece> pieces)
    {
        var unique = new List<TextPiece>(pieces.Count);
        var positions = new Dictionary<string, int>(StringComparer.Ordinal);
        foreach (var piece in pieces)
        {
            if (!positions.TryGetValue(piece.Value, out var position))
            {
                positions[piece.Value] = unique.Count;
                unique.Add(piece);
            }
            else if (piece.Kind == CandidateKind.City && (piece.Label == BirthPlaceLabel) != (unique[position].Label == BirthPlaceLabel))
            {
                // Born and living in the same commune: the place of birth and the commune of the address are two pieces
                if (!unique.Exists(kept => kept.Value == piece.Value && kept.Label == piece.Label))
                {
                    unique.Add(piece);
                }
            }
            else if (piece.Kind != CandidateKind.Text && piece.Label.Length > 0 && unique[position].Label.Length > 0
                && !string.Equals(unique[position].Label, piece.Label, StringComparison.Ordinal)
                && !unique.Exists(kept => kept.Value == piece.Value && kept.Label == piece.Label))
            {
                // The same value under another label is another piece of information: « Loyer : 720,00 € » and
                // « Dépôt de garantie : 720,00 € »
                unique.Add(piece);
            }
            else if (unique[position].Label.Length == 0 && piece.Label.Length > 0)
            {
                unique[position] = unique[position] with { Label = piece.Label };
            }
        }

        return unique;
    }

    // The number of a collective agreement, always 4 digits: « IDCC 1486 », « IDCC : 1486 »
    [GeneratedRegex(@"(?<=\bIDCC\s?(?:n°\s?|:\s?)?)\d{4}(?!\d)", RegexOptions.CultureInvariant, RegexTimeoutMilliseconds)]
    private static partial Regex CollectiveAgreementRegex();

    [GeneratedRegex(@",\s*(?<acronym>[A-Z]{3,6})$", RegexOptions.CultureInvariant, RegexTimeoutMilliseconds)]
    private static partial Regex AcronymLabelRegex();

    [GeneratedRegex(@"\b[Nn]ée?\s+le\s*$", RegexOptions.CultureInvariant, RegexTimeoutMilliseconds)]
    private static partial Regex BornRegex();

    [GeneratedRegex(@"^Née?\s+le\s", RegexOptions.CultureInvariant, RegexTimeoutMilliseconds)]
    private static partial Regex BornLineRegex();

    [GeneratedRegex(@"(?<![\p{L}'’\-]|\p{Lu}[\p{L}'’\-]*\s)(?<person>(?:\p{Lu}[\p{L}'’\-]+\s){1,3}\p{Lu}[\p{L}'’\-]+)\s*[,(]?\s*née?\s+le\s*$", RegexOptions.CultureInvariant, RegexTimeoutMilliseconds)]
    private static partial Regex BornPersonRegex();

    [GeneratedRegex(@"^(?:Adresse|Domicile|Demeurant)(?:\s+postale)?\s*:", RegexOptions.CultureInvariant | RegexOptions.IgnoreCase, 1000)]
    private static partial Regex PlainAddressLineRegex();

    [GeneratedRegex(@"^\s+à\s+(?<place>\p{Lu}[\p{L}'’\- ]{1,60})", RegexOptions.CultureInvariant, RegexTimeoutMilliseconds)]
    private static partial Regex BirthPlaceRegex();

    [GeneratedRegex(@"[A-Za-z0-9._%+\-]+@[A-Za-z0-9.\-]+\.[A-Za-z]{2,}", RegexOptions.CultureInvariant, RegexTimeoutMilliseconds)]
    private static partial Regex EmailRegex();

    [GeneratedRegex(@"\b(?:https?://|www\.)[^\s<>""]+", RegexOptions.CultureInvariant | RegexOptions.IgnoreCase, RegexTimeoutMilliseconds)]
    private static partial Regex UrlRegex();

    // A French VAT number written by groups, as on many letterheads: « FR94 844 710 236 », « FR 94 844710236 »
    [GeneratedRegex(@"\bFR ?\d{2} ?\d{3} ?\d{3} ?\d{3}(?![\d,.])", RegexOptions.CultureInvariant, RegexTimeoutMilliseconds)]
    private static partial Regex SpacedVatRegex();

    [GeneratedRegex(@"\b[A-Z]{2}\d{2}(?: ?[A-Z0-9]{4}){2,7}(?: ?[A-Z0-9]{1,3})?\b", RegexOptions.CultureInvariant, RegexTimeoutMilliseconds)]
    private static partial Regex IbanRegex();

    [GeneratedRegex(@"(?<![\d+])(?:\+\d{2,3}[ .\-]?(?:\(0\)[ .\-]?)?[1-9]|0[1-9])(?:[ .\-]?\d{2}){4}(?!\d)", RegexOptions.CultureInvariant, RegexTimeoutMilliseconds)]
    private static partial Regex PhoneRegex();

    [GeneratedRegex(@"(?<!\d)(?:\d{4}-\d{2}-\d{2}|\d{1,2}[/.\-]\d{1,2}[/.\-](?:\d{4}|\d{2}))(?!\d)", RegexOptions.CultureInvariant, RegexTimeoutMilliseconds)]
    private static partial Regex DateRegex();

    // A time of day: « 08:30 », « 8h30 », « 14 h 30 », « 14h »; never « 151,67 heures » nor « 24h »
    [GeneratedRegex(@"(?<![\d:,.\p{L}])(?:[01]?\d|2[0-3])(?::[0-5]\d|\s?[hH](?:\s?[0-5]\d)?)(?![\d:\p{L}])", RegexOptions.CultureInvariant, RegexTimeoutMilliseconds)]
    private static partial Regex TimeRegex();

    [GeneratedRegex(@"(?:[€$£] ?\d{1,3}(?:[   .,]\d{3})*(?:[.,]\d{1,2})?|\d{1,3}(?:[   .]\d{3})*(?:[.,]\d{1,2})? ?(?:€|EUR|\$|USD|£))", RegexOptions.CultureInvariant, RegexTimeoutMilliseconds)]
    private static partial Regex AmountRegex();

    [GeneratedRegex(@"\b(?=[A-Z0-9\-]*\d)(?=[A-Z0-9\-]*[A-Z])[A-Z0-9]+(?:-[A-Z0-9]+)*\b", RegexOptions.CultureInvariant, RegexTimeoutMilliseconds)]
    private static partial Regex ReferenceRegex();

    [GeneratedRegex(@"(?<![\d,.])\d{3} \d{3} \d{3}(?: \d{5})?(?!\d|[,.]\d)", RegexOptions.CultureInvariant, RegexTimeoutMilliseconds)]
    private static partial Regex CompanyNumberRegex();

    // A number written after « n° » is a reference even without letters: « Facture n° 2026-0312 »
    [GeneratedRegex(@"(?<=\b[Nn](?:°|º|o\.?)\s?)\d+(?:[-/.]\d+)+(?![\d/.-])", RegexOptions.CultureInvariant, RegexTimeoutMilliseconds)]
    private static partial Regex NumberedReferenceRegex();

    // « 128 450 km » is one measure: the thousands are taken whole, never only the last group of digits
    [GeneratedRegex(@"(?<![\d,.])(?<!\d[   ])(?:\d{1,3}(?:[   ]\d{3})+|\d+)(?:[.,]\d+)?\s?(?:m²|m2|m³|m3|km|kg|cm|mm|ha)(?![\p{L}\d])", RegexOptions.CultureInvariant, RegexTimeoutMilliseconds)]
    private static partial Regex MeasureRegex();

    [GeneratedRegex(@"^\d{1,4}(?:\s?(?:bis|ter))?,?\s+(?:rue|avenue|av\.|boulevard|bd|place|all[ée]e|chemin|impasse|quai|route|cours|square|r[ée]sidence|lotissement|cit[ée]|voie|passage)\b", RegexOptions.CultureInvariant | RegexOptions.IgnoreCase, RegexTimeoutMilliseconds)]
    private static partial Regex StreetRegex();

    [GeneratedRegex(@"^\d{5}\s+\p{L}", RegexOptions.CultureInvariant, RegexTimeoutMilliseconds)]
    private static partial Regex PostalCodeAndCommuneRegex();

    [GeneratedRegex(@"(?<![\dA-Z])[1-478] ?\d{2} ?\d{2} ?(?:\d{2}|2[AB]) ?\d{3} ?\d{3} ?\d{2}(?![\dA-Z])", RegexOptions.CultureInvariant, RegexTimeoutMilliseconds)]
    private static partial Regex SocialSecurityRegex();

    // The plates of the French registration system since 2009: two letters, three digits, two letters (I, O and U unused)
    [GeneratedRegex(@"\b[A-HJ-NP-TV-Z]{2}[ -]?\d{3}[ -]?[A-HJ-NP-TV-Z]{2}\b", RegexOptions.CultureInvariant, RegexTimeoutMilliseconds)]
    private static partial Regex CarPlateRegex();

    [GeneratedRegex(@"(?<![\d,.])\d{5,}(?![\d,.])", RegexOptions.CultureInvariant, RegexTimeoutMilliseconds)]
    private static partial Regex NumberRegex();

    [GeneratedRegex(@"^(?<label>\p{L}[^:]{0,39}?)\s*:\s*(?<value>\S.*)$", RegexOptions.CultureInvariant, RegexTimeoutMilliseconds)]
    private static partial Regex LabelValueRegex();

    // A number or a bullet of a list, followed by a label and its colon: « 7. », « 3) », « - », « • »
    [GeneratedRegex(@"^(?:\d{1,2}[.)]|[-–•*])\s+(?=\p{L}[^:]{0,39}?\s*:)", RegexOptions.CultureInvariant, RegexTimeoutMilliseconds)]
    private static partial Regex ListMarkerRegex();

    // Words that only tell to copy the value written below them: « copie-colle », « à copier », « ci-dessous »
    [GeneratedRegex(@"^(?:(?:à\s+)?(?:copie[rz]?|colle[rz]?)(?:[\s-]*(?:et\s+)?(?:colle[rz]?|copie[rz]?))?|ci-dessous|(?:à\s+)?recopie[rz]?)(?:\s+ci-dessous)?\s*[.:]?$", RegexOptions.CultureInvariant | RegexOptions.IgnoreCase, RegexTimeoutMilliseconds)]
    private static partial Regex CopyInstructionRegex();

    // The separator before another pair of the same line: « - Emploi : », « | Tél : » (a label of words, never a link)
    [GeneratedRegex(@"\s+[-–—|]\s+(?=\p{L}[\p{L}'’ .]{0,39}?\s*:\s*[^\s/])", RegexOptions.CultureInvariant, RegexTimeoutMilliseconds)]
    private static partial Regex NextPairRegex();
}
