# PasteFlow

Outil Windows de remplissage de formulaires sans souris : on se place dans un formulaire, on appuie sur **Ctrl+Alt+V**, et l'outil remplit les champs avec les informations affichées à l'écran.

> « PasteFlow » est un nom de travail, il pourra changer.

## Auteur

- Antoine Barthélémy

## État d'avancement

Prototype complet (étapes 1 à 14) : l'application tourne en arrière-plan (icône près de l'horloge). Ctrl+Alt+V lit les champs du formulaire de la fenêtre active et le texte des fenêtres visibles (active et 3 juste derrière). Il y reconnaît les valeurs utiles (e-mails, téléphones, dates, montants, IBAN, références, noms, villes, pays, entreprises), puis remplit les champs dont la valeur est sûre, au format attendu par le champ. Les listes, boutons radio et cases à cocher ne sont choisis que quand l'écran nomme clairement une option (une case n'est cochée que sur un « oui »). Les champs incertains sont encadrés en orange, avec des propositions. Les champs remplis d'un formulaire ouvert derrière sont repris sous la même étiquette (copie de formulaire à formulaire). Les champs déjà remplis sont laissés intacts, sauf si l'on appuie une 2e fois sur Ctrl+Alt+V dans les 8 secondes. Les mots de passe ne sont jamais touchés, et Ctrl+Alt+Z annule le remplissage.

Feuille de route :

1. [x] Squelette : icône, raccourci global, notification
2. [x] Lire le formulaire de la fenêtre active (UI Automation)
3. [x] Écrire une valeur dans un champ
4. [x] Lire le texte des fenêtres visibles et des fenêtres juste derrière
5. [x] Découper le texte en unités de sens : e-mails, téléphones, dates, montants, IBAN, références, avec leur libellé (règles)
6. [x] Associer champs et candidats, remplir le formulaire
7. [x] Interface : annulation globale, surlignage des champs à vérifier, récapitulatif, propositions au focus d'un champ à vérifier
8. [x] Reconnaître noms, prénoms, villes, pays et entreprises grâce aux listes officielles (INSEE, La Poste), vérifier code postal et ville
9. [x] Historique chiffré (DPAPI) et apprentissage : une valeur utilisée deux fois dans un même type de champ est reprise quand l'écran ne dit rien
10. [x] Finitions : valeurs écrites au format du champ (dates, téléphones, IBAN, montants), paramètres (prudence, apprentissage, démarrage avec Windows)
11. [x] OCR de secours : une fenêtre qui ne donne pas son texte (image, PDF scanné, bureau à distance) est lue à l'image, ses valeurs sont seulement proposées
12. [x] Copie de formulaire à formulaire (champs remplis des fenêtres derrière, avec leur étiquette) et 2e appui qui remplace les valeurs déjà présentes
13. [x] Liens entre les valeurs : chaque valeur est rattachée à la personne ou l'entreprise qu'elle concerne, et ce qui est déjà écrit dans la fenêtre remplie départage les valeurs du même type (« Bonjour Léa » : l'e-mail de Léa). Les champs « À », « Cc » et « Destinataires » attendent un e-mail
14. [x] Coller n'importe où : hors formulaire (message, document, discussion), Ctrl+Alt+V colle au curseur la valeur désignée par les mots juste avant (« son téléphone : »), sinon ouvre une liste sous le curseur avec les 5 valeurs les plus probables et une recherche dans les fenêtres, coupée au bout des mots (Tab : phrase, ligne, liste entière à puces ou numérotée, élément de la page tel que l'écran le montre (une carte, un encadré), page entière ; Ctrl+Maj+flèches : mot par mot) ; un long passage se colle d'un coup par le presse-papier, jamais lettre par lettre
15. [x] Fiche perso et connexions : une fiche unique, chiffrée sur le PC (« Ma fiche… » dans le menu de l'icône), qui remplit les champs qui parlent de l'utilisateur (« Votre e-mail », page « Créer un compte ») et jamais ceux d'un autre (« E-mail du contact », page « Nouveau client ») ; en cas de doute avec l'écran, champ vide et les deux valeurs proposées. Plusieurs e-mails : celui utilisé sur le site, sinon le plus utilisé. Le sensible (IBAN, n° de sécu…) est reconnu à sa clé, jamais affiché en entier, et protégé par Windows Hello (30 min, reverrouillé au verrouillage du PC). La fiche apprend de ce que l'utilisateur remplit (deux fois, avec « Annuler »), démarre avec le compte Windows et l'identité Bitwarden, s'exporte avec un mot de passe. Pages de connexion : identifiant et mot de passe demandés à Bitwarden (même site que la barre d'adresse, liste de choix dans les applications), jamais stockés
16. [x] Tout au clavier : chaque champ laissé à vérifier dit pourquoi (« 51500 ne correspond pas à Reims selon La Poste ») dans sa bulle et dans le récapitulatif ; Ctrl+Alt+P ouvre le menu de PasteFlow (une lettre par action)
17. [x] Liens : l'adresse cachée derrière un lien, ou celle d'une page ouverte derrière, va seulement là où un lien est attendu (« Lien de la vidéo », « le lien : ») ; dans la liste de Ctrl+Alt+V, chercher le texte d'un lien propose aussi son adresse
18. [x] Extension Chrome/Edge (dossier `extension`) : à l'appui du raccourci, PasteFlow lit aussi les 5 onglets consultés le plus récemment, même cachés derrière un autre onglet, avec ce qui est tapé dans leurs champs (jamais les mots de passe ni les cartes)
19. [x] Installateur sans droits administrateur et mises à jour automatiques
20. [x] Interface : un seul style pour toutes les fenêtres et popups (ivoire chaud et terre cuite, titres en serif, cartes arrondies, touches dessinées), clair ou sombre comme Windows ; menu en palette de commandes, ouvert par un clic sur l'icône ou Ctrl+Alt+P
21. [x] Presse-papier : chaque valeur collée au curseur par Ctrl+Alt+V est aussi copiée, comme une copie faite à la main : Ctrl+V la recolle et l'historique Win+V la garde (une valeur sensible, comme un IBAN, reste hors de l'historique et de la synchronisation)
22. [ ] Plus tard : choix des raccourcis

