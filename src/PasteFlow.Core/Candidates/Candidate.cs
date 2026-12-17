namespace PasteFlow.Core.Candidates;

/// <summary>
/// A value that could be pasted into a field, with what it is and where it comes from.
/// </summary>
public sealed record Candidate
{
    /// <summary>
    /// Gets the value that could be pasted.
    /// </summary>
    public required string Value { get; init; }

    /// <summary>
    /// Gets the kind of value recognized.
    /// </summary>
    public CandidateKind Kind { get; init; } = CandidateKind.Text;

    /// <summary>
    /// Gets the label that introduces the value where it was found, or an empty string if there is none.
    /// </summary>
    public string Label { get; init; } = string.Empty;

    /// <summary>
    /// Gets a short name of where the value was found, for example the title of a window.
    /// </summary>
    public required string SourceName { get; init; }

    /// <summary>
    /// Gets the closeness of the source to the user: 0 for the closest one, higher values for older or farther sources.
    /// </summary>
    public required int SourceRank { get; init; }

    /// <summary>
    /// Gets a value indicating whether the value comes from the history of fills rather than from the screen:
    /// such values only fill the fields the screen says nothing about.
    /// </summary>
    public bool IsFromHistory { get; init; }

    /// <summary>
    /// Gets a value indicating whether the value comes from the profile of the user rather than from the screen:
    /// it fills the fields that talk about the user, never the ones that talk about someone else.
    /// </summary>
    public bool IsFromProfile { get; init; }

    /// <summary>
    /// Gets a value indicating whether the value is sensitive, such as an IBAN: it is only shown or written once the
    /// user proved it is them with Windows Hello.
    /// </summary>
    public bool IsSensitive { get; init; }

    /// <summary>
    /// Gets, for a value of the profile, the sites where the user wrote it, such as "univ-reims.fr=3 github.com=1";
    /// empty for other values.
    /// </summary>
    public string ProfileSites { get; init; } = string.Empty;

    /// <summary>
    /// Gets, for a value of the profile, the number of times the user wrote it; 0 for other values.
    /// </summary>
    public int ProfileUseCount { get; init; }

    /// <summary>
    /// Gets a value indicating whether the value was typed in a field of another form: a whole value someone
    /// entered, which may contain words such as "votre" or "exemple" without being an example text.
    /// </summary>
    public bool IsTypedInField { get; init; }

    /// <summary>
    /// Gets the line of the person or company the value belongs to where it was found, such as "Léa Martin,
    /// responsable communication" for the email written under it, or an empty string if none is known.
    /// </summary>
    public string Context { get; init; } = string.Empty;

    /// <summary>
    /// Gets the person a date of birth is written for, such as "Thomas Lambert" in "Thomas Lambert (né le 02/06/1990)",
    /// or an empty string.
    /// </summary>
    public string BornPerson { get; init; } = string.Empty;

    /// <summary>
    /// Gets the person whose address the value is part of, written on the line just above « Adresse : … », such as
    /// "Philippe Gaillard", or an empty string.
    /// </summary>
    public string AddressPerson { get; init; } = string.Empty;

    /// <summary>
    /// Gets a value indicating whether the value was read from the image of a window (OCR): a character may be misread,
    /// so such a value is only proposed, never written without the user.
    /// </summary>
    public bool IsReadFromImage { get; init; }

    /// <summary>
    /// Gets a value indicating whether the value is the address behind a link or the address of a page open behind,
    /// which the user does not see as such: it only goes where a link is expected, and its label is the text of the
    /// link or the title of the page.
    /// </summary>
    public bool IsLinkAddress { get; init; }
}
