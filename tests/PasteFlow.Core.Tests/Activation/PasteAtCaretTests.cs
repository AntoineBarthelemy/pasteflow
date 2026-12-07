using PasteFlow.Core.Activation;
using PasteFlow.Core.Candidates;
using PasteFlow.Core.Hotkeys;
using PasteFlow.Core.Picking;
using PasteFlow.Core.Screen;
using PasteFlow.Core.Tests.Fakes;
using PasteFlow.Core.Undo;

namespace PasteFlow.Core.Tests.Activation;

/// <summary>
/// The shortcut in a text written alone, such as a message: it pastes at the cursor.
/// </summary>
public sealed class PasteAtCaretTests : IDisposable
{
    private const string Contacts = """
        Voici les contacts que j'ai trouvés :
        Léa Martin, responsable communication
        lea.martin@atelier-nova.fr
        06 12 48 30 77

        Hugo Bernard, fondateur
        hugo@atelier-nova.fr

        Elle gère l'agenda d'Hugo et répond en général sous 48 h.
        """;

    private readonly FakeHotkeyListener _listener = new();
    private readonly FakeFormReader _formReader = new() { Fields = new[] { TestFields.Text("message", "Message") } };
    private readonly FakeFieldWriter _fields = new();
    private readonly FakeUserNotifier _notifier = new();
    private readonly FakeCaret _caret = new();
    private readonly FakeFieldHighlighter _highlighter = new();
    private WindowText[] _windows = { new() { Title = "Claude", Rank = 1, Text = Contacts } };

    [Fact]
    public void Press_WhenTheWordsBeforeTheCursorAskForAValueOnScreen_PastesItAtTheCursor()
    {
        _windows = new[] { new WindowText { Title = "Claude", Rank = 1, Text = "Léa Martin\n06 12 48 30 77" } };
        _caret.Caret = Caret("Tu peux l'appeler, son téléphone : ");

        Press();

        Assert.Equal(new[] { "06 12 48 30 77" }, _caret.InsertedTexts);
        Assert.Null(_caret.ShownRequest);
        Assert.Empty(_fields.WrittenValues);
        Assert.Equal("Collé : 06 12 48 30 77 (Claude)", Assert.Single(_notifier.Messages));
        Assert.Equal(("06 12 48 30 77", false), Assert.Single(_caret.CopiedTexts));
    }

    [Fact]
    public void Press_WhenAValueIsPasted_KeepsAReportOfItForTheMenu()
    {
        _windows = new[] { new WindowText { Title = "Claude", Rank = 1, Text = "Léa Martin\n06 12 48 30 77" } };
        _caret.Caret = Caret("Tu peux l'appeler, son téléphone : ");

        var text = Assert.IsType<UseReport>(Press()).Describe("0.2.29");

        Assert.StartsWith("Relevé Remplico 0.2.29, le ", text, StringComparison.Ordinal);
        Assert.Contains("Geste : coller au curseur", text, StringComparison.Ordinal);
        Assert.Contains("Résultat : collé « 06 12 48 30 77 » (lu dans Claude)", text, StringComparison.Ordinal);
        Assert.EndsWith($"Ce qui n'a pas marché : {Environment.NewLine}", text, StringComparison.Ordinal);
    }

    [Fact]
    public void Press_WhenTheListIsClosedWithoutChoice_ReportsIt()
    {
        _caret.Caret = Caret("Tiens : ");

        var use = Assert.IsType<UseReport>(Press());

        Assert.Equal("choisir dans la liste au curseur", use.Gesture);
        Assert.Equal("liste fermée sans choix", use.Outcome);
    }

    [Fact]
    public void Press_WhenNothingIsSure_OffersTheLikelyValuesClosestFirst()
    {
        _caret.Caret = Caret("Tiens : ");

        Press();

        var request = Assert.IsType<PickRequest>(_caret.ShownRequest);
        Assert.Equal(
            new[] { "lea.martin@atelier-nova.fr", "06 12 48 30 77", "hugo@atelier-nova.fr" },
            request.Suggestions.Select(candidate => candidate.Value).Where(value => value.Contains('@') || value.StartsWith("06", StringComparison.Ordinal)));
        Assert.True(request.Suggestions.Count <= PassageFinder.MaxResults);
        Assert.Empty(_caret.InsertedTexts);
    }

