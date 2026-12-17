using PasteFlow.Core.Candidates;
using PasteFlow.Core.Forms;
using PasteFlow.Core.Matching;
using PasteFlow.Core.Tests.Fakes;

namespace PasteFlow.Core.Tests.Matching;

public sealed class FormMatcherTests
{
    [Fact]
    public void MatchAll_GivesEachValueToOneFieldOnly()
    {
        var matches = FormMatcher.MatchAll(
            new[] { TestFields.Text("email", "Email"), TestFields.Text("sponsor", "Email du parrain") },
            new[] { Candidate("antoine.b@orange.fr", CandidateKind.Email, "Email") });

        AssertFills(matches[0], "antoine.b@orange.fr");
        Assert.False(matches[1].IsConfident);
    }

    [Fact]
    public void MatchAll_GivesDisputedValueToSurestFieldWhateverTheOrderOfTheForm()
    {
        var matches = FormMatcher.MatchAll(
            new[] { TestFields.Text("sponsor", "Email du parrain"), TestFields.Text("email", "Email") },
            new[] { Candidate("antoine.b@orange.fr", CandidateKind.Email, "Email") });

        Assert.False(matches[0].IsConfident);
        AssertFills(matches[1], "antoine.b@orange.fr");
    }

    [Fact]
    public void MatchAll_GivesDisputedValueToFirstFieldWhenBothAreAsSure()
    {
        var matches = FormMatcher.MatchAll(
            new[] { TestFields.Text("phone", "Téléphone"), TestFields.Text("mobile", "Mobile") },
            new[] { Candidate("06 47 21 85 39", CandidateKind.Phone, string.Empty) });

        AssertFills(matches[0], "06 47 21 85 39");
        Assert.False(matches[1].IsConfident);
    }

    [Fact]
    public void MatchAll_FieldLosingItsValueTakesAnotherOneThatFitsItOnItsOwn()
    {
        var matches = FormMatcher.MatchAll(
            new[] { TestFields.Text("email", "Email"), TestFields.Text("sponsor", "Email du parrain") },
            new[]
            {
                Candidate("antoine.b@orange.fr", CandidateKind.Email, "Email"),
                Candidate("lea.martin@free.fr", CandidateKind.Email, "Email du parrain"),
            });

        AssertFills(matches[0], "antoine.b@orange.fr");
        AssertFills(matches[1], "lea.martin@free.fr");
    }

    [Fact]
    public void MatchAll_NeverFillsAFieldByElimination()
    {
        var matches = FormMatcher.MatchAll(
            new[] { TestFields.Text("email", "Email"), TestFields.Text("sponsor", "Email du parrain") },
            new[]
            {
                Candidate("antoine.b@orange.fr", CandidateKind.Email, "Email"),
                Candidate("contact@reims-auto.fr", CandidateKind.Email, string.Empty),
            });

        AssertFills(matches[0], "antoine.b@orange.fr");
        Assert.False(matches[1].IsConfident);
        Assert.Equal("contact@reims-auto.fr", matches[1].Candidate?.Value);
    }

    [Theory]
    [InlineData("Confirmez votre email", "")]
    [InlineData("Confirmation de l'e-mail", "")]
    [InlineData("Répéter l'adresse mail", "")]
    [InlineData("Email (again)", "")]
    [InlineData("", "emailConfirm")]
    [InlineData("", "email_confirmation")]
    public void MatchAll_ConfirmationFieldReceivesTheSameValue(string label, string technicalName)
    {
        var confirmation = TestFields.Text("confirm", label) with { TechnicalName = technicalName };

        var matches = FormMatcher.MatchAll(
            new[] { TestFields.Text("email", "Email"), confirmation },
            new[] { Candidate("antoine.b@orange.fr", CandidateKind.Email, "Email") });

        AssertFills(matches[0], "antoine.b@orange.fr");
        AssertFills(matches[1], "antoine.b@orange.fr");
    }

    [Fact]
    public void MatchAll_ConfirmationFieldDoesNotTakeTheValueFromTheFieldItConfirms()
    {
        var matches = FormMatcher.MatchAll(
            new[] { TestFields.Text("confirm", "Confirmez votre email"), TestFields.Text("email", "Email") },
            new[] { Candidate("antoine.b@orange.fr", CandidateKind.Email, "Email") });

        AssertFills(matches[0], "antoine.b@orange.fr");
        AssertFills(matches[1], "antoine.b@orange.fr");
    }

    [Fact]
    public void MatchAll_UncertainFieldDoesNotKeepItsValueFromOtherFields()
    {
        var matches = FormMatcher.MatchAll(
            new[] { TestFields.Text("misc", "Commentaire"), TestFields.Text("email", "Email") },
            new[] { Candidate("antoine.b@orange.fr", CandidateKind.Email, "Email") });

        AssertFills(matches[1], "antoine.b@orange.fr");
    }

