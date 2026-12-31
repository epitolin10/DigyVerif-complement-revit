using System.Net;
using System.Net.Sockets;
using System.Text;
using DigyVerif.Revit;

// Sans adresse, seuls passent les essais qui n'ont pas besoin d'un serveur DigyVerif : c'est le cas sur GitHub.
string Lire(string nom, string sinon) => Environment.GetEnvironmentVariable(nom) ?? sinon;
string adresse = Lire("ADRESSE", ""), jeton = Lire("JETON", "digyverif_" + new string('a', 43)), jetonSupprime = Lire("JETON_SUPPRIME", ""), ecole = Lire("ECOLE", "");
int vide = int.Parse(Lire("PROJET_VIDE", "0")), valide = int.Parse(Lire("PROJET_VALIDE", "0")), tailleMax = int.Parse(Lire("TAILLE_MAX_MO", "60"));

var travail = Directory.CreateTempSubdirectory("essais-").FullName;
int reussis = 0, ignores = 0;
var rates = new List<string>();

async Task Essai(string nom, Func<Task> corps)
{
    try
    {
        await corps().WaitAsync(TimeSpan.FromSeconds(60));
        reussis++;
        Console.WriteLine($"  réussi  {nom}");
    }
    catch (Exception e)
    {
        rates.Add(nom);
        Console.WriteLine($"  RATÉ    {nom}\n          {e.GetType().Name} : {e.Message}");
    }
}

Task EssaiServeur(string nom, Func<Task> corps)
{
    if (adresse != "") return Essai(nom, corps);
    ignores++;
    Console.WriteLine($"  ignoré  {nom}");
    return Task.CompletedTask;
}

void Vrai(bool condition, object? vu = null, [System.Runtime.CompilerServices.CallerArgumentExpression(nameof(condition))] string? texte = null)
{
    if (!condition) throw new Exception($"{texte}   (vu : {vu ?? "rien"})");
}

Reglages Neufs(string? nom = null) => new(Path.Combine(travail, nom ?? Guid.NewGuid().ToString("N"), "revit.json"), new CoffreEssai());
Task Respirer() => Task.CompletedTask;
MaquetteOuverte Maquette(Func<string, string>? exporter = null) => new("École Été", "cle-1", exporter ?? (d => Copier(ecole, d, "École Été n° 1.ifc")));
string Copier(string source, string dossier, string nom)
{
    var cible = Path.Combine(dossier, nom);
    File.Copy(source, cible);
    return cible;
}
string Gros(string dossier, int mo)
{
    var cible = Path.Combine(dossier, "gros.ifc");
    using var f = File.Create(cible);
    f.Write("ISO-10303-21;\nHEADER;\nFILE_SCHEMA(('IFC4'));\nENDSEC;\nDATA;\n"u8);
    var ligne = Encoding.ASCII.GetBytes(new string(' ', 1023) + "\n");
    for (var i = 0; i < mo * 1024; i++) f.Write(ligne);
    f.Write("ENDSEC;\nEND-ISO-10303-21;\n"u8);
    return cible;
}
async Task<Envoi> Connecte(Reglages r, MaquetteOuverte m, int projet)
{
    var envoi = new Envoi(m, r, Respirer) { Adresse = adresse };
    await envoi.SeConnecter(jeton);
    Vrai(envoi.EnChoix && envoi.Erreur is null, envoi.Erreur);
    envoi.Projet = envoi.Projets.Single(p => p.Id == projet);
    return envoi;
}
async Task<Projet> Relire(int projet)
{
    using var s = new Serveur(new Uri(adresse), jeton);
    return (await s.Projets(default)).Single(p => p.Id == projet);
}

await Essai("les adresses saisies sont comprises, les autres refusées", () =>
{
    foreach (var (saisie, attendu) in new[]
    {
        ("localhost:8420", "http://localhost:8420/"), (" http://localhost:8420/compte ", "http://localhost:8420/"), ("192.168.1.20:8420", "http://192.168.1.20:8420/"),
        ("digyverif.exemple.test", "https://digyverif.exemple.test/"), ("https://digyverif.exemple.test/projets/3?a=1", "https://digyverif.exemple.test/"),
        ("https://nom:secret@digyverif.exemple.test", "https://digyverif.exemple.test/"),
    }) Vrai(Serveur.LireAdresse(saisie)?.AbsoluteUri == attendu, $"{saisie} -> {Serveur.LireAdresse(saisie)}");
    foreach (var saisie in new[] { "", "   ", "file:///C:/Windows", "ftp://exemple.test", "javascript:alert(1)", "http://" }) Vrai(Serveur.LireAdresse(saisie) is null, saisie);
    Vrai(Serveur.EnClair(new Uri("http://192.168.1.20")) && !Serveur.EnClair(new Uri("http://127.0.0.1:8420")) && !Serveur.EnClair(new Uri("https://exemple.test")));
    return Task.CompletedTask;
});