    [Fact]
    public void Press_WhenTheWindowShowsTheTextBeingTyped_DoesNotTakeWhatFollowsItForItsValue()
    {
        // The words typed are on screen too, followed by the button under the box: "Tiens :" then "Envoyer"
        _windows = new[]
        {
            new WindowText { Title = "Messagerie", Rank = 0, Text = "Message à Paul\nTiens :\nEnvoyer" },
            new WindowText { Title = "Claude", Rank = 1, Text = Contacts },
        };
        _caret.Caret = Caret("Tiens : ");

        Press();

        var request = Assert.IsType<PickRequest>(_caret.ShownRequest);
        Assert.DoesNotContain(request.Suggestions, candidate => candidate.Value == "Envoyer");
        Assert.Empty(_caret.InsertedTexts);
    }

    [Fact]
    public void Press_WhenTheUserChoosesAValue_PastesIt()
    {
        _caret.Caret = Caret("Tiens : ");
        _caret.Choose = request => request.Suggestions.First(candidate => candidate.Kind == CandidateKind.Phone).Value;

        Press();

        Assert.Equal(new[] { "06 12 48 30 77" }, _caret.InsertedTexts);
        Assert.Empty(_notifier.Messages);
        Assert.Equal(("06 12 48 30 77", false), Assert.Single(_caret.CopiedTexts));
    }

    [Fact]
    public void Press_TheListSearchesTheTextOfTheWindows()
    {
        _caret.Caret = Caret("Tiens : ");
        _caret.Choose = request => request.Finder.Find("agenda d'hu", PassageCut.Words)[0].Text;

        Press();

        Assert.Equal(new[] { "agenda d'Hugo" }, _caret.InsertedTexts);
        Assert.Equal(("agenda d'Hugo", false), Assert.Single(_caret.CopiedTexts));
    }

    [Fact]
    public void Press_WhenTheUserChoosesAnIbanReadOnScreen_KeepsItOutOfTheClipboardHistory()
    {
        // Directive of 10/11/2026: a sensitive value, such as an IBAN, stays out of the history Win+V, wherever it is read
        _windows = new[] { new WindowText { Title = "RIB du fournisseur", Rank = 1, Text = "Titulaire : Menuiserie Lefort SARL\nIBAN : FR76 3000 6000 0112 3456 7890 189" } };
        _caret.Caret = Caret("Le RIB de Lefort : ");
        _caret.Choose = request => request.Suggestions.First(candidate => candidate.Kind == CandidateKind.Iban).Value;

        Press();

        Assert.Equal(new[] { "FR76 3000 6000 0112 3456 7890 189" }, _caret.InsertedTexts);
        Assert.Equal(("FR76 3000 6000 0112 3456 7890 189", true), Assert.Single(_caret.CopiedTexts));
    }

    [Fact]
    public void Press_WhenTheUserCancels_PastesNothing()
    {
        _caret.Caret = Caret("Tiens : ");

        Press();

        Assert.Empty(_caret.InsertedTexts);
        Assert.Empty(_notifier.Messages);
        Assert.Empty(_caret.CopiedTexts);
    }

    [Fact]
    public void Press_WhenTheTextCannotBeWritten_SaysSo()
    {
        _caret.Caret = Caret("Tiens : ");
        _caret.Choose = _ => "agenda";
        _caret.AcceptsText = false;

        Press();

        Assert.Equal("Impossible d'écrire à cet endroit.", Assert.Single(_notifier.Messages));
        Assert.Empty(_caret.CopiedTexts);
    }

    [Fact]
    public void Press_InAFieldOfAForm_FillsTheFormInstead()
    {
        _formReader.Fields = new[] { TestFields.Text("name", "Nom"), TestFields.Text("email", "Email") };
        _windows = new[] { new WindowText { Title = "Mail", Rank = 1, Text = "Email : marie@boulangerie-martin.fr" } };
        _caret.Caret = new CaretContext { IsEditable = true, FocusedFieldId = "email" };

        Press();

        Assert.Equal("marie@boulangerie-martin.fr", _fields.WrittenValues["email"]);
        Assert.Null(_caret.ShownRequest);
        Assert.Empty(_caret.InsertedTexts);
    }