    [Fact]
    public void MatchAll_ReturnsMatchesInTheOrderOfTheForm()
    {
        var fields = new[]
        {
            TestFields.Text("misc", "Commentaire"),
            TestFields.Text("phone", "Téléphone"),
            TestFields.Text("email", "Email"),
        };

        var matches = FormMatcher.MatchAll(
            fields,
            new[]
            {
                Candidate("antoine.b@orange.fr", CandidateKind.Email, "Email"),
                Candidate("06 47 21 85 39", CandidateKind.Phone, string.Empty),
            });

        Assert.Equal(fields, matches.Select(match => match.Field));
    }

    [Fact]
    public void MatchAll_WhenTheFormAsksTheFirstNameApart_FillsFirstAndLastNames()
    {
        var matches = FormMatcher.MatchAll(
            new[] { TestFields.Text("first", "Prénom"), TestFields.Text("last", "Nom") },
            Person("Marie Lefèvre", "Marie", "Lefèvre"),
            TestReferenceData.Create());

        AssertFills(matches[0], "Marie");
        AssertFills(matches[1], "Lefèvre");
    }

    [Fact]
    public void MatchAll_WhenTheFormAsksOnlyTheName_FillsTheWholeName()
    {
        var matches = FormMatcher.MatchAll(
            new[] { TestFields.Text("name", "Nom"), TestFields.Text("email", "Email") },
            Person("Marie Lefèvre", "Marie", "Lefèvre"),
            TestReferenceData.Create());

        AssertFills(matches[0], "Marie Lefèvre");
    }

    [Fact]
    public void MatchAll_WithTwoPeopleOnScreen_LeavesNamesToCheckWithBothProposed()
    {
        var candidates = Person("Marie Lefèvre", "Marie", "Lefèvre").Concat(Person("Antoine Barthélémy", "Antoine", "Barthélémy")).ToList();

        var matches = FormMatcher.MatchAll(new[] { TestFields.Text("first", "Prénom") }, candidates, TestReferenceData.Create());

        Assert.False(matches[0].IsConfident);
        Assert.Equal(new[] { "Marie", "Antoine" }, matches[0].Suggestions.Select(candidate => candidate.Value));
    }

    [Fact]
    public void MatchAll_WhenTheFirstNameFieldIsAlreadyFilled_NomStillMeansTheLastName()
    {
        var form = new[] { TestFields.Text("first", "Prénom", hasValue: true), TestFields.Text("last", "Nom") };

        var matches = FormMatcher.MatchAll(
            new[] { form[1] },
            Person("Antoine Barthélémy", "Antoine", "Barthélémy"),
            TestReferenceData.Create(),
            MatchingOptions.Balanced,
            form);

        AssertFills(matches[0], "Barthélémy");
    }

    [Theory]
    [InlineData("Wei Zhang", "Nom")]
    [InlineData("Rose Dupont", "Nom")]
    public void MatchAll_ALastNameFieldNeverTakesAWholeNameReadAsText(string value, string label)
    {
        var matches = FormMatcher.MatchAll(
            new[] { TestFields.Text("first", "Prénom"), TestFields.Text("last", "Nom") },
            new[] { Candidate(value, CandidateKind.Text, label) },
            TestReferenceData.Create());

        Assert.Null(matches[1].Candidate);
    }

    [Fact]
    public void MatchAll_ALastNameFieldTakesSeveralWordsLabelledAsAFamilyName()
    {
        var matches = FormMatcher.MatchAll(
            new[] { TestFields.Text("first", "Prénom"), TestFields.Text("last", "Nom de famille") },
            new[] { Candidate("De La Fontaine", CandidateKind.Text, "Nom de famille") },
            TestReferenceData.Create());

        AssertFills(matches[1], "De La Fontaine");
    }

    [Fact]
    public void MatchAll_FillsCommuneAndPostalCodeThatGoTogether()
    {
        var matches = FormMatcher.MatchAll(
            new[] { TestFields.Text("postal", "Code postal"), TestFields.Text("city", "Ville") },
            new[] { Candidate("51100", CandidateKind.Number, string.Empty), Candidate("Reims", CandidateKind.City, string.Empty) },
            TestReferenceData.Create());

        AssertFills(matches[0], "51100");
        AssertFills(matches[1], "Reims");
    }

    [Fact]
    public void MatchAll_LeavesCommuneAndPostalCodeThatDoNotGoTogetherToCheck()
    {
        var matches = FormMatcher.MatchAll(
            new[] { TestFields.Text("postal", "Code postal"), TestFields.Text("city", "Ville") },
            new[] { Candidate("51500", CandidateKind.Number, string.Empty), Candidate("Reims", CandidateKind.City, string.Empty) },
            TestReferenceData.Create());

        Assert.False(matches[0].IsConfident);
        Assert.False(matches[1].IsConfident);
        Assert.Equal("51500", Assert.Single(matches[0].Suggestions).Value);
        Assert.Equal("Reims", Assert.Single(matches[1].Suggestions).Value);
        Assert.Equal("51500 ne correspond pas à Reims selon La Poste.", matches[0].Reason);
        Assert.Equal(matches[0].Reason, matches[1].Reason);
    }

