using System.ComponentModel;
using System.Runtime.CompilerServices;

namespace DigyVerif.Revit;

/// <summary>Maquette ouverte dans Revit. Exporter écrit un fichier IFC dans le dossier donné et rend son chemin.</summary>
public sealed record MaquetteOuverte(string Nom, string Cle, Func<string, string> Exporter);

public enum Etape { Connexion, Choix, Travail, Fin }

/// <summary>Déroulé de l'envoi : se connecter, choisir le projet, exporter, envoyer. La fenêtre ne fait qu'afficher cet objet.</summary>
public sealed class Envoi : INotifyPropertyChanged, IDisposable
{
    private readonly MaquetteOuverte _maquette;
    private readonly Reglages _reglages;
    private readonly Func<Task> _respirer;
    private Serveur? _serveur;
    private CancellationTokenSource? _arret;
    private Version? _envoyee;

    private Etape _etape;
    private string _adresse;
    private string? _erreur, _personne, _message;
    private IReadOnlyList<Projet> _projets = [];
    private Projet? _projet;
    private bool _occupe, _charge;
    private double? _avancement;

    /// <param name="respirer">Laisse l'écran se redessiner avant un long travail.</param>
    public Envoi(MaquetteOuverte maquette, Reglages reglages, Func<Task> respirer)
    {
        (_maquette, _reglages, _respirer) = (maquette, reglages, respirer);
        _etape = reglages.Jeton is null ? Etape.Connexion : Etape.Choix;
        _adresse = reglages.Adresse;
    }

    public event PropertyChangedEventHandler? PropertyChanged;

    public string Maquette => _maquette.Nom;

    public Etape Etape { get => _etape; private set => Changer(ref _etape, value, [nameof(EnConnexion), nameof(EnChoix), nameof(EnTravail), nameof(EstFini)]); }
    public bool EnConnexion => Etape == Etape.Connexion;
    public bool EnChoix => Etape == Etape.Choix;
    public bool EnTravail => Etape == Etape.Travail;
    public bool EstFini => Etape == Etape.Fin;

    public string Adresse { get => _adresse; set => Changer(ref _adresse, value, [nameof(AdresseEnClair), nameof(LienCompte)]); }
    public bool AdresseEnClair => Serveur.LireAdresse(Adresse) is { } u && Serveur.EnClair(u);

    public string? Erreur { get => _erreur; private set => Changer(ref _erreur, value, [nameof(AUneErreur)]); }
    public bool AUneErreur => Erreur is not null;

    /// <summary>« Connecté à localhost:8420, au nom de Camille. »</summary>
    public string? Personne { get => _personne; private set => Changer(ref _personne, value); }

    public IReadOnlyList<Projet> Projets { get => _projets; private set => Changer(ref _projets, value, [nameof(SansProjet)]); }
    public bool SansProjet => _charge && Projets.Count == 0;
    public Projet? Projet { get => _projet; set => Changer(ref _projet, value, [nameof(Consequence), nameof(AnnuleValidation), nameof(PeutEnvoyer)]); }

    public bool AnnuleValidation => Projet?.Derniere?.Statut == "validee";
    public string? Consequence => Projet switch
    {
        null => null,
        { Derniere: null } => "Cette maquette sera la version 1 du projet.",
        { Derniere: { Statut: "validee" } v } => $"La version {v.Numero} est validée. Envoyer une nouvelle version annule cette validation.",
        { Derniere: { } v } => $"Cette maquette sera la version {v.Numero + 1} du projet.",
    };

    public bool Libre => !_occupe;
    public bool PeutEnvoyer => Libre && Projet is not null;

    public string? Message { get => _message; private set => Changer(ref _message, value); }
    /// <summary>De 0 à 100.</summary>
    public double Avancement => (_avancement ?? 0) * 100;
    public bool SansMesure => _avancement is null;
    /// <summary>Revit ne s'interrompt pas pendant l'export. Une fois tout le fichier parti, il est trop tard.</summary>
    public bool PeutAnnuler => _avancement is < 1;

    public string? LienCompte => Serveur.LireAdresse(Adresse) is { } u ? new Uri(u, "/compte").AbsoluteUri : null;
    public string? LienNouveauProjet => _serveur is null ? null : new Uri(_serveur.Adresse, "/projets/nouveau").AbsoluteUri;
    public string? LienMaquette => _serveur is null || _envoyee is null ? null : new Uri(_serveur.Adresse, $"/projets/{_envoyee.ProjetId}/maquettes/{_envoyee.Id}").AbsoluteUri;

    /// <summary>À l'ouverture : si un jeton est connu, on arrive directement au choix du projet.</summary>
    public Task Ouvrir() => _reglages.Jeton is null ? Task.CompletedTask : Agir(Charger);