    [Fact]
    public void Press_InATerminal_OpensTheListAndPastesTheChoice()
    {
        // Seen by Antoine on 12/11/2026: in Windows Terminal, the cursor is not a text box and the window has no field
        _formReader.Fields = Array.Empty<PasteFlow.Core.Forms.FormField>();
        _caret.Caret = new CaretContext { IsEditable = false, FieldLabel = "PowerShell" };
        _caret.Choose = request => request.Suggestions.First(candidate => candidate.Value.Contains('@', StringComparison.Ordinal)).Value;

        Press();

        Assert.NotNull(_caret.ShownRequest);
        Assert.Equal(new[] { "lea.martin@atelier-nova.fr" }, _caret.InsertedTexts);
        Assert.Equal(("lea.martin@atelier-nova.fr", false), Assert.Single(_caret.CopiedTexts));
        Assert.DoesNotContain(_notifier.Messages, message => message.Contains("Aucun champ", StringComparison.Ordinal));
    }

    [Fact]
    public void Press_InAWindowWithoutFieldWhoseCursorCannotBeRead_StillOpensTheList()
    {
        _formReader.Fields = Array.Empty<PasteFlow.Core.Forms.FormField>();
        _caret.Caret = null;

        Press();

        Assert.NotNull(_caret.ShownRequest);
        Assert.Empty(_caret.InsertedTexts);
    }

    [Fact]
    public void Press_ClearsTheFramesOfAPreviousFill()
    {
        _caret.Caret = Caret("Tiens : ");

        Press();

        Assert.Equal(1, _highlighter.CallCount);
        Assert.Empty(_highlighter.HighlightedFields);
    }

    public void Dispose()
    {
        _listener.Dispose();
    }

    [Fact]
    public void Press_InAFieldWhoseOwnWindowShowsAButtonUnderItsLabel_NeverPastesTheButton()
    {
        // Seen in the browser on 07/12: « Path: » then the button « Vérifier » of the same page was pasted as if it were the value
        const string Path = "Documents\\sae-godot-demo\\project.godot";
        _windows = new[]
        {
            new WindowText { Title = "Terrain d'essai", Rank = 0, Text = "Ce que ce scénario vérifie\nÀ REMPLIR AVEC CTRL+ALT+V\nPath:\n\n\nVérifier\nTout remettre à zéro" },
            new WindowText { Title = "Claude", Rank = 1, Text = $"Ensuite, dans Godot :\n1. Importer, choisis {Path}, puis Importer et modifier." },
        };
        var formReader = new FakeFormReader { Fields = new[] { TestFields.Text("path", "Path:") } };
        _caret.Caret = new CaretContext { IsEditable = true, FocusedFieldId = "path", FieldLabel = "Path:", TextBefore = string.Empty };

        Press(formReader);

        Assert.DoesNotContain("Vérifier", _caret.InsertedTexts);
        Assert.Equal(Path, Assert.IsType<PickRequest>(_caret.ShownRequest).Finder.FilePaths[0].Text);
        Assert.Equal(Path, new PickerState(_caret.ShownRequest!).Items[0].Text);
    }

    private static CaretContext Caret(string textBefore)
    {
        return new CaretContext { IsEditable = true, FocusedFieldId = "message", FieldLabel = "Message", TextBefore = textBefore };
    }

    private UseReport? Press(FakeFormReader? formReader = null)
    {
        var reader = new FakeWindowTextReader { Windows = _windows };
        using var service = new ShortcutActivationService(
            _listener,
            formReader ?? _formReader,
            _fields,
            new ICandidateSource[] { new ScreenCandidateSource(reader) },
            _notifier,
            new FillMemory(),
            _highlighter)
        {
            CaretReader = _caret,
            Picker = _caret,
            Inserter = _caret,
            Clipboard = _caret,
        };
        service.Start(Hotkey.Default);

        _listener.SimulatePress();
        return service.LastUse;
    }
}
