using Autodesk.Revit.DB;

namespace DigyVerif.Revit;

/// <summary>Export IFC avec les réglages du guide d'export de DigyVerif.</summary>
internal static class ExportIfc
{
    /// <summary>Écrit la maquette dans le dossier et rend le chemin du fichier.</summary>
    public static string Exporter(Document document, string dossier)
    {
        if (document.IsReadOnly) throw new InvalidOperationException("Cette maquette est ouverte en lecture seule : Revit ne peut pas l’exporter en IFC.");

        var nom = NomDeFichier(document.Title);
        // Revit demande une transaction ouverte. Elle est annulée ensuite : la maquette ne change pas.
        using var transaction = new Transaction(document, "Export IFC pour DigyVerif");
        if (transaction.Start() != TransactionStatus.Started) throw new InvalidOperationException("Revit est occupé. Terminez la commande en cours, puis réessayez.");
        bool reussi;
        try
        {
            reussi = document.Export(dossier, nom, Options());
        }
        catch (Autodesk.Revit.Exceptions.ApplicationException e)
        {
            throw new InvalidOperationException($"Revit n’a pas pu exporter la maquette : {e.Message}", e);
        }
        finally
        {
            transaction.RollBack();
        }
        return (reussi ? Directory.EnumerateFiles(dossier, "*.ifc").FirstOrDefault() : null)
            ?? throw new InvalidOperationException("Revit n’a pas pu exporter la maquette. Essayez Fichier > Exporter > IFC pour voir le détail.");
    }

    private static IFCExportOptions Options()
    {
        var options = new IFCExportOptions
        {
            FileVersion = IFCVersion.IFC4RV, // IFC4 - Vue de référence
            SpaceBoundaryLevel = 1, // Limites d'espaces : 1er niveau
            ExportBaseQuantities = true,
            FilterViewId = ElementId.InvalidElementId, // toute la maquette, pas seulement la vue active
        };
        // Noms lus par l'exporteur IFC d'Autodesk. Il lit aussi les quantités ici, et non la seule propriété ci-dessus.
        foreach (var nom in (string[])["ExportInternalRevitPropertySets", "ExportIFCCommonPropertySets", "ExportBaseQuantities"])
            options.AddOption(nom, bool.TrueString);
        return options;
    }

    private static string NomDeFichier(string titre)
    {
        if (titre.EndsWith(".rvt", StringComparison.OrdinalIgnoreCase)) titre = titre[..^4];
        var propre = string.Concat(titre.Split(Path.GetInvalidFileNameChars())).Trim().TrimEnd('.');
        return $"{(propre.Length == 0 ? "maquette" : propre[..Math.Min(propre.Length, 120)])}.ifc";
    }
}