    [Fact]
    public void MatchAll_DoesNotWriteThePostalCodeAloneWhenTheCommuneHesitatesBetweenTwoAddresses()
    {
        // A new address (Reims) and an old one (Taissy) on screen, as in a change of address: the postal code of one
        // of them must not be written while the commune is left to the user (seen on 14/11/2026, old one written)
        var matches = FormMatcher.MatchAll(
            new[] { TestFields.Text("postal", "Code postal"), TestFields.Text("city", "Commune") },
            new[] { Candidate("51500", CandidateKind.Number, "Code postal"), Candidate("Reims", CandidateKind.City, string.Empty), Candidate("Taissy", CandidateKind.City, string.Empty) },
            TestReferenceData.Create());

        Assert.False(matches[1].IsConfident);
        Assert.False(matches[0].IsConfident);
        Assert.Contains(matches[0].Suggestions, candidate => candidate.Value == "51500");
        Assert.Equal("51500 ne correspond pas à Reims selon La Poste.", matches[0].Reason);
    }

    [Fact]
    public void MatchAll_DoesNotJudgeACommuneTheListsDoNotKnow()
    {
        var matches = FormMatcher.MatchAll(
            new[] { TestFields.Text("postal", "Code postal"), TestFields.Text("city", "Ville") },
            new[] { Candidate("51500", CandidateKind.Number, string.Empty), Candidate("Bezannes", CandidateKind.Text, "Ville") },
            TestReferenceData.Create());

        AssertFills(matches[0], "51500");
        AssertFills(matches[1], "Bezannes");
    }

    [Fact]
    public void MatchAll_FillsFromTheHistoryTheFieldsTheScreenSaysNothingAbout()
    {
        var matches = FormMatcher.MatchAll(
            new[] { TestFields.Text("email", "Email"), TestFields.Text("phone", "Téléphone") },
            new[] { Candidate("06 47 21 85 39", CandidateKind.Phone, "Tél."), FromHistory("antoine.b@orange.fr", CandidateKind.Email, "Email") },
            TestReferenceData.Create());

        AssertFills(matches[0], "antoine.b@orange.fr");
        Assert.True(matches[0].Candidate!.IsFromHistory);
        AssertFills(matches[1], "06 47 21 85 39");
    }

    [Fact]
    public void MatchAll_NeverPrefersTheHistoryToASureValueOnScreen()
    {
        var matches = FormMatcher.MatchAll(
            new[] { TestFields.Text("email", "Email") },
            new[] { FromHistory("antoine.b@orange.fr", CandidateKind.Email, "Email"), Candidate("contact@reims-auto.fr", CandidateKind.Email, string.Empty) },
            TestReferenceData.Create());

        AssertFills(matches[0], "contact@reims-auto.fr");
    }

    [Fact]
    public void MatchAll_WhenTheScreenHesitates_TheHistoryOnlyProposes()
    {
        var matches = FormMatcher.MatchAll(
            new[] { TestFields.Text("email", "Email") },
            new[]
            {
                Candidate("contact@reims-auto.fr", CandidateKind.Email, string.Empty),
                Candidate("lea.martin@free.fr", CandidateKind.Email, string.Empty),
                FromHistory("antoine.b@orange.fr", CandidateKind.Email, "Email"),
            },
            TestReferenceData.Create());

        Assert.False(matches[0].IsConfident);
        Assert.Equal(
            new[] { "contact@reims-auto.fr", "lea.martin@free.fr", "antoine.b@orange.fr" },
            matches[0].Suggestions.Select(candidate => candidate.Value));
    }

    [Fact]
    public void MatchAll_AddressWithPostalCodeAndCityFields_IsSplitBetweenThem()
    {
        var matches = FormMatcher.MatchAll(
            new[] { TestFields.Text("adresse", "Adresse"), TestFields.Text("cp", "Code postal"), TestFields.Text("ville", "Ville") },
            new[] { Candidate("3 rue des Vignes, 51100 Reims", CandidateKind.Text, "Adresse") },
            TestReferenceData.Create());

        AssertFills(matches[0], "3 rue des Vignes");
        AssertFills(matches[1], "51100");
        AssertFills(matches[2], "Reims");
    }

    [Fact]
    public void MatchAll_AddressAloneInTheForm_IsWrittenWhole()
    {
        var matches = FormMatcher.MatchAll(
            new[] { TestFields.Text("adresse", "Adresse") },
            new[] { Candidate("3 rue des Vignes, 51100 Reims", CandidateKind.Text, "Adresse") },
            TestReferenceData.Create());

        AssertFills(matches[0], "3 rue des Vignes, 51100 Reims");
    }

    [Fact]
    public void MatchAll_SameValueUnderTheLabelOfEachField_FillsBoth()
    {
        var matches = FormMatcher.MatchAll(
            new[] { TestFields.Text("loyer", "Loyer mensuel"), TestFields.Text("depot", "Dépôt de garantie") },
            new[] { Candidate("720,00 €", CandidateKind.Amount, "Loyer mensuel"), Candidate("720,00 €", CandidateKind.Amount, "Dépôt de garantie") },
            TestReferenceData.Create());

        AssertFills(matches[0], "720,00 €");
        AssertFills(matches[1], "720,00 €");
    }

