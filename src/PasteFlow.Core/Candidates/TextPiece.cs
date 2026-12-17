namespace PasteFlow.Core.Candidates;

/// <summary>
/// A unit of meaning found in a text: a value, its kind and the label that introduces it.
/// </summary>
public sealed record TextPiece
{
    /// <summary>
    /// Gets the value, for example "CMD-48213".
    /// </summary>
    public required string Value { get; init; }

    /// <summary>
    /// Gets the kind of value recognized.
    /// </summary>
    public required CandidateKind Kind { get; init; }

    /// <summary>
    /// Gets the label that introduces the value, for example "Commande n°", or an empty string if there is none.
    /// </summary>
    public required string Label { get; init; }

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
}