await Essai("« localhost » répond sans attendre, même si le serveur n'écoute que sur 127.0.0.1", async () =>
{
    using var faux = new Faux(_ => Faux.Json("""{"initialise": true}"""));
    using var s = new Serveur(new Uri($"http://localhost:{faux.Port}"), jeton);
    var debut = Environment.TickCount64;
    try { await s.Verifier(default); } catch (ErreurServeur) { }
    Vrai(faux.Demandes.Count == 2 && Environment.TickCount64 - debut < 1000, $"{faux.Demandes.Count} demandes, {Environment.TickCount64 - debut} ms");
});

await EssaiServeur("première connexion : jeton chiffré, projets affichés", async () =>
{
    var r = Neufs("memoire");
    using var envoi = new Envoi(Maquette(), r, Respirer);
    Vrai(envoi.EnConnexion);
    using var s = await Connecte(r, Maquette(), vide);
    Vrai(s.Personne!.Contains("Camille Élan"), s.Personne);
    Vrai(s.Projet!.Nom == "École Été", s.Projet.Nom);
    Vrai(s.Consequence!.Contains("version 1"), s.Consequence);
    var fichier = File.ReadAllText(Path.Combine(travail, "memoire", "revit.json"));
    Vrai(!fichier.Contains(jeton) && !fichier.Contains(jeton["digyverif_".Length..]), "jeton lisible dans le fichier");
});

await EssaiServeur("envoi complet : accents gardés, version créée, dossier provisoire effacé", async () =>
{
    var r = Neufs("memoire");
    string? dossier = null;
    using var envoi = new Envoi(Maquette(d => Copier(ecole, dossier = d, "École Été n° 1.ifc")), r, Respirer);
    Vrai(envoi.EnChoix, "le jeton enregistré doit suffire");
    await envoi.Ouvrir();
    envoi.Projet = envoi.Projets.Single(p => p.Id == vide);
    var etapes = new List<Etape>();
    envoi.PropertyChanged += (_, e) => { if (e.PropertyName == nameof(Envoi.Etape)) etapes.Add(envoi.Etape); };
    await envoi.Envoyer();
    Vrai(envoi.EstFini, envoi.Erreur);
    Vrai(etapes.SequenceEqual([Etape.Travail, Etape.Fin]), string.Join(", ", etapes));
    Vrai(envoi.Message!.Contains("Version 1"), envoi.Message);
    Vrai((await Relire(vide)).Derniere is { Numero: 1 } v && envoi.LienMaquette == $"{adresse}/projets/{vide}/maquettes/{v.Id}", envoi.LienMaquette);
    Vrai(!Directory.Exists(dossier), dossier);
});

await EssaiServeur("la fois suivante, le projet de cette maquette est déjà choisi", async () =>
{
    using var envoi = new Envoi(Maquette(), Neufs("memoire"), Respirer);
    await envoi.Ouvrir();
    Vrai(envoi.Projet?.Id == vide && envoi.PeutEnvoyer && envoi.Consequence!.Contains("version 2"), envoi.Consequence);
    using var autre = new Envoi(Maquette() with { Cle = "cle-2" }, Neufs("memoire"), Respirer);
    await autre.Ouvrir();
    Vrai(autre.Projet is null && !autre.PeutEnvoyer);
});

await EssaiServeur("projet validé : la fenêtre prévient avant d'annuler la validation", async () =>
{
    using var envoi = await Connecte(Neufs(), Maquette(), valide);
    Vrai(envoi.AnnuleValidation && envoi.Consequence!.Contains("est validée"), envoi.Consequence);
    await envoi.Envoyer();
    Vrai(envoi.EstFini, envoi.Erreur);
    var p = await Relire(valide);
    Vrai(p.Maquettes.Count == 2 && p.Maquettes.All(m => m.Statut != "validee"), string.Join(", ", p.Maquettes.Select(m => $"{m.Numero} {m.Statut}")));
});

await EssaiServeur("jeton supprimé : retour à la connexion", async () =>
{
    var r = Neufs();
    r.Connecter(adresse, jetonSupprime);
    using var envoi = new Envoi(Maquette(), r, Respirer);
    await envoi.Ouvrir();
    Vrai(envoi.EnConnexion && envoi.AUneErreur, envoi.Erreur);
    Console.WriteLine($"          « {envoi.Erreur} »");
});

await Essai("texte qui n'est pas un jeton : rien n'est envoyé, rien n'est retenu", async () =>
{
    using var faux = new Faux(_ => Faux.Json("""{"initialise": true}"""));
    var r = Neufs();
    using var envoi = new Envoi(Maquette(), r, Respirer) { Adresse = $"http://127.0.0.1:{faux.Port}" };
    foreach (var texte in new[] { "", "mon-mot-de-passe", "digyverif_court", jeton + " x", jeton + "\r\nX: 1" }) await envoi.SeConnecter(texte);
    Vrai(envoi.EnConnexion && envoi.AUneErreur && faux.Demandes.Count == 0 && r.Jeton is null, faux.Demandes.Count);
});