    public Task SeConnecter(string jeton) => Agir(async arret =>
    {
        jeton = jeton.Trim();
        var adresse = Serveur.LireAdresse(Adresse) ?? throw new ErreurServeur("Cette adresse n’est pas valable. Exemple : http://localhost:8420");
        if (!Serveur.JetonPlausible(jeton)) throw new ErreurServeur("Ce texte n’est pas un jeton DigyVerif. Copiez-le en entier : il commence par « digyverif_ ».");
        using (var essai = new Serveur(adresse, jeton)) await essai.Verifier(arret);
        Adresse = adresse.GetLeftPart(UriPartial.Authority);
        _reglages.Connecter(Adresse, jeton);
        await Charger(arret);
    });

    public Task Actualiser() => Agir(Charger);

    /// <summary>Changer d'adresse ou de jeton. L'ancien jeton reste enregistré tant qu'un autre n'a pas marché.</summary>
    public void ChangerConnexion()
    {
        Erreur = null;
        Etape = Etape.Connexion;
    }

    public Task Envoyer() => Agir(async arret =>
    {
        if (Projet is not { } projet || _serveur is null) return;
        var dossier = Directory.CreateTempSubdirectory("DigyVerif-").FullName;
        try
        {
            Etape = Etape.Travail;
            Mesurer(null);
            Message = "Revit exporte la maquette en IFC. Il ne répond pas pendant ce temps.";
            await _respirer();
            var fichier = _maquette.Exporter(dossier);

            Message = $"Envoi vers « {projet.Nom} »";
            Mesurer(0);
            // Progress revient de lui-même sur le fil de la fenêtre.
            _envoyee = await _serveur.Envoyer(projet.Id, fichier, new Progress<double>(Mesurer), arret);
            Message = $"Version {_envoyee.Numero} envoyée dans « {projet.Nom} ».";
            Etape = Etape.Fin;
            try { _reglages.Retenir(_maquette.Cle, projet.Id); }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { } // la maquette est partie : ce n'est pas un échec
        }
        finally
        {
            if (Etape == Etape.Travail) Etape = Etape.Choix;
            try { Directory.Delete(dossier, recursive: true); }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
        }
    });

    public void Annuler() => _arret?.Cancel();

    private async Task Charger(CancellationToken arret)
    {
        Etape = Etape.Choix;
        _serveur?.Dispose();
        _serveur = new Serveur(new Uri(_reglages.Adresse), _reglages.Jeton!);
        var personne = await _serveur.Verifier(arret);
        Personne = $"Connecté à {_serveur.Adresse.Authority}, au nom de {personne.Nom}.";
        var voulu = Projet?.Id ?? _reglages.ProjetDe(_maquette.Cle);
        var projets = await _serveur.Projets(arret);
        _charge = true;
        Projets = projets;
        Projet = projets.FirstOrDefault(p => p.Id == voulu);
    }

    /// <summary>Toute action passe ici : une erreur s'affiche, elle ne remonte jamais jusqu'à Revit.</summary>
    private async Task Agir(Func<CancellationToken, Task> action)
    {
        if (_occupe) return;
        Occuper(true);
        Erreur = null;
        using var arret = new CancellationTokenSource();
        _arret = arret;
        try
        {
            await action(arret.Token);
        }
        catch (OperationCanceledException)
        {
            Erreur = "Envoi annulé. Le projet n’a pas changé.";
        }
        catch (ErreurServeur e)
        {
            Erreur = e.Message;
            if (e.JetonRefuse) Etape = Etape.Connexion;
        }
        catch (Exception e)
        {
            Erreur = e.Message;
        }
        finally
        {
            _arret = null;
            Occuper(false);
        }
    }

    private void Occuper(bool oui)
    {
        _occupe = oui;
        Prevenir(nameof(Libre));
        Prevenir(nameof(PeutEnvoyer));
    }

    private void Mesurer(double? part)
    {
        _avancement = part;
        foreach (var nom in (string[])[nameof(Avancement), nameof(SansMesure), nameof(PeutAnnuler)]) Prevenir(nom);
    }

    private void Mesurer(double part) => Mesurer((double?)part);

    /// <param name="aussi">Autres propriétés qui dépendent de celle-ci.</param>
    private void Changer<T>(ref T champ, T valeur, string[]? aussi = null, [CallerMemberName] string? nom = null)
    {
        champ = valeur;
        Prevenir(nom);
        foreach (var autre in aussi ?? []) Prevenir(autre);
    }

    private void Prevenir(string? nom) => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nom));

    public void Dispose()
    {
        _arret?.Cancel();
        _serveur?.Dispose();
    }
}