Les informations à coller viennent de **sources** interchangeables (interface commune posée à l'étape 4). Sources prévues :

| Source | Quand |
|---|---|
| Texte affiché à l'écran | Étape 4 |
| Fiche de l'utilisateur (identité, adresse, liens, études, infos sensibles) | Étape 15 |
| Historique des remplissages (chiffré, effaçable depuis le menu de l'icône) | Étape 9 |
| Gestionnaire de mots de passe (Bitwarden, via son CLI) | Étape 15 |

L'auto-remplissage de Chrome n'est pas une source envisagée : ses données sont chiffrées pour qu'aucun logiciel extérieur ne puisse les lire.

### Données de référence

L'outil reconnaît les noms, villes et pays grâce à des listes officielles, intégrées à l'application (270 Ko compressés) :

| Liste | Source | Licence |
|---|---|---|
| Prénoms donnés au moins 500 fois depuis 1900 | [Fichier des prénoms, INSEE](https://www.insee.fr/fr/statistiques/8595130) | Licence Ouverte 2.0 |
| Codes postaux et communes | [Base officielle des codes postaux, La Poste](https://www.data.gouv.fr/fr/datasets/base-officielle-des-codes-postaux/) | Licence Ouverte 2.0 |
| Pays en français et en anglais | [umpirsky/country-list](https://github.com/umpirsky/country-list) | MIT |

Pour les mettre à jour (une fois par an) : lancer le workflow « Reference data » dans l'onglet Actions de GitHub. Il pousse les nouvelles listes sur la branche `reference-data`, à relire puis à reporter dans `main`.

## Installation / Configuration

### Prérequis

- Windows 10 ou 11
- [SDK .NET 10](https://dotnet.microsoft.com/download/dotnet/10.0) (version fixée dans `global.json`)
- Git
- Un IDE : JetBrains Rider ou Visual Studio 2026 (support des solutions `.slnx`)

### Installer PasteFlow (utilisateur)

Télécharger `PasteFlow.App-win-Setup.exe` depuis le dépôt des versions ([pasteflow-releases](https://github.com/AntoineBarthelemy/pasteflow-releases/releases)) et le lancer : PasteFlow s'installe pour l'utilisateur, sans droits administrateur, dans `%LOCALAPPDATA%\PasteFlow.App`. Le programme n'est pas encore signé : Windows affiche « Windows a protégé votre ordinateur », cliquer sur « Informations complémentaires » puis « Exécuter quand même ». Les nouvelles versions sont cherchées une minute après le lancement puis toutes les heures, se téléchargent seules et s'installent au lancement suivant (ou tout de suite : Ctrl+Alt+P puis U). Ctrl+Alt+P puis U cherche aussi une version tout de suite. Lancé depuis le code (`dotnet run`), PasteFlow ne se met jamais à jour : `git pull` suffit. La fiche, l'historique et les réglages restent dans `%LOCALAPPDATA%\PasteFlow`, même après une désinstallation.

Pour publier une version : pousser un tag `vX.Y.Z` (ou lancer le workflow « Release » dans l'onglet Actions). Le workflow construit l'installateur ; avec le secret `RELEASES_TOKEN` (jeton GitHub qui peut écrire sur `pasteflow-releases`), il le publie sur le dépôt des versions, sinon il le garde comme fichier du workflow.

### Extension Chrome et Edge (facultatif)

Voir `extension/README.md` : lancer PasteFlow une fois, puis charger le dossier `extension` en mode développeur dans `chrome://extensions` ou `edge://extensions`.

### Récupérer et lancer le projet

```shell
git clone https://github.com/AntoineBarthelemy/pasteflow.git
cd pasteflow
dotnet build
dotnet run --project src/PasteFlow.App
```

Le premier `dotnet build` restaure les outils .NET locaux et installe automatiquement les hooks Git (Husky.Net). Rien d'autre à configurer.

Raccourcis :

| Raccourci | Action |
|---|---|
| Ctrl+Alt+V | Remplit le formulaire de la fenêtre active |
| Ctrl+Alt+V hors formulaire | Colle au curseur, ou ouvre la liste : 1 à 5 ou flèches + Entrée, lettres pour chercher, Tab pour la phrase, la ligne, toute la liste à puces ou numérotée, l'élément de la page (une carte, un encadré) ou toute la page, Ctrl+Maj+flèches pour ajuster, Échap pour annuler. La valeur collée reste aussi dans le presse-papier (Ctrl+V, Win+V) |
| Ctrl+Alt+V (2e appui en moins de 8 s) | Remplace aussi les champs déjà remplis, quand la valeur trouvée est sûre |
| Ctrl+Alt+Z | Annule le dernier remplissage : vide les champs remplis par l'outil et remet les valeurs remplacées, sauf les champs modifiés depuis |
| Ctrl+Maj+1, 2, 3 | Dans un champ encadré en orange, choisit une des valeurs proposées (actif seulement quand la bulle est affichée) |
| Ctrl+Alt+P | Ouvre le menu de PasteFlow au clavier : F Ma fiche, A annuler le dernier ajout à la fiche, B Bitwarden, P Paramètres, S signaler le dernier collage (copie un relevé à coller dans un message), H effacer l'historique, U mise à jour, J journal des erreurs, Q Quitter |

Clic sur l'icône près de l'horloge (ou Ctrl+Alt+P) : le même menu, une lettre par action. « Ma fiche… » (voir, corriger, exporter ou importer ses infos), « Déverrouiller Bitwarden… », « Paramètres… » (prudence, apprentissage, démarrage avec Windows), « Effacer l'historique… » (avec confirmation), « Quitter ».

Une erreur imprévue ne ferme pas PasteFlow : elle est gardée dans `%LOCALAPPDATA%\PasteFlow\erreurs.log` (type et endroit de l'erreur, jamais une valeur lue). La notification qui l'annonce a deux boutons, « Ouvrir le journal » (dans le Bloc-notes) et « Copier les dernières erreurs » ; le menu l'ouvre aussi (Ctrl+Alt+P puis J).

Signaler un collage raté : juste après le raccourci, Ctrl+Alt+P puis S copie un relevé du dernier geste (logiciel, fenêtre, fenêtres lues, valeurs écrites, champs laissés vides et pourquoi), à coller avec Ctrl+V dans un message. Rien n'est envoyé : on le colle soi-même là où on veut. Les valeurs sensibles (IBAN, numéro de sécurité sociale, carte, mot de passe) y sont masquées, et le relevé reste hors de l'historique Win+V. Reste à compléter la dernière ligne, « Ce qui n'a pas marché ».

Le style de l'interface est dans `src/PasteFlow.App/Design` (palette, polices, styles des contrôles, briques communes) ; l'icône est dessinée par `tools/icon/make_icon.py`. Pour voir toutes les fenêtres sans Windows : workflow « Snapshots » (onglet Actions, Run workflow), qui les dessine en clair et en sombre.

Pages de connexion avec Bitwarden (facultatif) : installer une fois l'outil en ligne de commande (`winget install Bitwarden.CLI`, ou `npm install -g @bitwarden/cli`), puis `bw login` dans un terminal. Au lancement, PasteFlow demande le mot de passe maître (il va directement à Bitwarden et n'est jamais gardé) ; ensuite Windows Hello est demandé avant chaque mot de passe, une fois par demi-heure. Une fois le coffre déverrouillé, PasteFlow lance le service local de Bitwarden (`bw serve`, joignable seulement depuis ce PC) pour obtenir chaque mot de passe en quelques dizaines de millisecondes ; il est arrêté au verrouillage et à la fermeture de PasteFlow. Contrepartie : tant qu'il tourne, un autre programme de ce PC pourrait lire le coffre.

## Terrain d'essai

`terrain-essai/index.html` rassemble tous les cas (formulaires, formats, noms, pièges, champs protégés, deux fenêtres, image, mémoire, coller n'importe où). Ouvre-le dans le navigateur, choisis un scénario, appuie sur Ctrl+Alt+V puis sur Vérifier. Les mêmes scénarios (`terrain-essai/scenarios.json`) sont tous rejoués automatiquement à chaque push : par le cœur (`TestBenchScenarioTests`) et dans un vrai navigateur Edge (`BrowserBenchTests`), avec la vraie lecture de l'écran, l'OCR pour l'image et l'écriture dans les champs. Seule la frappe au clavier réelle n'y est pas jouée (pas d'écran actif sur la machine de test) : elle est couverte par les tests unitaires. Après un changement de scénario : `python terrain-essai/build.py`.

## Structure

| Dossier | Rôle |
|---|---|
| `src/PasteFlow.Core` | Logique métier, sans dépendance à Windows, entièrement testable |
| `src/PasteFlow.App` | Application Windows : icône, raccourci global (API Win32), notifications |
| `extension` | Extension Chrome/Edge qui donne à PasteFlow les onglets récents |
| `tests/PasteFlow.Core.Tests` | Tests unitaires (xUnit) de la logique métier |
| `tools/PasteFlow.DataBuilder` | Outil qui construit les listes de référence à partir des données officielles |
| `tests/PasteFlow.App.Tests` | Tests d'intégration Windows : un vrai formulaire de test est affiché, puis lu et rempli via UI Automation |

Le cœur ne connaît que des interfaces (`IHotkeyListener`, `IUserNotifier`). Les implémentations Windows sont dans `PasteFlow.App`, ce qui permet de tester le cœur avec de faux objets (dossier `Fakes`).

## Qualité de code

### Conventions

- Code, commentaires et messages de commit **en anglais**. Interface utilisateur et `README.md` en français.
- Champs privés en `_camelCase`, constantes en `PascalCase`, une classe par fichier.
- Messages de commit au format [Commits Conventionnels](https://www.conventionalcommits.org/fr/v1.0.0/) : `type(portée): sujet`, sans point final.
  Types autorisés : `build`, `ci`, `chore`, `docs`, `feat`, `fix`, `perf`, `refactor`, `revert`, `style`, `test`. La portée est libre (`core`, `app`, ...).

### Outils

| Outil | Rôle | Configuration |
|---|---|---|
| `dotnet format` | Style et mise en forme du code | `.editorconfig` |
| Analyseurs .NET (mode *recommended*) | Analyse statique : bugs, performances, sécurité | `Directory.Build.props` |
| StyleCop.Analyzers | Règles de style, ordre des membres, documentation XML | `stylecop.json`, `.editorconfig` |
| Compilateur | Nullabilité activée, **tout avertissement fait échouer la compilation** | `Directory.Build.props` |
| xUnit | Tests unitaires et d'intégration Windows | `tests/` |
| Husky.Net | Contrôles automatiques avant chaque commit | `.husky/` |

Les versions des paquets NuGet sont centralisées dans `Directory.Packages.props`.

### Commandes

| Commande | Rôle |
|---|---|
| `dotnet build` | Compile avec tous les analyseurs |
| `dotnet test` | Lance les tests |
| `dotnet format --verify-no-changes` | Vérifie la mise en forme |
| `dotnet format` | Corrige la mise en forme |
| `dotnet husky run --group pre-commit` | Lance tous les contrôles du pré-commit |
| `dotnet husky run --name format-fix` | Corrige la mise en forme via Husky |

### Contrôles automatiques avant commit

À chaque `git commit`, Husky.Net lance :

1. **format-check** : mise en forme des fichiers C# indexés
2. **forbidden-patterns** : refuse les restes de débogage (`Console.WriteLine(`, `Debug.WriteLine(`, `Debugger.Break(`, ...)
3. **build** : compilation avec analyseurs, avertissements bloquants
4. **test** : tests unitaires
5. **commit-message-linter** : format du message de commit

Si un contrôle échoue, le commit est refusé.

## Intégration continue

GitHub Actions (`.github/workflows/ci.yml`), à chaque push sur `main` et à chaque pull request, sur Windows :

- vérification de la mise en forme
- compilation Release avec analyseurs
- tests unitaires et d'intégration Windows avec couverture de code, nombre de tests affiché, résultats conservés en cas d'échec
- vérification des messages de commit des pull requests

Dependabot propose chaque semaine la mise à jour des paquets NuGet et des actions GitHub.

## Licence

Copyright (c) 2026 Antoine Barthélémy. Tous droits réservés. All rights reserved.
Aucune licence libre : le code est visible, mais il est interdit de le reprendre, de le copier ou de le redistribuer sans autorisation écrite.
