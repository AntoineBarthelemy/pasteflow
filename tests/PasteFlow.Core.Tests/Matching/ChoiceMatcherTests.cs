using PasteFlow.Core.Candidates;
using PasteFlow.Core.Forms;
using PasteFlow.Core.Matching;

namespace PasteFlow.Core.Tests.Matching;

public sealed class ChoiceMatcherTests
{
    [Fact]
    public void Match_OptionWrittenInAValueAboutTheField_IsChosen()
    {
        var field = Choice("Type de logement", "Maison", "Appartement");

        var match = ChoiceMatcher.Match(field, new[] { Candidate("appartement de 3 pièces, 64 m², 17 rue Chanzy", "Logement") });

        Assert.True(match.IsConfident);
        Assert.Equal("Appartement", match.Candidate?.Value);
    }

    [Fact]
    public void Match_CountryOfTheExpectedKind_IsChosenWithoutLabel()
    {
        var field = Choice("Pays de livraison", "France", "Belgique", "Suisse");

        var match = ChoiceMatcher.Match(field, new[] { Candidate("Belgique", string.Empty) with { Kind = CandidateKind.Country } });

        Assert.True(match.IsConfident);
        Assert.Equal("Belgique", match.Candidate?.Value);
    }

    [Fact]
    public void Match_ListWithoutKnownOptions_TakesTheOnlyValueOfTheExpectedKind()
    {
        var field = Choice("Pays de livraison");

        var match = ChoiceMatcher.Match(field, new[] { Candidate("Belgique", "Adresse de livraison") with { Kind = CandidateKind.Country } });

        Assert.True(match.IsConfident);
        Assert.Equal("Belgique", match.Candidate?.Value);
    }

    [Fact]
    public void Match_ListWithoutKnownOptions_FindsTheCountryInsideAnAddress()
    {
        var field = Choice("Pays de livraison");

        var match = ChoiceMatcher.Match(field, new[] { Candidate("Rue Haute 41, 1000 Bruxelles, Belgique", "Adresse de livraison") });

        Assert.True(match.IsConfident);
        Assert.Equal("Belgique", match.Candidate?.Value);
    }

    [Fact]
    public void Match_TwoOptionsWritten_IsNotSure()
    {
        var field = Choice("Type de logement", "Maison", "Appartement");

        var match = ChoiceMatcher.Match(field, new[] { Candidate("maison ou appartement, au choix", "Logement") });

        Assert.False(match.IsConfident);
        Assert.Equal(2, match.Suggestions.Count);
    }

    [Fact]
    public void Match_OptionInAValueAboutSomethingElse_IsNotChosen()
    {
        var field = Choice("Type de logement", "Maison", "Appartement");

        var match = ChoiceMatcher.Match(field, new[] { Candidate("Maison Martin, 3 rue des Vignes", "Expéditeur") });

        Assert.Null(match.Candidate);
    }

    [Theory]
    [InlineData("oui", true)]
    [InlineData("non", false)]
    [InlineData("appartement non meublé", false)]
    public void Match_TickBox_IsTickedOnlyOnAClearYes(string value, bool isTicked)
    {
        var field = new FormField { Id = "meuble", Label = "Logement meublé", Kind = FieldKind.CheckBox, HasValue = false };

        var match = ChoiceMatcher.Match(field, new[] { Candidate(value, "Meublé") });

        Assert.Equal(isTicked, match.IsConfident);
        Assert.Equal(isTicked ? ChoiceMatcher.Ticked : null, match.Candidate?.Value);
    }

    [Fact]
    public void Match_SexField_IsChosenFromTheOnlyTitleOnScreen()
    {
        var field = Choice("Sexe", "Masculin", "Féminin");

        var match = ChoiceMatcher.Match(field, new[] { Candidate("Mme Camille Rousseau", "Salariée"), Candidate("Nathalie Perrin", string.Empty) });

        Assert.True(match.IsConfident);
        Assert.Equal("Féminin", match.Candidate?.Value);
    }

    [Fact]
    public void Match_SexField_WithTitlesThatDisagree_ChoosesNothing()
    {
        var field = Choice("Sexe", "Masculin", "Féminin");

        var match = ChoiceMatcher.Match(field, new[] { Candidate("M. Henri Lambert", "Bailleur"), Candidate("Mme Sophie Garnier", "Locataire") });

        Assert.False(match.IsConfident);
    }

    [Fact]
    public void Match_ClosedListWithoutKnownOptions_TriesTheShortWordThatOpensTheValue()
    {
        var field = Choice("Nature du contrat");

        var match = ChoiceMatcher.Match(field, new[] { Candidate("CDD de 8 mois, période d'essai de 1 mois", "Contrat") });

        Assert.True(match.IsConfident);
        Assert.Equal("CDD", match.Candidate?.Value);
    }

    [Theory]
    [InlineData("Sorties autorisées, avec présence au domicile de 9 h à 11 h et de 14 h à 16 h.")]
    [InlineData("Sorties autorisées de 9h-11h et de 14h-16h")]
    [InlineData("Sorties : autorisées sauf de 09:00 à 11:00")]
    public void Match_SentenceThatOpensWithTheFieldAndWritesHours_TakesTheOptionAboutHours(string sentence)
    {
        var field = Choice("Sorties", "Interdites", "Autorisées à horaires fixes", "Libres");

        var match = ChoiceMatcher.Match(field, new[] { Candidate(sentence, string.Empty) });

        Assert.True(match.IsConfident);
        Assert.Equal("Autorisées à horaires fixes", match.Candidate?.Value);
    }

    [Theory]
    [InlineData("Sorties autorisées.")]
    [InlineData("Sorties non autorisées, présence au domicile de 9 h à 11 h.")]
    [InlineData("Sorties libres, sauf de 9 h à 11 h.")]
    [InlineData("Arrêt avec présence au domicile de 9 h à 11 h, sorties autorisées.")]
    public void Match_SentenceWithoutHoursOrWithAnotherOption_DoesNotTakeTheOptionAboutHours(string sentence)
    {
        var field = Choice("Sorties", "Interdites", "Autorisées à horaires fixes", "Libres");

        var match = ChoiceMatcher.Match(field, new[] { Candidate(sentence, string.Empty) });

        Assert.NotEqual("Autorisées à horaires fixes", match.Candidate?.Value);
    }

    [Theory]
    [InlineData("Type de contrat", "CDI", "CDD", "Temps partiel à horaires fixes")]
    [InlineData("Livraison", "Domicile", "Retrait à heure fixe")]
    [InlineData("Sorties", "Oui", "Non")]
    public void Match_SentenceAboutSortiesWithHours_ChoosesNothingInAnotherField(string label, params string[] options)
    {
        var field = Choice(label, options);

        var match = ChoiceMatcher.Match(field, new[] { Candidate("Sorties autorisées, avec présence au domicile de 9 h à 11 h et de 14 h à 16 h.", string.Empty) });

        Assert.Null(match.Candidate);
    }

    private static FormField Choice(string label, params string[] options)
    {
        return new FormField { Id = "choice", Label = label, Kind = FieldKind.Choice, HasValue = false, Options = options };
    }

    private static Candidate Candidate(string value, string label)
    {
        return new Candidate { Value = value, Kind = CandidateKind.Text, Label = label, SourceName = "Mail", SourceRank = 1 };
    }
}