await Essai("une adresse qui n'est pas DigyVerif ne reçoit jamais le jeton", async () =>
{
    foreach (var reponse in new[] { Faux.Html("<h1>Autre site</h1>"), "HTTP/1.1 302 Found\r\nLocation: https://ailleurs.test/connexion\r\nContent-Length: 0\r\nConnection: close\r\n\r\n", "HTTP/1.1 502 Bad Gateway\r\nContent-Length: 0\r\nConnection: close\r\n\r\n" })
    {
        using var faux = new Faux(_ => reponse);
        var r = Neufs();
        using var envoi = new Envoi(Maquette(), r, Respirer) { Adresse = $"http://127.0.0.1:{faux.Port}" };
        await envoi.SeConnecter(jeton);
        Vrai(envoi.EnConnexion && envoi.AUneErreur && r.Jeton is null, envoi.Erreur);
        Vrai(faux.Demandes.Count == 1 && !faux.Demandes[0].Contains("digyverif_") && !faux.Demandes[0].Contains("Authorization"), string.Join("|", faux.Demandes));
        Console.WriteLine($"          « {envoi.Erreur} »");
    }
});

await Essai("serveur éteint : message clair", async () =>
{
    int port;
    using (var faux = new Faux(_ => "")) port = faux.Port;
    using var envoi = new Envoi(Maquette(), Neufs(), Respirer) { Adresse = $"http://127.0.0.1:{port}" };
    await envoi.SeConnecter(jeton);
    Vrai(envoi.Erreur!.Contains("ne répond pas"), envoi.Erreur);
});

await EssaiServeur("l'export de Revit échoue : message, retour au choix, dossier provisoire effacé", async () =>
{
    string? dossier = null;
    using var envoi = await Connecte(Neufs(), Maquette(d => { dossier = d; throw new InvalidOperationException("Revit n’a pas pu exporter la maquette."); }), vide);
    await envoi.Envoyer();
    Vrai(envoi.EnChoix && envoi.PeutEnvoyer && envoi.Erreur == "Revit n’a pas pu exporter la maquette." && !Directory.Exists(dossier), envoi.Erreur);
});

await EssaiServeur("fichier refusé par DigyVerif : sa réponse est affichée", async () =>
{
    using var envoi = await Connecte(Neufs(), Maquette(d => { var f = Path.Combine(d, "faux.ifc"); File.WriteAllText(f, "pas de l'IFC"); return f; }), vide);
    await envoi.Envoyer();
    Vrai(envoi.EnChoix && envoi.AUneErreur && !envoi.Erreur!.Contains("erreur (4"), envoi.Erreur);
    Console.WriteLine($"          « {envoi.Erreur} »");
});

await EssaiServeur("gros fichier : envoyé par morceaux, avancement jusqu'à 100 %", async () =>
{
    using var envoi = await Connecte(Neufs(), Maquette(d => Gros(d, tailleMax - 10)), vide);
    var vus = new System.Collections.Concurrent.ConcurrentBag<double>();
    envoi.PropertyChanged += (_, e) => { if (e.PropertyName == nameof(Envoi.Avancement)) vus.Add(envoi.Avancement); };
    var avant = GC.GetTotalAllocatedBytes();
    await envoi.Envoyer();
    var alloue = (GC.GetTotalAllocatedBytes() - avant) >> 20;
    Vrai(envoi.EstFini, envoi.Erreur);
    Vrai(vus.Count > 20 && vus.Max() == 100, $"{vus.Count} mesures, max {vus.DefaultIfEmpty().Max()}");
    Vrai(alloue < 20, $"{alloue} Mo alloués");
});

await EssaiServeur("annuler pendant l'envoi : aucune version créée", async () =>
{
    var avant = (await Relire(vide)).Maquettes.Count;
    string? dossier = null;
    using var envoi = await Connecte(Neufs(), Maquette(d => Gros(dossier = d, tailleMax - 10)), vide);
    envoi.PropertyChanged += (_, e) => { if (e.PropertyName == nameof(Envoi.Avancement) && envoi.Avancement is > 2 and < 60) envoi.Annuler(); };
    await envoi.Envoyer();
    Vrai(envoi.EnChoix && envoi.Erreur!.Contains("annulé"), envoi.Erreur);
    Vrai(!Directory.Exists(dossier));
    await Task.Delay(500);
    Vrai((await Relire(vide)).Maquettes.Count == avant);
    await envoi.Envoyer(); // on peut recommencer aussitôt ; annulé de nouveau
    Vrai(envoi.EnChoix && envoi.PeutEnvoyer);
});

