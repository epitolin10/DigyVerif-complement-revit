# DigyVerif pour Revit

Un bouton « Envoyer vers DigyVerif » dans Revit. Il exporte la maquette ouverte en IFC et l'envoie au projet choisi dans DigyVerif, une application web de contrôle de maquettes numériques avant travaux.

*English summary: a Revit add-in that exports the open model to IFC and uploads it to a DigyVerif server chosen by the user. See [Code signing policy](#code-signing-policy).*

**État : version préliminaire (0.9).** La connexion et l'envoi sont essayés automatiquement. Le bouton, la fenêtre et l'export IFC compilent, mais n'ont pas encore été essayés dans Revit.

## Ce qu'il fait

1. Il ajoute un bouton dans l'onglet **Compléments** de Revit 2025, 2026 et 2027.
2. À la première utilisation, il demande l'adresse de votre DigyVerif et un jeton d'accès.
3. Il affiche vos projets, exporte la maquette en IFC4 et l'envoie comme nouvelle version du projet choisi.

La maquette Revit n'est pas modifiée. Les maquettes liées ne partent pas : envoyez-les à part.

DigyVerif est une application séparée, qui n'est pas dans ce dépôt. Le complément n'utilise que quatre adresses de son serveur, qu'un autre logiciel peut aussi proposer :

| Demande | Rôle |
|---|---|
| `GET /api/etat` | Vérifier que l'adresse est bien celle d'un DigyVerif, avant d'envoyer le jeton |
| `GET /api/moi` | Afficher le nom de la personne connectée |
| `GET /api/projets` | Lister les projets |
| `POST /api/projets/{id}/maquettes` | Envoyer le fichier IFC |

## Installer

1. Téléchargez le fichier `.zip` de la dernière [version publiée](https://github.com/epitolin10/DigyVerif-complement-revit/releases) et décompressez-le.
2. Fermez Revit, puis lancez `installer.cmd`. Aucun droit d'administration n'est nécessaire.
3. Ouvrez Revit. Il demande si vous faites confiance au complément.

Le script copie deux fichiers par version de Revit dans `%APPDATA%\Autodesk\Revit\Addins`. Il ne change aucun autre réglage.

Le contrôle intelligent des applications de Windows 11 bloque les versions non signées. Ne le contournez pas : attendez une version signée, ou exportez l'IFC à la main.

## Désinstaller

Fermez Revit, puis lancez `installer.cmd /retirer`. Le script efface le complément, l'adresse et le jeton enregistrés. Supprimez aussi le jeton dans DigyVerif, écran « Mon compte ».

## Confidentialité

This program will not transfer any information to other networked systems unless specifically requested by the user or the person installing or operating it.

- Le complément ne contacte que l'adresse DigyVerif que vous avez saisie, quand vous ouvrez sa fenêtre ou cliquez sur un bouton.
- Il envoie votre jeton d'accès et la maquette exportée en IFC. Il ne contient ni mesure d'audience, ni mise à jour automatique.
- Le jeton est enregistré sur votre poste, chiffré par Windows pour votre seul compte.

## Code signing policy

*Cette partie est en anglais, car SignPath Foundation la relit.*

**Releases are not signed yet.** This project is applying to SignPath Foundation for code signing. Once accepted, signed releases will carry this notice:

> Free code signing provided by [SignPath.io](https://signpath.io), certificate by [SignPath Foundation](https://signpath.org)

- Committers and reviewers: [epitolin10](https://github.com/epitolin10)
- Approvers: [epitolin10](https://github.com/epitolin10)
- Release files are built by [GitHub Actions](.github/workflows/construire.yml) from the source code in this repository. Every signing request will be approved manually.
- Privacy policy: [Confidentialité](#confidentialité). This program will not transfer any information to other networked systems unless specifically requested by the user or the person installing or operating it. It only contacts the DigyVerif server address entered by the user.
- Uninstall: close Revit, then run `installer.cmd /retirer`.

## Construire

Il faut le [SDK .NET 10](https://dotnet.microsoft.com/download).

- `construire.cmd` construit le complément pour chaque Revit installé sur le poste.
- Sans Revit : `dotnet build DigyVerif.Revit -c Release -p:RevitVersion=2027`. L'API de Revit vient alors des paquets [Nice3point.Revit.Api](https://github.com/Nice3point/RevitApi). Elle sert à compiler et n'est jamais distribuée avec le complément.
- Essais de la connexion et de l'envoi, sans Revit : `dotnet run --project essais`

## Licence

[MIT](LICENSE). Les polices [Sora](DigyVerif.Revit/polices/OFL-sora.txt) et [DM Sans](DigyVerif.Revit/polices/OFL-dmsans.txt) sont sous licence SIL Open Font 1.1.

Revit est une marque d'Autodesk. Ce projet n'est ni édité ni approuvé par Autodesk.
