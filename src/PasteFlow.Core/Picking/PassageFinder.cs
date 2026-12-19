using System.Text;
using System.Text.RegularExpressions;
using PasteFlow.Core.Candidates;
using PasteFlow.Core.Reference;
using PasteFlow.Core.Screen;

namespace PasteFlow.Core.Picking;

/// <summary>
/// Finds, in the text of the windows read, the passages the user is typing a few letters of, cut where it makes sense.
/// </summary>
/// <remarks>
/// <para>Typing "agenda d'hu" finds "agenda d'Hugo": the passage starts where the typed letters start a word and
/// ends at the end of the last word. It never cuts a value in two (an email, a phone number, a date…) and keeps a
/// number with its unit ("sous 48 h"). It can then be widened to the sentence or the line, or adjusted word by word.</para>
/// <para>Case, accents and the kind of apostrophe are ignored: "lea" finds "Léa".</para>
/// </remarks>
public sealed partial class PassageFinder
{
    /// <summary>
    /// The number of passages offered at once.
    /// </summary>
    public const int MaxResults = 5;

    private const int MaxBlocks = 5000;
    private const int MinTolerantLength = 4;
    private const int MaxShortLineLength = 40;
    private const int MaxShortLineWords = 4;
    private const int RegexTimeoutMilliseconds = 1000;

    private static readonly char[] LineBreaks = { '\r', '\n' };
    private static readonly char[] PathTrimmedEndChars = { '.', ',', ';', ':' };

    private readonly List<Block> _blocks;
    private readonly List<PageElement> _elements;
    private List<(int First, int Last)>? _elementLines;

    /// <summary>
    /// Initializes a new instance of the <see cref="PassageFinder"/> class.
    /// </summary>
    /// <param name="windows">The windows read, with their text and filled fields.</param>
    /// <param name="values">The values recognized in them, never cut in two.</param>
    public PassageFinder(IReadOnlyList<WindowText> windows, IReadOnlyList<Candidate> values)
    {
        ArgumentNullException.ThrowIfNull(windows);
        ArgumentNullException.ThrowIfNull(values);

        var recognized = values
            .Where(value => value.Kind != CandidateKind.Text && value.Value.Length > 1)
            .Select(value => value.Value)
            .Distinct(StringComparer.Ordinal)
            .ToList();
        _blocks = windows
            .OrderBy(window => window.Rank)
            .SelectMany(window => Lines(window.Text).Concat(window.Fields.SelectMany(field => Lines(field.Value)))
                .Select(line => new Block(line, Fold(line), window.Title, window.Rank, ValueSpans(line, recognized).Concat(FilePathSpans(line)).ToList())))
            .Take(MaxBlocks)
            .ToList();
        _elements = windows
            .SelectMany(window => window.Elements.Select(element => new PageElement(window.Title, window.Rank, Collapse(Fold(element)))))
            .ToList();
    }

    /// <summary>
    /// Gets a finder that finds nothing.
    /// </summary>
    public static PassageFinder Empty { get; } = new(Array.Empty<WindowText>(), Array.Empty<Candidate>());

    /// <summary>
    /// Gets the paths of files and folders written in the windows read, closest windows first, each one whole.
    /// </summary>
    /// <remarks>
    /// A path such as « Documents\projet\project.godot » is one value, like an email: it is offered whole, never cut
    /// at its separators.
    /// </remarks>
    public IReadOnlyList<Passage> FilePaths => _blocks
        .SelectMany(block => FilePathSpans(block.Text).Select(span => new Passage
        {
            Text = block.Text[span.Start..span.End],
            SourceName = block.SourceName,
            SourceRank = block.SourceRank,
            Block = block.Text,
            Start = span.Start,
            End = span.End,
        }))
        .DistinctBy(passage => passage.Text, StringComparer.OrdinalIgnoreCase)
        .Take(MaxResults)
        .ToList();