await EssaiServeur("fichier trop gros : DigyVerif le dit", async () =>
{
    using var envoi = await Connecte(Neufs(), Maquette(d => Gros(d, tailleMax + 60)), vide);
    await envoi.Envoyer();
    Console.WriteLine($"          « {envoi.Erreur} »");
    Vrai(envoi.EnChoix && envoi.Erreur!.Contains($"{tailleMax}"), envoi.Erreur);
});

await Essai("connexion coupée pendant l'envoi : message, rien de bloqué", async () =>
{
    using var faux = new Faux(d => d.StartsWith("GET /api/etat") ? Faux.Json("""{"initialise": true}""")
        : d.StartsWith("GET /api/moi") ? Faux.Json("""{"nom": "Camille"}""")
        : d.StartsWith("GET /api/projets") ? Faux.Json("""[{"id": 1, "nom": "Essai", "maquettes": []}]""") : "");
    using var envoi = new Envoi(Maquette(d => Gros(d, 30)), Neufs(), Respirer) { Adresse = $"http://127.0.0.1:{faux.Port}" };
    await envoi.SeConnecter(jeton);
    envoi.Projet = envoi.Projets.Single();
    await envoi.Envoyer();
    Vrai(envoi.EnChoix && envoi.PeutEnvoyer && envoi.Erreur!.Contains("coupée"), envoi.Erreur);
});

await Essai("réglages abîmés ou venus d'un autre compte : on redemande le jeton", () =>
{
    var chemin = Path.Combine(travail, "abime.json");
    foreach (var texte in new[] { "", "{", "[]", "null", """{"Adresse": "https://digyverif.exemple.test", "Jeton": "pas du base64"}""", """{"Jeton": "AAAA"}""" })
    {
        File.WriteAllText(chemin, texte);
        var r = new Reglages(chemin, new CoffreEssai());
        Vrai(r.Jeton is null, texte);
        r.Connecter("https://digyverif.exemple.test", jeton);
        Vrai(new Reglages(chemin, new CoffreEssai()).Jeton == jeton);
    }
    return Task.CompletedTask;
});

await Essai("changer de serveur oublie les projets retenus", () =>
{
    var r = Neufs();
    r.Connecter("https://a.test", jeton);
    r.Retenir("m", 4);
    r.Connecter("https://a.test", jeton);
    Vrai(r.ProjetDe("m") == 4);
    r.Connecter("https://b.test", jeton);
    Vrai(r.ProjetDe("m") is null);
    return Task.CompletedTask;
});

Directory.Delete(travail, recursive: true);
Console.WriteLine($"\n{reussis} essais réussis, {rates.Count} ratés, {ignores} ignorés faute de serveur DigyVerif.");
return rates.Count == 0 ? 0 : 1;

/// <summary>Remplace le chiffrement de Windows. Refuse ce qu'il n'a pas fermé, comme lui.</summary>
internal sealed class CoffreEssai : ICoffre
{
    public byte[] Fermer(byte[] clair) => [42, .. clair.Select(o => (byte)(o ^ 0x5A))];
    public byte[] Ouvrir(byte[] ferme) => ferme[0] == 42 ? [.. ferme[1..].Select(o => (byte)(o ^ 0x5A))] : throw new InvalidDataException();
}

/// <summary>Petit serveur sur 127.0.0.1 : note l'en-tête de chaque demande, répond, puis coupe la connexion.</summary>
internal sealed class Faux : IDisposable
{
    private readonly TcpListener _ecoute = new(IPAddress.Loopback, 0);
    public List<string> Demandes { get; } = [];
    public int Port => ((IPEndPoint)_ecoute.LocalEndpoint).Port;

    public static string Json(string corps) => Reponse("application/json", corps);
    public static string Html(string corps) => Reponse("text/html", corps);
    private static string Reponse(string type, string corps) => $"HTTP/1.1 200 OK\r\nContent-Type: {type}\r\nContent-Length: {Encoding.UTF8.GetByteCount(corps)}\r\nConnection: close\r\n\r\n{corps}";

    public Faux(Func<string, string> repondre)
    {
        _ecoute.Start();
        _ = Task.Run(async () =>
        {
            while (true)
            {
                using var client = await _ecoute.AcceptTcpClientAsync();
                var flux = client.GetStream();
                var entete = new StringBuilder();
                var octet = new byte[1];
                while (!entete.ToString().EndsWith("\r\n\r\n") && await flux.ReadAsync(octet) > 0) entete.Append((char)octet[0]);
                Demandes.Add(entete.ToString());
                await flux.WriteAsync(Encoding.UTF8.GetBytes(repondre(entete.ToString())));
            }
        });
    }

    public void Dispose() => _ecoute.Dispose();
}
