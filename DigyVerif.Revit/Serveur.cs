using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Net.Sockets;
using System.Security.Authentication;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace DigyVerif.Revit;

/// <summary>Message à montrer tel quel. JetonRefuse : il faut un nouveau jeton.</summary>
public sealed class ErreurServeur(string message, bool jetonRefuse = false) : Exception(message)
{
    public bool JetonRefuse { get; } = jetonRefuse;
}

public sealed record Personne(string Nom);

public sealed record Version(int Id, int ProjetId, [property: System.Text.Json.Serialization.JsonPropertyName("version")] int Numero, string Statut);

public sealed record Projet(int Id, string Nom, IReadOnlyList<Version> Maquettes)
{
    public Version? Derniere => Maquettes.MaxBy(m => m.Numero);
    public string Detail => Derniere is { } v ? $"Version {v.Numero}" : "Aucune maquette";
}

/// <summary>Échanges avec DigyVerif. Aucun lien avec Revit ni avec l'écran : cette partie s'essaie seule.</summary>
public sealed partial class Serveur : IDisposable
{
    private static readonly JsonSerializerOptions Format = new(JsonSerializerDefaults.Web) { PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower };
    private static readonly TimeSpan Patience = TimeSpan.FromSeconds(30);

    private readonly HttpClient _http;
    private readonly string _jeton;

    public Uri Adresse { get; }

    public Serveur(Uri adresse, string jeton)
    {
        Adresse = adresse;
        _jeton = jeton;
        // Pas de redirection suivie : le jeton et la maquette ne vont qu'à l'adresse choisie.
        _http = new HttpClient(new SocketsHttpHandler { AllowAutoRedirect = false, UseCookies = false, ConnectTimeout = TimeSpan.FromSeconds(15), ConnectCallback = Joindre })
        {
            BaseAddress = adresse,
            Timeout = Timeout.InfiniteTimeSpan, // une grosse maquette peut prendre plusieurs minutes
        };
        _http.DefaultRequestHeaders.UserAgent.ParseAdd("DigyVerif-Revit/0.9");
    }

    /// <summary>« localhost » : Windows essaie d'abord ::1 et y perd deux secondes, alors que DigyVerif écoute sur 127.0.0.1.</summary>
    private static async ValueTask<Stream> Joindre(SocketsHttpConnectionContext contexte, CancellationToken arret)
    {
        var cible = contexte.DnsEndPoint;
        var prise = new Socket(SocketType.Stream, ProtocolType.Tcp) { NoDelay = true };
        try
        {
            if (cible.Host.Equals("localhost", StringComparison.OrdinalIgnoreCase))
                await prise.ConnectAsync([IPAddress.Loopback, IPAddress.IPv6Loopback], cible.Port, arret).ConfigureAwait(false);
            else
                await prise.ConnectAsync(cible, arret).ConfigureAwait(false);
            return new NetworkStream(prise, ownsSocket: true);
        }
        catch
        {
            prise.Dispose();
            throw;
        }
    }

    /// <summary>« localhost:8420/compte » devient « http://localhost:8420/ ». Null si ce n'est pas une adresse web.</summary>
    public static Uri? LireAdresse(string saisie)
    {
        saisie = saisie.Trim();
        if (saisie.Length == 0) return null;
        if (!saisie.Contains("://"))
            saisie = (Locale(saisie.Split('/', ':')[0]) ? "http://" : "https://") + saisie;
        return Uri.TryCreate(saisie, UriKind.Absolute, out var u) && u.Scheme is "http" or "https" && u!.Host.Length > 0
            ? new Uri(u.GetComponents(UriComponents.SchemeAndServer, UriFormat.UriEscaped))
            : null;
    }

    /// <summary>Le jeton et la maquette circuleraient en clair sur le réseau.</summary>
    public static bool EnClair(Uri adresse) => adresse.Scheme == "http" && !adresse.IsLoopback;