    /// <summary>
    /// Adds the next word at the end of a passage.
    /// </summary>
    /// <param name="passage">The passage.</param>
    /// <returns>The longer passage, or the same one at the end of its line.</returns>
    public static Passage ExtendEnd(Passage passage)
    {
        ArgumentNullException.ThrowIfNull(passage);

        var text = passage.Block;
        var end = passage.End;
        while (end < text.Length && char.IsWhiteSpace(text[end]))
        {
            end++;
        }

        while (end < text.Length && !char.IsWhiteSpace(text[end]))
        {
            end++;
        }

        return passage.WithBounds(passage.Start, end);
    }

    /// <summary>
    /// Removes the last word of a passage, keeping at least one word.
    /// </summary>
    /// <param name="passage">The passage.</param>
    /// <returns>The shorter passage, or the same one when it has one word left.</returns>
    public static Passage ShrinkEnd(Passage passage)
    {
        ArgumentNullException.ThrowIfNull(passage);

        var text = passage.Block;
        var end = passage.End;
        while (end > passage.Start && char.IsWhiteSpace(text[end - 1]))
        {
            end--;
        }

        while (end > passage.Start && !char.IsWhiteSpace(text[end - 1]))
        {
            end--;
        }

        while (end > passage.Start && char.IsWhiteSpace(text[end - 1]))
        {
            end--;
        }

        return end > passage.Start ? passage.WithBounds(passage.Start, end) : passage;
    }

    /// <summary>
    /// Adds the previous word at the start of a passage.
    /// </summary>
    /// <param name="passage">The passage.</param>
    /// <returns>The longer passage, or the same one at the start of its line.</returns>
    public static Passage ExtendStart(Passage passage)
    {
        ArgumentNullException.ThrowIfNull(passage);

        var text = passage.Block;
        var start = passage.Start;
        while (start > 0 && char.IsWhiteSpace(text[start - 1]))
        {
            start--;
        }

        while (start > 0 && !char.IsWhiteSpace(text[start - 1]))
        {
            start--;
        }

        return passage.WithBounds(start, passage.End);
    }

    /// <summary>
    /// Removes the first word of a passage, keeping at least one word.
    /// </summary>
    /// <param name="passage">The passage.</param>
    /// <returns>The shorter passage, or the same one when it has one word left.</returns>
    public static Passage ShrinkStart(Passage passage)
    {
        ArgumentNullException.ThrowIfNull(passage);

        var text = passage.Block;
        var start = passage.Start;
        while (start < passage.End && !char.IsWhiteSpace(text[start]))
        {
            start++;
        }

        while (start < passage.End && char.IsWhiteSpace(text[start]))
        {
            start++;
        }

        return start < passage.End ? passage.WithBounds(start, passage.End) : passage;
    }

    /// <summary>
    /// Finds the passages that contain the typed letters at the start of a word, closest windows first.
    /// </summary>
    /// <param name="query">The letters typed, such as "agenda d'hu".</param>
    /// <param name="cut">How much text around the letters to take.</param>
    /// <returns>Up to <see cref="MaxResults"/> distinct passages.</returns>
    public IReadOnlyList<Passage> Find(string query, PassageCut cut)
    {
        ArgumentNullException.ThrowIfNull(query);

        var folded = FoldQuery(query);
        var passages = new List<Passage>();
        if (folded.Length == 0)
        {
            return passages;
        }

        for (var blockIndex = 0; blockIndex < _blocks.Count; blockIndex++)
        {
            var block = _blocks[blockIndex];
            for (var index = block.Folded.IndexOf(folded, StringComparison.Ordinal);
                index >= 0;
                index = block.Folded.IndexOf(folded, index + 1, StringComparison.Ordinal))
            {
                if (index > 0 && IsWordCharacter(block.Folded[index - 1]))
                {
                    // Typed letters in the middle of a word are not what the user means
                    continue;
                }

                if (AddMatch(passages, blockIndex, index, index + folded.Length, cut))
                {
                    return passages;
                }
            }
        }

        // Nothing typed exactly: a slip of one letter in a long word ("chantié pa") still finds "Chantier Payé", after the exact matches
        var typedWords = Words(folded);
        if (typedWords.Exists(word => word.Text.Length >= MinTolerantLength))
        {
            for (var blockIndex = 0; blockIndex < _blocks.Count; blockIndex++)
            {
                foreach (var (start, end) in TolerantMatches(Words(_blocks[blockIndex].Folded), typedWords))
                {
                    if (AddMatch(passages, blockIndex, start, end, cut))
                    {
                        return passages;
                    }
                }
            }
        }

        return passages;
    }