    [Fact]
    public void MatchAll_SameValueWithoutItsOwnLabel_FillsOneFieldOnly()
    {
        var matches = FormMatcher.MatchAll(
            new[] { TestFields.Text("loyer", "Loyer mensuel"), TestFields.Text("depot", "Dépôt de garantie") },
            new[] { Candidate("720,00 €", CandidateKind.Amount, "Loyer mensuel") },
            TestReferenceData.Create());

        AssertFills(matches[0], "720,00 €");
        Assert.False(matches[1].IsConfident);
    }

    [Fact]
    public void MatchAll_TheHistoryDoesNotGiveAValueTakenOnScreenToAnotherField()
    {
        var matches = FormMatcher.MatchAll(
            new[] { TestFields.Text("email", "Email"), TestFields.Text("sponsor", "Email du parrain") },
            new[] { Candidate("antoine.b@orange.fr", CandidateKind.Email, "Email"), FromHistory("antoine.b@orange.fr", CandidateKind.Email, "Email du parrain") },
            TestReferenceData.Create());

        AssertFills(matches[0], "antoine.b@orange.fr");
        Assert.False(matches[1].IsConfident);
    }

    [Fact]
    public void MatchAll_WithTwoValuesInTheHistory_LetsTheUserChoose()
    {
        var matches = FormMatcher.MatchAll(
            new[] { TestFields.Text("email", "Email") },
            new[] { FromHistory("antoine.b@orange.fr", CandidateKind.Email, "Email"), FromHistory("antoine@codilee.fr", CandidateKind.Email, "Email") },
            TestReferenceData.Create());

        Assert.False(matches[0].IsConfident);
        Assert.Equal(2, matches[0].Suggestions.Count);
    }

    [Fact]
    public void MatchAll_AValueReadFromAnImageIsOnlyProposed()
    {
        var fromImage = Candidate("06 47 21 85 39", CandidateKind.Phone, "Tél.") with { IsReadFromImage = true };

        var matches = FormMatcher.MatchAll(new[] { TestFields.Text("phone", "Téléphone") }, new[] { fromImage }, TestReferenceData.Create());

        Assert.False(matches[0].IsConfident);
        Assert.Equal("06 47 21 85 39", Assert.Single(matches[0].Suggestions).Value);
        Assert.Equal("« 06 47 21 85 39 » a été lue dans une image : un caractère a pu être mal lu.", matches[0].Reason);
    }

    [Fact]
    public void MatchAll_AValueReadFromAnImageDoesNotStopTheOthersFromBeingFilled()
    {
        var matches = FormMatcher.MatchAll(
            new[] { TestFields.Text("phone", "Téléphone"), TestFields.Text("email", "Email") },
            new[]
            {
                Candidate("06 47 21 85 39", CandidateKind.Phone, "Tél.") with { IsReadFromImage = true },
                Candidate("antoine.b@orange.fr", CandidateKind.Email, "Email"),
            },
            TestReferenceData.Create());

        Assert.False(matches[0].IsConfident);
        AssertFills(matches[1], "antoine.b@orange.fr");
    }

    [Fact]
    public void MatchAll_PeriodFromTo_GivesTheFirstDateToTheStartAndTheSecondToTheEnd()
    {
        var candidates = TextSegmenter.Segment("Arrêt du 18/11/2026 au 29/11/2026 inclus.")
            .Where(piece => piece.Kind == CandidateKind.Date)
            .Select(piece => Candidate(piece.Value, piece.Kind, piece.Label))
            .ToArray();

        var matches = FormMatcher.MatchAll(
            new[] { TestFields.Text("debut", "Début de l'arrêt"), TestFields.Text("fin", "Fin de l'arrêt") },
            candidates);

        AssertFills(matches[0], "18/11/2026");
        AssertFills(matches[1], "29/11/2026");
    }

    [Fact]
    public void MatchAll_AddressNamedByASentence_GoesToTheFieldTheSentenceNames()
    {
        var candidates = Segmented(
            "Mon adresse habituelle : 8 rue de Vesle, 51100 Reims.\n"
            + "Pendant l'arrêt je séjourne chez ma sœur : 23 avenue Foch, 08000 Charleville-Mézières.");

        var matches = FormMatcher.MatchAll(
            new[] { TestFields.Text("sejour", "Adresse pendant l'arrêt (si différente)") },
            candidates);

        AssertFills(matches[0], "23 avenue Foch, 08000 Charleville-Mézières");
    }

    [Fact]
    public void MatchAll_TwoAddressesForABareAddressField_FillsNothing()
    {
        var candidates = Segmented(
            "Mon adresse habituelle : 8 rue de Vesle, 51100 Reims.\n"
            + "Pendant l'arrêt je séjourne chez ma sœur : 23 avenue Foch, 08000 Charleville-Mézières.");

        var matches = FormMatcher.MatchAll(new[] { TestFields.Text("adresse", "Adresse") }, candidates);

        Assert.False(matches[0].IsConfident);
    }