    private static bool Locale(string hote) => hote.Equals("localhost", StringComparison.OrdinalIgnoreCase) || IPAddress.TryParse(hote, out _);

    public static bool JetonPlausible(string jeton) => FormeJeton().IsMatch(jeton);

    [GeneratedRegex(@"^digyverif_[A-Za-z0-9_\-]{20,100}$")]
    private static partial Regex FormeJeton();

    /// <summary>Vérifie d'abord, sans jeton, que l'adresse est bien celle d'un DigyVerif.</summary>
    public async Task<Personne> Verifier(CancellationToken arret)
    {
        using (var etat = await Demander(new HttpRequestMessage(HttpMethod.Get, "/api/etat"), arret, Patience, avecJeton: false).ConfigureAwait(false))
        {
            if (Redirection(etat) is { } ailleurs) throw ailleurs;
            var texte = await etat.Content.ReadAsStringAsync(arret).ConfigureAwait(false);
            if (!texte.Contains("\"initialise\"")) throw new ErreurServeur("Cette adresse répond, mais ce n’est pas DigyVerif.");
        }
        return await Lire<Personne>("/api/moi", arret).ConfigureAwait(false);
    }

    public Task<List<Projet>> Projets(CancellationToken arret) => Lire<List<Projet>>("/api/projets", arret);

