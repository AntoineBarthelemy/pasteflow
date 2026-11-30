using PasteFlow.Core.Activation;
using PasteFlow.Core.Forms;
using PasteFlow.Core.Matching;
using PasteFlow.Core.Tests.Fakes;

namespace PasteFlow.Core.Tests.Activation;

/// <summary>
/// The report of the last press, copied from the menu for the user to paste in a message.
/// </summary>
public sealed class UseReportTests
{
    [Fact]
    public void Describe_AfterAFill_TellsTheWindowWhatWasWrittenAndWhatWasLeftEmpty()
    {
        var text = FillUse().Describe("0.2.29");

        Assert.Contains("Geste : remplir un formulaire", text, StringComparison.Ordinal);
        Assert.Contains("Logiciel : msedge", text, StringComparison.Ordinal);
        Assert.Contains("Fenêtre : Nouvelle fiche client", text, StringComparison.Ordinal);
        Assert.Contains("Lu dans : Bon de commande.pdf", text, StringComparison.Ordinal);
        Assert.Contains("- Raison sociale : « Atelier Nova » (lu dans Bon de commande.pdf)", text, StringComparison.Ordinal);
        Assert.Contains("- Sorties : deux valeurs possibles ; proposé : « Interdites » / « Libres »", text, StringComparison.Ordinal);
        Assert.Contains("Pas pu écrire :\r\n- Code client".ReplaceLineEndings(), text, StringComparison.Ordinal);
        Assert.EndsWith($"Ce qui n'a pas marché : {Environment.NewLine}", text, StringComparison.Ordinal);
    }

    [Fact]
    public void Describe_NeverWritesASensitiveValue()
    {
        var text = FillUse().Describe("0.2.29");

        Assert.DoesNotContain("FR76", text, StringComparison.Ordinal);
        Assert.DoesNotContain("••••", text, StringComparison.Ordinal);
        Assert.Contains("- IBAN : (valeur sensible masquée)", text, StringComparison.Ordinal);
        Assert.Contains("- Mot de passe : (valeur sensible masquée)", text, StringComparison.Ordinal);
    }

    [Fact]
    public void Describe_AfterAPasteAtTheCursor_TellsWhatWasPasted()
    {
        var use = new UseReport { At = DateTimeOffset.Now, Gesture = "coller au curseur", Pasted = "06 12 48 30 77", PastedFrom = "Claude" };

        Assert.Contains("Résultat : collé « 06 12 48 30 77 » (lu dans Claude)", use.Describe("0.2.29"), StringComparison.Ordinal);
    }

    private static UseReport FillUse()
    {
        var sorties = TestFields.Choice("sorties", "Sorties");
        var code = TestFields.Text("code", "Code client");
        var report = new FillReport
        {
            FilledCount = 3,
            UncertainCount = 1,
            AlreadyFilledCount = 0,
            FailedCount = 1,
            Sources = new[] { new SourceSummary { Name = "Bon de commande.pdf", CandidateCount = 12 } },
            Elapsed = TimeSpan.FromMilliseconds(420),
            FilledValues = new[]
            {
                new FilledValue { FieldLabel = "Raison sociale", Value = "Atelier Nova", SourceName = "Bon de commande.pdf" },
                new FilledValue { FieldLabel = "IBAN", Value = "FR76 3000 6000 0112 3456 7890 189", SourceName = "Bon de commande.pdf" },
                new FilledValue { FieldLabel = "Mot de passe", Value = "••••••••", SourceName = "Bitwarden" },
            },
            FieldsToCheck = new[]
            {
                new FieldToCheck
                {
                    Field = sorties,
                    Reason = "deux valeurs possibles",
                    Suggestions = new[]
                    {
                        new SuggestedValue { Value = "Interdites", SourceName = "Mail" },
                        new SuggestedValue { Value = "Libres", SourceName = "Mail" },
                    },
                },
                new FieldToCheck { Field = code },
            },
            FailedFields = new[] { code },
        };

        return new UseReport
        {
            At = DateTimeOffset.Now,
            Gesture = "remplir un formulaire",
            Window = new PageContext { Title = "Nouvelle fiche client", Program = "msedge" },
            Fill = report,
        };
    }
}