    [Fact]
    public void MatchAll_PaymentDate_TakesTheDateOfThePaymentAndLeavesTheMeansOfPaymentEmpty()
    {
        var candidates = Segmented(
            "Montant versé le 05/11/2026 : 500,00 € (paiement partiel)\n"
            + "Reste dû : 225,00 €, que je réglerai le 20/11/2026.");

        var matches = FormMatcher.MatchAll(
            new[] { TestFields.Text("date", "Date du paiement"), TestFields.Text("mode", "Mode de paiement") },
            candidates);

        AssertFills(matches[0], "05/11/2026");
        Assert.False(matches[1].IsConfident);
    }

    [Fact]
    public void MatchAll_LetterHeading_GivesTheDateOfTheLetterAndTheClaimedSum()
    {
        var candidates = Segmented(
            "Reims, le 03/11/2026\n"
            + "Nous vous mettons en demeure de régler la somme de 412,60 €, qui se décompose ainsi :\n"
            + "- montant principal (facture F-2026-7781 du 12/08/2026) : 389,00 €\n"
            + "- intérêts de retard : 8,60 €\n"
            + "- sommes accessoires : 15,00 €");

        var matches = FormMatcher.MatchAll(
            new[]
            {
                TestFields.Text("lettre", "Date d'envoi de la lettre"),
                TestFields.Text("facture", "Date de la facture"),
                TestFields.Text("total", "Total réclamé"),
                TestFields.Text("principal", "Montant principal"),
            },
            candidates);

        AssertFills(matches[0], "03/11/2026");
        AssertFills(matches[1], "12/08/2026");
        AssertFills(matches[2], "412,60 €");
        AssertFills(matches[3], "389,00 €");
    }

    [Theory]
    [InlineData("Reims, le", true)]
    [InlineData("Fait à Châlons-en-Champagne, le", true)]
    [InlineData("montant principal (facture", false)]
    [InlineData("Payé le", false)]
    public void IsLetterHeading_KnowsThePlaceHeadingALetter(string label, bool expected)
    {
        Assert.Equal(expected, LabelConcepts.IsLetterHeading(label));
    }

    [Fact]
    public void MatchAll_WithoutFields_ReturnsNothing()
    {
        var matches = FormMatcher.MatchAll(
            Array.Empty<FormField>(),
            new[] { Candidate("antoine.b@orange.fr", CandidateKind.Email, "Email") });

        Assert.Empty(matches);
    }

    [Fact]
    public void MatchAll_PageAboutTheBuyer_GivesTheFirstNameAndLastNameOfTheBuyerNotOfTheSeller()
    {
        var matches = MatchSale("Déclaration de cession : informations sur l'acquéreur");

        AssertFills(matches[0], "Garnier");
        AssertFills(matches[1], "Sophie");
    }

    [Fact]
    public void MatchAll_PageThatNamesNoRole_LeavesTheFirstNameOfTwoPersonsToTheUser()
    {
        var matches = MatchSale("Déclaration de cession");

        Assert.False(matches[1].IsConfident);
    }

    [Fact]
    public void MatchAll_PageAboutTheSellerAndTheBuyer_LeavesTheFirstNameToTheUser()
    {
        var matches = MatchSale("Cession entre le vendeur et l'acquéreur");

        Assert.False(matches[1].IsConfident);
    }

    [Fact]
    public void MatchAll_PageAboutTheSeller_NeverGivesTheNameOfTheBuyer()
    {
        var matches = MatchSale("Informations sur le cédant");

        Assert.NotEqual("Sophie", matches[1].IsConfident ? matches[1].Candidate?.Value : null);
        Assert.NotEqual("Garnier", matches[0].IsConfident ? matches[0].Candidate?.Value : null);
    }

    [Fact]
    public void MatchAll_HeadingAboveTheFormAboutTheBuyer_GivesTheFirstNameOfTheBuyer()
    {
        var matches = MatchSale(new PageContext { Title = "ANTS", Text = "Déclarer une cession\nInformations sur l'acquéreur\nNom d'usage\nPrénom" });

        AssertFills(matches[0], "Garnier");
        AssertFills(matches[1], "Sophie");
    }

    [Fact]
    public void MatchAll_RoleWrittenOnlyBelowTheFields_LeavesTheFirstNameToTheUser()
    {
        var matches = MatchSale(new PageContext { Title = "ANTS", Text = "Déclarer une cession\nNom d'usage\nPrénom\nAide : le nom de l'acquéreur" });

        Assert.False(matches[1].IsConfident);
    }

