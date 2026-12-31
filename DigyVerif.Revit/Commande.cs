using System.Windows.Interop;
using Autodesk.Revit.Attributes;
using Autodesk.Revit.DB;
using Autodesk.Revit.UI;

namespace DigyVerif.Revit;

/// <summary>Bouton « Envoyer vers DigyVerif ».</summary>
[Transaction(TransactionMode.Manual)]
public sealed class Commande : IExternalCommand
{
    public Result Execute(ExternalCommandData commande, ref string message, ElementSet elements)
    {
        var document = commande.Application.ActiveUIDocument.Document;
        var maquette = new MaquetteOuverte(document.Title, document.CreationGUID.ToString(), dossier => ExportIfc.Exporter(document, dossier));
        var fenetre = new Fenetre(maquette);
        _ = new WindowInteropHelper(fenetre) { Owner = commande.Application.MainWindowHandle };
        fenetre.ShowDialog(); // la fenêtre reste dans la commande : Revit autorise donc l'export
        return fenetre.MaquetteEnvoyee ? Result.Succeeded : Result.Cancelled;
    }
}

/// <summary>Le bouton est grisé sans maquette ouverte, et dans l'éditeur de familles.</summary>
public sealed class MaquetteOuverteSeulement : IExternalCommandAvailability
{
    public bool IsCommandAvailable(UIApplication application, CategorySet choisies) => application.ActiveUIDocument?.Document is { IsFamilyDocument: false };
}