    /// <summary>
    /// Folds a text for comparison, one character for one: lower case, no accent, one kind of apostrophe and space.
    /// </summary>
    /// <param name="text">The text.</param>
    /// <returns>The folded text, of the same length.</returns>
    internal static string Fold(string text)
    {
        var folded = new char[text.Length];
        for (var index = 0; index < text.Length; index++)
        {
            folded[index] = FoldCharacter(text[index]);
        }

        return new string(folded);
    }

    /// <summary>
    /// Folds what the user typed, as <see cref="Fold"/> does, with single spaces between the words.
    /// </summary>
    /// <param name="query">The words typed.</param>
    /// <returns>The folded words.</returns>
    internal static string FoldQuery(string query)
    {
        return string.Join(' ', Fold(query).Split(' ', StringSplitOptions.RemoveEmptyEntries));
    }

    private static char FoldCharacter(char character)
    {
        if (character < 128)
        {
            return char.IsWhiteSpace(character) ? ' ' : char.ToLowerInvariant(character);
        }

        if (character is '’' or '‘' or 'ʼ')
        {
            return '\'';
        }

        if (char.IsWhiteSpace(character))
        {
            return ' ';
        }

        // Half of an emoji cannot be decomposed alone: it stays as it is, the text keeps its length
        if (char.IsSurrogate(character))
        {
            return character;
        }

        var decomposed = ReferenceText.NormalizeUnicode(character.ToString(), NormalizationForm.FormD);
        return char.ToLowerInvariant(decomposed[0]);
    }

    // The words of a folded text, letters and digits only, with where each one starts and ends
    private static List<Word> Words(string folded)
    {
        var words = new List<Word>();
        var index = 0;
        while (index < folded.Length)
        {
            if (!IsWordCharacter(folded[index]))
            {
                index++;
                continue;
            }

            var start = index;
            while (index < folded.Length && IsWordCharacter(folded[index]))
            {
                index++;
            }

            words.Add(new Word(folded[start..index], start, index));
        }

        return words;
    }

    // Where the typed words follow one another in a line, each one with at most one letter wrong when it is long, the last one only begun
    private static IEnumerable<(int Start, int End)> TolerantMatches(List<Word> lineWords, List<Word> typedWords)
    {
        var count = typedWords.Count;
        for (var first = 0; first + count <= lineWords.Count; first++)
        {
            var matches = true;
            for (var offset = 0; offset < count && matches; offset++)
            {
                var word = lineWords[first + offset].Text;
                var typed = typedWords[offset].Text;
                matches = offset == count - 1 ? IsBegunAlmost(word, typed) : IsAlmost(word, typed);
            }

            if (matches)
            {
                yield return (lineWords[first].Start, lineWords[first + count - 1].End);
            }
        }
    }

    private static bool IsAlmost(string word, string typed)
    {
        return string.Equals(word, typed, StringComparison.Ordinal)
            || (typed.Length >= MinTolerantLength && Math.Abs(word.Length - typed.Length) <= 1 && Distance(word, typed) <= 1);
    }

    private static bool IsBegunAlmost(string word, string typed)
    {
        if (word.StartsWith(typed, StringComparison.Ordinal))
        {
            return true;
        }

        if (typed.Length < MinTolerantLength)
        {
            return false;
        }

        for (var length = typed.Length - 1; length <= Math.Min(typed.Length + 1, word.Length); length++)
        {
            if (Distance(word[..length], typed) <= 1)
            {
                return true;
            }
        }

        return false;
    }