    [Fact]
    public async Task MatchAll_FormAboutTheDoctor_NeverGivesTheDoctorsNameOrCityToThePatient()
    {
        var fields = new[]
        {
            TestFields.Text("nom", "Nom de famille de naissance suivi du nom d'usage, s'il y a lieu"),
            TestFields.Text("prenom", "Prénom"),
        };
        var page = new PageContext { Title = "Déclaration de choix du médecin traitant", Text = "Métier : secrétariat médical\nIdentification de l'assuré(e) et du bénéficiaire des soins" };
        var candidates = await FromScreen("Patient : Julien Moreau, né le 14/03/1979\nAdresse : 8 rue Gambetta, 51100 Reims\n\nMédecin : Dr Claire Fontaine, Cabinet médical des Coteaux, 22 avenue de Laon, 51100 Reims");

        var matches = FormMatcher.MatchAll(fields, candidates, global::PasteFlow.Core.Reference.ReferenceData.Shared, MatchingOptions.Balanced, fields, page);

        Assert.False(matches[0].IsConfident && matches[0].Candidate?.Value != "Moreau", $"Nom : {matches[0].Candidate?.Value}");
        Assert.False(matches[1].IsConfident && matches[1].Candidate?.Value != "Julien", $"Prénom : {matches[1].Candidate?.Value}");
    }

    [Fact]
    public async Task MatchAll_SiretFollowedByAComma_FillsTheWholeSiretNeverTheSiren()
    {
        var fields = new[] { TestFields.Text("siret", "Numéro SIRET") };
        var candidates = await FromScreen("Atelier Vitrail Champagne SAS, SIRET 812 345 676 00017, IDCC 1486.");

        var matches = FormMatcher.MatchAll(fields, candidates, global::PasteFlow.Core.Reference.ReferenceData.Shared, MatchingOptions.Balanced, fields, new PageContext());

        AssertFills(matches[0], "81234567600017");
    }

    [Fact]
    public void MatchAll_SirenOnly_NeverFillsASiretField()
    {
        var fields = new[] { TestFields.Text("siret", "Numéro SIRET") };
        var candidates = new[] { Candidate("812345676", CandidateKind.Number, "SIRET") };

        var matches = FormMatcher.MatchAll(fields, candidates, global::PasteFlow.Core.Reference.ReferenceData.Shared, MatchingOptions.Balanced, fields, new PageContext());

        Assert.False(matches[0].IsConfident && matches[0].Candidate?.Value == "812345676");
    }

    [Fact]
    public async Task MatchAll_CommuneOfAnotherAddressWhileThePostalCodeIsUnsure_IsLeftToTheUser()
    {
        var fields = new[] { TestFields.Text("cp", "Code postal"), TestFields.Text("commune", "Commune") };
        var page = new PageContext { Title = "Certificat de cession d'un véhicule d'occasion", Text = "Nouveau propriétaire" };
        var candidates = await FromScreen("Acheteur : Kevin Roussel, né le 19/11/1992 à Châlons-en-Champagne\nAdresse : 5 rue Saint-Jacques, 51000 Châlons-en-Champagne\n\nMoi : Bernard Collin, 12 rue du Moulin, 51370 Saint-Brice-Courcelles");

        var matches = FormMatcher.MatchAll(fields, candidates, global::PasteFlow.Core.Reference.ReferenceData.Shared, MatchingOptions.Balanced, fields, page);

        Assert.False(matches[1].IsConfident && matches[1].Candidate?.Value == "Saint-Brice-Courcelles");
    }

    [Fact]
    public async Task MatchAll_BirthNameAndFirstNamesWithAPluralMark_TakeTheBirthNameAndTheFirstName()
    {
        var fields = new[] { TestFields.Text("naissance", "Nom de naissance"), TestFields.Text("prenoms", "Prénom(s)") };
        var candidates = await FromScreen("Nathalie Rousseau, née Perrin\nNée le 03/09/1975");

        var matches = FormMatcher.MatchAll(fields, candidates, global::PasteFlow.Core.Reference.ReferenceData.Shared, MatchingOptions.Balanced, fields, new PageContext());

        Assert.False(matches[0].IsConfident && matches[0].Candidate?.Value != "Perrin", $"Nom de naissance : {matches[0].Candidate?.Value}");
        Assert.False(matches[1].IsConfident && matches[1].Candidate?.Value != "Nathalie", $"Prénom(s) : {matches[1].Candidate?.Value}");
    }

    [Theory]
    [InlineData("Téléphone portable", "Isabelle Renard\n03 26 47 21 85", "03 26 47 21 85")]
    [InlineData("Téléphone fixe", "Isabelle Renard\n06 47 21 85 39", "06 47 21 85 39")]
    public async Task MatchAll_OnlyAPhoneOfTheOtherKind_IsNeverWritten(string label, string text, string other)
    {
        var match = Assert.Single(await FillAsync(text, label));

        Assert.False(match.IsConfident && match.Candidate?.Value == other);
    }

    [Fact]
    public async Task MatchAll_FirstNamesInThePlural_SplitTheNameBetweenTheTwoFields()
    {
        var matches = await FillAsync("Donateur : M. Philippe Gaillard\nAdresse : 31 rue des Moissons, 51200 Épernay", "Nom", "Prénoms");

        AssertFills(matches[0], "Gaillard");
        AssertFills(matches[1], "Philippe");
    }

