using System.Windows.Media.Imaging;
using Autodesk.Revit.UI;

namespace DigyVerif.Revit;

/// <summary>Point d'entrée : Revit l'appelle à son démarrage. Ajoute le bouton dans l'onglet Compléments.</summary>
public sealed class Complement : IExternalApplication
{
    private PushButton? _bouton;

    public Result OnStartup(UIControlledApplication application)
    {
        var donnees = new PushButtonData("DigyVerif.Envoyer", "Envoyer vers\nDigyVerif", typeof(Complement).Assembly.Location, typeof(Commande).FullName!)
        {
            AvailabilityClassName = typeof(MaquetteOuverteSeulement).FullName!,
            ToolTip = "Exporte la maquette en IFC et l’envoie au projet DigyVerif de votre choix.",
            LongDescription = "La maquette Revit n’est pas modifiée. Dans DigyVerif, elle devient une nouvelle version du projet.",
        };
        _bouton = (PushButton)application.CreateRibbonPanel("DigyVerif").AddItem(donnees);
        Dessiner();
        application.ThemeChanged += (_, _) => Dessiner();
        return Result.Succeeded;
    }

    public Result OnShutdown(UIControlledApplication application) => Result.Succeeded;

    private void Dessiner()
    {
        if (_bouton is null) return;
        var theme = UIThemeManager.CurrentTheme == UITheme.Dark ? "sombre" : "clair";
        _bouton.LargeImage = Lire($"icone-{theme}-32.png");
        _bouton.Image = Lire($"icone-{theme}-16.png");
    }

    private static BitmapFrame Lire(string nom)
    {
        using var flux = typeof(Complement).Assembly.GetManifestResourceStream(nom)!;
        return BitmapFrame.Create(flux, BitmapCreateOptions.None, BitmapCacheOption.OnLoad);
    }
}