    // Letters to add, remove, change or swap to go from one word to the other
    private static int Distance(string first, string second)
    {
        var distances = new int[first.Length + 1, second.Length + 1];
        for (var row = 0; row <= first.Length; row++)
        {
            distances[row, 0] = row;
        }

        for (var column = 0; column <= second.Length; column++)
        {
            distances[0, column] = column;
        }

        for (var row = 1; row <= first.Length; row++)
        {
            for (var column = 1; column <= second.Length; column++)
            {
                var cost = first[row - 1] == second[column - 1] ? 0 : 1;
                var best = Math.Min(Math.Min(distances[row - 1, column] + 1, distances[row, column - 1] + 1), distances[row - 1, column - 1] + cost);
                if (row > 1 && column > 1 && first[row - 1] == second[column - 2] && first[row - 2] == second[column - 1])
                {
                    best = Math.Min(best, distances[row - 2, column - 2] + 1);
                }

                distances[row, column] = best;
            }
        }

        return distances[first.Length, second.Length];
    }

    // A short line on its own, such as a name quoted alone or a title, which is one value rather than separate words
    private static bool IsShortLine(Block block)
    {
        return block.Text.Length <= MaxShortLineLength
            && Words(block.Folded).Count <= MaxShortLineWords
            && block.Text.IndexOf(':', StringComparison.Ordinal) < 0
            && !Enumerable.Range(0, block.Text.Length - 1).Any(position => IsSentenceEnd(block.Text, position));
    }

    private static void Add(List<Passage> passages, Passage passage)
    {
        if (passages.Count < MaxResults && passage.Text.Length > 0 && !passages.Exists(found => string.Equals(found.Text, passage.Text, StringComparison.Ordinal)))
        {
            passages.Add(passage);
        }
    }