    [Fact]
    public async Task MatchAll_PersonWrittenWithTheDateOfBirth_NamesTheSamePersonNotWhoSigns()
    {
        var matches = await FillAsync(
            "Voici les éléments de la rupture conventionnelle de Thomas Lambert (né le 02/06/1990), technicien.\n\nHélène Marchal, DRH",
            "Nom du salarié",
            "Prénom du salarié",
            "Date de naissance du salarié");

        AssertFills(matches[0], "Lambert");
        AssertFills(matches[1], "Thomas");
        AssertFills(matches[2], "02/06/1990");
    }

    [Fact]
    public async Task MatchAll_DateOfBirthOfSomeoneElse_NeverNamesThePersonOfTheForm()
    {
        var matches = await FillAsync(
            "Inscription demandée pour Thomas Lambert (né le 02/06/2018).\n\nHélène Marchal\nClaire Fontaine",
            "Nom du parent",
            "Prénom du parent",
            "Date de naissance de l'enfant");

        Assert.False(matches[0].IsConfident && matches[0].Candidate?.Value == "Lambert");
        Assert.False(matches[1].IsConfident && matches[1].Candidate?.Value == "Thomas");
    }

    [Fact]
    public async Task MatchAll_PlaceOfBirthAndHome_EachTakesItsOwnCommune()
    {
        var matches = await FillAsync(
            "Acheteur : Kevin Roussel, né le 19/11/1992 à Châlons-en-Champagne\nAdresse : 5 rue Saint-Jacques, 51200 Épernay",
            "Né (e) le",
            "à",
            "Code postal",
            "Commune");

        AssertFills(matches[1], "Châlons-en-Champagne");
        AssertFills(matches[2], "51200");
        AssertFills(matches[3], "Épernay");
    }

    [Theory]
    [InlineData("Kevin Roussel, né le 19/11/1992 à Épernay\n5 rue Saint-Jacques\n51200 Épernay")]
    [InlineData("Kevin Roussel\n5 rue Saint-Jacques\n51200 Épernay\nNé le 19/11/1992 à Épernay")]
    public async Task MatchAll_BornAndLivingInTheSameCommune_FillsBothFields(string text)
    {
        var matches = await FillAsync(text, "Date de naissance", "Ville de naissance", "Code postal", "Commune");

        AssertFills(matches[1], "Épernay");
        AssertFills(matches[3], "Épernay");
    }

    [Fact]
    public async Task MatchAll_OnlyTheCommuneOfTheAddress_NeverFillsThePlaceOfBirth()
    {
        var matches = await FillAsync("Kevin Roussel\n5 rue Saint-Jacques\n51200 Épernay", "Date de naissance", "Ville de naissance");

        Assert.False(matches[1].IsConfident);
    }

    [Fact]
    public async Task MatchAll_LetterAAwayFromABirth_StillAsksForTheRecipientOfAMessage()
    {
        var matches = await FillAsync("Kevin Roussel, né le 19/11/1992 à Épernay\nkevin@roussel-famille.fr", "à", "Objet");

        AssertFills(matches[0], "kevin@roussel-famille.fr");
    }

    [Theory]
    [InlineData("IDCC", "1486")]
    [InlineData("Identifiant créancier SEPA (ICS)", "FR44ZZZ123456")]
    [InlineData("Date de signature", "10/12/2026")]
    [InlineData("(E) Numéro d'identification du véhicule", "VF1RJA00468123457")]
    [InlineData("(D.1 Marque)", "Renault")]
    public async Task MatchAll_CodesAndAcronyms_FindTheValueTheyName(string label, string expected)
    {
        const string Text = "Atelier Vitrail SAS, ICS FR44ZZZ123456\nAtelier Vitrail SAS, IDCC 1486.\nMandat signé le 10/12/2026, entretien le 26/11/2026\nN° d'identification (VIN) : VF1RJA00468123457\nMarque : Renault";

        AssertFills(Assert.Single(await FillAsync(Text, label)), expected);
    }

    [Theory]
    [InlineData("Donateur : M. Philippe Gaillard\nAdresse : 31 rue des Moissons, 51200 Épernay", true)]
    [InlineData("Donateur : M. Philippe Gaillard\nAdresse de facturation : 31 rue des Moissons, 51200 Épernay", false)]
    [InlineData("Donateur : M. Philippe Gaillard\nTrésorière : Mme Claire Fontaine\nAdresse : 31 rue des Moissons, 51200 Épernay", false)]
    public void MatchAll_TwoAddresses_TakesTheOneWrittenUnderThePersonOfTheForm(string donor, bool isFilled)
    {
        var matches = MatchAddress(donor, "Nom", "Prénoms", "Code postal", "Commune");

        Assert.Equal(isFilled, matches[2].IsConfident);
        Assert.Equal(isFilled, matches[3].IsConfident);
        if (isFilled)
        {
            AssertFills(matches[2], "51200");
            AssertFills(matches[3], "Épernay");
        }
    }

