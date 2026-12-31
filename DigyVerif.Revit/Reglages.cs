using System.Text;
using System.Text.Json;

namespace DigyVerif.Revit;

/// <summary>Protège un secret pour la personne connectée à Windows, et pour elle seule.</summary>
public interface ICoffre
{
    byte[] Fermer(byte[] clair);
    byte[] Ouvrir(byte[] ferme);
}

/// <summary>Ce que le complément retient d'une fois sur l'autre. Le jeton est chiffré avant d'être écrit.</summary>
public sealed class Reglages
{
    public const string AdresseParDefaut = "http://localhost:8420";

    private sealed record Fichier(string? Adresse, string? Jeton, Dictionary<string, int>? Projets);

    private readonly string _chemin;
    private readonly ICoffre _coffre;
    private readonly Dictionary<string, int> _projets = [];

    public string Adresse { get; private set; } = AdresseParDefaut;
    public string? Jeton { get; private set; }

    public static string CheminParDefaut =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "DigyVerif", "revit.json");

    public Reglages(string chemin, ICoffre coffre)
    {
        (_chemin, _coffre) = (chemin, coffre);
        try
        {
            if (JsonSerializer.Deserialize<Fichier>(File.ReadAllText(chemin)) is not { } lu) return;
            Adresse = lu.Adresse ?? AdresseParDefaut;
            _projets = lu.Projets ?? [];
            if (lu.Jeton is { } j) Jeton = Encoding.UTF8.GetString(coffre.Ouvrir(Convert.FromBase64String(j)));
        }
        catch (Exception)
        {
            // Pas de fichier, fichier abîmé ou copié d'un autre compte : on redemande le jeton.
        }
    }

    public void Connecter(string adresse, string jeton)
    {
        if (adresse != Adresse) _projets.Clear(); // les numéros de projet n'ont de sens que sur un serveur
        (Adresse, Jeton) = (adresse, jeton);
        Ecrire();
    }

    public void OublierJeton()
    {
        Jeton = null;
        Ecrire();
    }

    /// <summary>Dernier projet choisi pour cette maquette Revit.</summary>
    public int? ProjetDe(string maquette) => _projets.TryGetValue(maquette, out var id) ? id : null;

    public void Retenir(string maquette, int projet)
    {
        _projets[maquette] = projet;
        Ecrire();
    }

    private void Ecrire()
    {
        var jeton = Jeton is null ? null : Convert.ToBase64String(_coffre.Fermer(Encoding.UTF8.GetBytes(Jeton)));
        Directory.CreateDirectory(Path.GetDirectoryName(_chemin)!);
        var provisoire = _chemin + ".tmp";
        File.WriteAllText(provisoire, JsonSerializer.Serialize(new Fichier(Adresse, jeton, _projets)));
        File.Move(provisoire, _chemin, overwrite: true); // jamais de fichier à moitié écrit
    }
}