    /// <param name="avancement">Part envoyée, de 0 à 1.</param>
    public async Task<Version> Envoyer(int projet, string fichier, IProgress<double>? avancement, CancellationToken arret)
    {
        var contenu = new ContenuFichier(fichier, avancement);
        contenu.Headers.ContentType = new MediaTypeHeaderValue("application/x-step");
        contenu.Headers.TryAddWithoutValidation("Content-Disposition", $"form-data; name=\"fichier\"; filename=\"{Path.GetFileName(fichier).Replace('"', '\'')}\"");
        var corps = new MultipartContent("form-data") { HeaderEncodingSelector = (_, _) => Encoding.UTF8 }; // « École.ifc » garde son accent
        corps.Add(contenu);
        using var reponse = await Demander(new HttpRequestMessage(HttpMethod.Post, $"/api/projets/{projet}/maquettes") { Content = corps }, arret).ConfigureAwait(false);
        return await Contenu<Version>(reponse, arret).ConfigureAwait(false);
    }

    private async Task<T> Lire<T>(string chemin, CancellationToken arret)
    {
        using var reponse = await Demander(new HttpRequestMessage(HttpMethod.Get, chemin), arret, Patience).ConfigureAwait(false);
        return await Contenu<T>(reponse, arret).ConfigureAwait(false);
    }

    private static async Task<T> Contenu<T>(HttpResponseMessage reponse, CancellationToken arret)
    {
        if (reponse.IsSuccessStatusCode)
        {
            try
            {
                if (await reponse.Content.ReadFromJsonAsync<T>(Format, arret).ConfigureAwait(false) is { } lu) return lu;
            }
            catch (Exception e) when (e is JsonException or NotSupportedException) { }
            throw new ErreurServeur("La réponse de DigyVerif est illisible. Vérifiez l’adresse.");
        }
        if (Redirection(reponse) is { } ailleurs) throw ailleurs;
        var code = (int)reponse.StatusCode;
        var message = LireErreur(await reponse.Content.ReadAsStringAsync(arret).ConfigureAwait(false));
        throw new ErreurServeur(message ?? code switch
        {
            401 => "Jeton refusé.",
            413 => "La maquette est trop grosse pour ce serveur.",
            _ => $"DigyVerif a répondu par une erreur ({code}).",
        }, jetonRefuse: code == 401);
    }

    private static ErreurServeur? Redirection(HttpResponseMessage reponse)
    {
        if ((int)reponse.StatusCode is < 300 or >= 400) return null;
        var vers = reponse.Headers.Location is { IsAbsoluteUri: true } l ? $" : {l.GetLeftPart(UriPartial.Authority)}" : "";
        return new ErreurServeur($"Ce serveur renvoie vers une autre adresse{vers}. Indiquez l’adresse finale de DigyVerif.");
    }

    /// <summary>« detail » est un texte, ou un objet avec un message.</summary>
    private static string? LireErreur(string corps)
    {
        try
        {
            var detail = JsonDocument.Parse(corps).RootElement.GetProperty("detail");
            return detail.ValueKind == JsonValueKind.Object ? detail.GetProperty("message").GetString() : detail.GetString();
        }
        catch (Exception e) when (e is JsonException or KeyNotFoundException or InvalidOperationException)
        {
            return null;
        }
    }

    private async Task<HttpResponseMessage> Demander(HttpRequestMessage demande, CancellationToken arret, TimeSpan? limite = null, bool avecJeton = true)
    {
        using var _ = demande;
        if (avecJeton) demande.Headers.Authorization = new AuthenticationHeaderValue("Bearer", _jeton);
        using var delai = CancellationTokenSource.CreateLinkedTokenSource(arret);
        if (limite is { } l) delai.CancelAfter(l);
        try
        {
            return await _http.SendAsync(demande, delai.Token).ConfigureAwait(false);
        }
        catch (HttpRequestException e) when (e.InnerException is AuthenticationException)
        {
            throw new ErreurServeur("Windows ne reconnaît pas le certificat de ce serveur. Rien n’a été envoyé.");
        }
        catch (HttpRequestException e) when (e.InnerException is ErreurFichier)
        {
            throw new ErreurServeur($"Le fichier exporté par Revit ne se lit pas : {e.InnerException.Message}");
        }
        catch (HttpRequestException e) when (e.HttpRequestError is HttpRequestError.ConnectionError or HttpRequestError.NameResolutionError)
        {
            throw new ErreurServeur($"DigyVerif ne répond pas à l’adresse {Adresse.GetLeftPart(UriPartial.Authority)}. Vérifiez qu’il est lancé.");
        }
        catch (HttpRequestException)
        {
            throw new ErreurServeur("La connexion avec DigyVerif a été coupée. Réessayez.");
        }
        catch (OperationCanceledException) when (!arret.IsCancellationRequested)
        {
            throw new ErreurServeur("DigyVerif met trop de temps à répondre. Réessayez.");
        }
    }

    public void Dispose() => _http.Dispose();

    private sealed class ErreurFichier(Exception cause) : IOException(cause.Message, cause);

    /// <summary>Fichier lu par morceaux : une maquette de 500 Mo ne passe jamais entière en mémoire.</summary>
    private sealed class ContenuFichier(string chemin, IProgress<double>? avancement) : HttpContent
    {
        private readonly long _taille = new FileInfo(chemin).Length;

        protected override bool TryComputeLength(out long length)
        {
            length = _taille;
            return true;
        }

        protected override Task SerializeToStreamAsync(Stream sortie, TransportContext? contexte) => SerializeToStreamAsync(sortie, contexte, default);

        protected override async Task SerializeToStreamAsync(Stream sortie, TransportContext? contexte, CancellationToken arret)
        {
            var bloc = new byte[256 * 1024];
            long envoye = 0;
            await using var fichier = Ouvrir();
            while (await LireBloc(fichier, bloc, arret).ConfigureAwait(false) is var lu and > 0)
            {
                await sortie.WriteAsync(bloc.AsMemory(0, lu), arret).ConfigureAwait(false);
                envoye += lu;
                avancement?.Report((double)envoye / _taille);
            }
        }

        private FileStream Ouvrir()
        {
            try { return new FileStream(chemin, FileMode.Open, FileAccess.Read, FileShare.Read, 1, useAsync: true); }
            catch (IOException e) { throw new ErreurFichier(e); }
        }

        private static async ValueTask<int> LireBloc(FileStream fichier, byte[] bloc, CancellationToken arret)
        {
            try { return await fichier.ReadAsync(bloc, arret).ConfigureAwait(false); }
            catch (IOException e) { throw new ErreurFichier(e); }
        }
    }
}