    [Theory]
    [InlineData("Nom", "Prénoms", "Code postal de livraison", "Commune de livraison")]
    [InlineData("Nom", "Prénoms", "Employeur", "Code postal", "Commune")]
    [InlineData("Téléphone", "Code postal", "Commune")]
    public void MatchAll_TwoAddresses_FormThatMayAskAnotherPlace_LeavesThemToTheUser(params string[] labels)
    {
        var matches = MatchAddress("Donateur : M. Philippe Gaillard\nAdresse : 31 rue des Moissons, 51200 Épernay", labels);

        Assert.False(matches[^2].IsConfident);
        Assert.False(matches[^1].IsConfident);
    }

    [Theory]
    [InlineData("8. Collecteur-transporteur", "Transports Maillard SAS")]
    [InlineData("Bordereau de suivi", null)]
    public void MatchAll_NameNextToACompanyNumber_NeverTakesThePersonToContact(string title, string? expected)
    {
        var fields = new[] { TestFields.Text("siren", "N° SIREN"), TestFields.Text("nom", "NOM"), TestFields.Text("contact", "Personne à contacter") };
        var candidates = Segmented("Producteur : Imprimerie Desrousseaux SARL, 18 rue du Port, 51000 Châlons-en-Champagne\nTransporteur : Transports Maillard SAS, 7 avenue de l'Yser, 51100 Reims\nContact : Karim Belaïd, 03 26 48 71 95");
        var matches = FormMatcher.MatchAll(fields, candidates, global::PasteFlow.Core.Reference.ReferenceData.Shared, MatchingOptions.Balanced, fields, new PageContext { Title = title });

        Assert.Equal(expected, matches[1].IsConfident ? matches[1].Candidate?.Value : null);
    }

    private static IReadOnlyList<FieldMatch> MatchAddress(string person, params string[] labels)
    {
        var fields = labels.Select((label, index) => TestFields.Text($"champ{index}", label)).ToArray();
        var candidates = TextSegmenter.Segment("Association Les Amis du Vitrail\n4 place Royale, 51100 Reims\n\n" + person)
            .Select(piece => Candidate(piece.Value, piece.Kind, piece.Label) with { AddressPerson = piece.AddressPerson, BornPerson = piece.BornPerson })
            .ToArray();
        return FormMatcher.MatchAll(fields, candidates);
    }

    private static Candidate FromHistory(string value, CandidateKind kind, string label)
    {
        return Candidate(value, kind, label) with { SourceName = "Historique", SourceRank = 0, IsFromHistory = true };
    }

    private static Candidate[] Person(string fullName, string firstName, string lastName)
    {
        return new[]
        {
            Candidate(fullName, CandidateKind.FullName, string.Empty),
            Candidate(firstName, CandidateKind.FirstName, string.Empty),
            Candidate(lastName, CandidateKind.LastName, string.Empty),
        };
    }

    private static Candidate Candidate(string value, CandidateKind kind, string label)
    {
        return new Candidate { Value = value, Kind = kind, Label = label, SourceName = "Gmail", SourceRank = 1 };
    }

    private static IReadOnlyList<FieldMatch> MatchSale(string title)
    {
        return MatchSale(new PageContext { Title = title });
    }

    private static IReadOnlyList<FieldMatch> MatchSale(PageContext page)
    {
        var fields = new[] { TestFields.Text("usage", "Nom d'usage"), TestFields.Text("prenom", "Prénom") };
        var candidates = Segmented("Acheteuse : Mme Sophie Garnier, née Lefort\nMail : sophie.garnier@garnier-famille.fr\n\nVendeur : Marc Dubreuil, 3 allée des Tilleuls, 51100 Reims")
            .Concat(Person("Sophie Garnier", "Sophie", "Garnier").Select(candidate => candidate with { Label = "Acheteuse" }))
            .Concat(Person("Marc Dubreuil", "Marc", "Dubreuil").Select(candidate => candidate with { Label = "Vendeur" }))
            .ToArray();
        return FormMatcher.MatchAll(fields, candidates, global::PasteFlow.Core.Reference.ReferenceData.Shared, MatchingOptions.Balanced, fields, page);
    }

    private static Candidate[] Segmented(string text)
    {
        return TextSegmenter.Segment(text).Select(piece => Candidate(piece.Value, piece.Kind, piece.Label)).ToArray();
    }

    private static void AssertFills(FieldMatch match, string expectedValue)
    {
        Assert.True(match.IsConfident, $"Not confident, score {match.Score}");
        Assert.Equal(expectedValue, match.Candidate?.Value);
    }

    private static async Task<IReadOnlyList<FieldMatch>> FillAsync(string text, params string[] labels)
    {
        var fields = labels.Select((label, index) => TestFields.Text($"f{index}", label)).ToArray();
        return FormMatcher.MatchAll(fields, await FromScreen(text), global::PasteFlow.Core.Reference.ReferenceData.Shared, MatchingOptions.Balanced, fields, new PageContext());
    }

    private static async Task<IReadOnlyList<Candidate>> FromScreen(string text)
    {
        var reader = new FakeWindowTextReader { Windows = new[] { new global::PasteFlow.Core.Screen.WindowText { Title = "Notes", Text = text, Rank = 1 } } };
        return await new ScreenCandidateSource(reader).GetCandidatesAsync(CancellationToken.None);
    }
}