    private static string[] Lines(string text)
    {
        return text.Split(LineBreaks, StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
    }

    private static List<(int Start, int End)> ValueSpans(string line, List<string> values)
    {
        var spans = new List<(int Start, int End)>();
        foreach (var value in values)
        {
            for (var index = line.IndexOf(value, StringComparison.OrdinalIgnoreCase);
                index >= 0;
                index = line.IndexOf(value, index + value.Length, StringComparison.OrdinalIgnoreCase))
            {
                spans.Add((index, index + value.Length));
            }
        }

        return spans;
    }

    // The paths of files and folders of a line: « C:\Users\Léa », or folders and a file with its extension, « Documents\projet\project.godot »
    private static List<(int Start, int End)> FilePathSpans(string line)
    {
        var spans = new List<(int Start, int End)>();
        try
        {
            foreach (Match match in FilePathRegex().Matches(line))
            {
                var value = match.Value.TrimEnd(PathTrimmedEndChars);
                if (value.Length > 3)
                {
                    spans.Add((match.Index, match.Index + value.Length));
                }
            }
        }
        catch (RegexMatchTimeoutException)
        {
            // Pathological text: no path in this line
        }

        return spans;
    }

    private static bool IsWordCharacter(char character)
    {
        return char.IsLetterOrDigit(character);
    }

    private static bool IsJoiner(char character)
    {
        return character is '\'' or '’' or '-';
    }

    private static bool IsListItem(string line)
    {
        return ListItemRegex().IsMatch(line);
    }

    private static Passage Cut(Block block, int matchStart, int matchEnd, PassageCut cut)
    {
        var text = block.Text;
        int start;
        int end;
        switch (cut)
        {
            case PassageCut.Line:
                start = 0;
                end = text.Length;
                break;
            case PassageCut.Sentence:
                start = SentenceStart(text, matchStart);
                end = SentenceEnd(text, matchEnd);
                break;
            default:
                (start, end) = SnapToValues(block, matchStart, WordEnd(text, matchEnd));
                end = WithUnit(text, end);
                break;
        }

        return new Passage
        {
            Text = text[start..end].Trim(),
            SourceName = block.SourceName,
            SourceRank = block.SourceRank,
            Block = text,
            Start = start,
            End = end,
        };
    }

    // Ends a passage at the end of its last word: "d'hu" becomes "d'Hugo"
    private static int WordEnd(string text, int end)
    {
        while (end < text.Length
            && (IsWordCharacter(text[end]) || (IsJoiner(text[end]) && end + 1 < text.Length && IsWordCharacter(text[end + 1]))))
        {
            end++;
        }

        return end;
    }

    // Widens a passage to every value it touches, so that an email or a phone number is never cut in two
    private static (int Start, int End) SnapToValues(Block block, int start, int end)
    {
        foreach (var (valueStart, valueEnd) in block.Values)
        {
            if (valueStart < end && valueEnd > start)
            {
                start = Math.Min(start, valueStart);
                end = Math.Max(end, valueEnd);
            }
        }

        return (start, end);
    }

    // Keeps a number with its unit: "sous 48" becomes "sous 48 h"
    private static int WithUnit(string text, int end)
    {
        if (end == 0 || end >= text.Length || !char.IsDigit(text[end - 1]))
        {
            return end;
        }

        var unit = UnitRegex().Match(text[end..]);
        return unit.Success ? end + unit.Length : end;
    }

    private static int SentenceStart(string text, int index)
    {
        for (var position = index - 1; position > 0; position--)
        {
            if (IsSentenceEnd(text, position))
            {
                return position + 1;
            }
        }

        return 0;
    }

    private static int SentenceEnd(string text, int index)
    {
        for (var position = Math.Max(index - 1, 0); position < text.Length; position++)
        {
            if (IsSentenceEnd(text, position))
            {
                return position + 1;
            }
        }

        return text.Length;
    }

    private static bool IsSentenceEnd(string text, int position)
    {
        return text[position] is '.' or '!' or '?' && (position + 1 == text.Length || char.IsWhiteSpace(text[position + 1]));
    }

    // A drive and its folders, or at least one folder and a file whose extension starts with a letter (never a date such as 12/06/2026)
    [GeneratedRegex(
        @"(?<![\w:/\\.@$%~-])(?:[A-Za-z]:[\\/](?:[\w.$~-]+[\\/]?)*|(?:~|\.{1,2}|%\w+%|\$\w+)?[\\/]?(?:[\w.$~-]+[\\/])+[\w.-]*\.[A-Za-z][A-Za-z0-9]{0,7})(?![\w\\/])",
        RegexOptions.CultureInvariant,
        RegexTimeoutMilliseconds)]
    private static partial Regex FilePathRegex();

    [GeneratedRegex(@"^(?:[-•*–·▪◦]|\d{1,3}[.)])\s+\S", RegexOptions.CultureInvariant, RegexTimeoutMilliseconds)]
    private static partial Regex ListItemRegex();

    [GeneratedRegex(
        @"^\s?(?:h|min|s|€|%|km|kg|g|cm|mm|m|ans?|jours?|mois|heures?|euros?|HT|TTC)(?![\p{L}\p{N}])",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant,
        RegexTimeoutMilliseconds)]
    private static partial Regex UnitRegex();

    // Folded text with one space between words, as the texts of a block are compared with the lines of the window (a
    // folded line break is already a space)
    private static string Collapse(string folded)
    {
        return string.Join(' ', folded.Split(' ', StringSplitOptions.RemoveEmptyEntries));
    }

    // The whole list around an item: the items next to it in the same window, as « 1. … », « 2) … », « - … » or « • … »
    private Passage? ListAround(int blockIndex)
    {
        var block = _blocks[blockIndex];
        if (!IsListItem(block.Text))
        {
            return null;
        }

        bool SameList(int index) => index >= 0 && index < _blocks.Count
            && _blocks[index].SourceRank == block.SourceRank
            && string.Equals(_blocks[index].SourceName, block.SourceName, StringComparison.Ordinal)
            && IsListItem(_blocks[index].Text);

        var first = blockIndex;
        while (SameList(first - 1))
        {
            first--;
        }

        var last = blockIndex;
        while (SameList(last + 1))
        {
            last++;
        }

        var text = string.Join('\n', _blocks.Skip(first).Take(last - first + 1).Select(item => item.Text));
        return new Passage
        {
            Text = text,
            SourceName = block.SourceName,
            SourceRank = block.SourceRank,
            Block = text,
            Start = 0,
            End = text.Length,
        };
    }

    // The block of the page holding a line, as the screen shows it: the smallest block whose texts are, in their order,
    // the lines around it. A line shown in several blocks, such as a button « Plus tard », belongs to the one it sits in.
    private Passage? ElementAround(int blockIndex)
    {
        var block = _blocks[blockIndex];
        (int First, int Last)? best = null;
        foreach (var (first, last) in ElementLines())
        {
            if (first <= blockIndex && blockIndex <= last && (best is null || last - first < best.Value.Last - best.Value.First))
            {
                best = (first, last);
            }
        }

        if (best is not { } lines)
        {
            return null;
        }

        var text = string.Join('\n', _blocks.Skip(lines.First).Take(lines.Last - lines.First + 1).Select(item => item.Text));
        return new Passage
        {
            Text = text,
            SourceName = block.SourceName,
            SourceRank = block.SourceRank,
            Block = text,
            Start = 0,
            End = text.Length,
        };
    }

    // Where each block of the pages sits among the lines of its window: the lines that, one after the other, make up
    // its texts; a block as large as its whole window is no block. Found once, when first asked.
    private List<(int First, int Last)> ElementLines()
    {
        if (_elementLines is { } known)
        {
            return known;
        }

        var found = new List<(int First, int Last)>();
        foreach (var element in _elements)
        {
            var windowLines = Enumerable.Range(0, _blocks.Count).Where(index => IsOfWindow(index, element)).ToList();
            foreach (var first in windowLines)
            {
                var joined = string.Empty;
                for (var last = first; last < _blocks.Count && IsOfWindow(last, element); last++)
                {
                    joined = joined.Length == 0 ? Collapse(_blocks[last].Folded) : $"{joined} {Collapse(_blocks[last].Folded)}";
                    if (!element.Folded.StartsWith(joined, StringComparison.Ordinal))
                    {
                        break;
                    }

                    if (joined.Length == element.Folded.Length)
                    {
                        if (last > first && last - first + 1 < windowLines.Count)
                        {
                            found.Add((first, last));
                        }

                        break;
                    }
                }
            }
        }

        _elementLines = found;
        return found;
    }

    private bool IsOfWindow(int index, PageElement element)
    {
        return _blocks[index].SourceRank == element.SourceRank
            && string.Equals(_blocks[index].SourceName, element.SourceName, StringComparison.Ordinal);
    }

    // The whole text of the window holding a line, every line in its order
    private Passage PageAround(int blockIndex)
    {
        var block = _blocks[blockIndex];
        var text = string.Join(
            '\n',
            _blocks.Where(item => item.SourceRank == block.SourceRank && string.Equals(item.SourceName, block.SourceName, StringComparison.Ordinal))
                .Select(item => item.Text));
        return new Passage
        {
            Text = text,
            SourceName = block.SourceName,
            SourceRank = block.SourceRank,
            Block = text,
            Start = 0,
            End = text.Length,
        };
    }

    // Adds the passage around a match, then the whole short line it starts when cutting at words; true once the list is full
    private bool AddMatch(List<Passage> passages, int blockIndex, int start, int end, PassageCut cut)
    {
        var block = _blocks[blockIndex];
        var passage = cut switch
        {
            PassageCut.List => ListAround(blockIndex) ?? Cut(block, start, end, PassageCut.Line),
            PassageCut.Element => ElementAround(blockIndex) ?? ListAround(blockIndex) ?? Cut(block, start, end, PassageCut.Line),
            PassageCut.Page => PageAround(blockIndex),
            _ => Cut(block, start, end, cut),
        };
        Add(passages, passage);
        if (cut == PassageCut.Words && start == 0 && IsShortLine(block))
        {
            Add(passages, Cut(block, start, end, PassageCut.Line));
        }

        return passages.Count >= MaxResults;
    }

    private sealed record Word(string Text, int Start, int End);

    private sealed record PageElement(string SourceName, int SourceRank, string Folded);

    private sealed record Block(string Text, string Folded, string SourceName, int SourceRank, List<(int Start, int End)> Values);
}
