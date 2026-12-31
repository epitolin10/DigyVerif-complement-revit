using System.ComponentModel;
using System.Diagnostics;
using System.Windows;
using System.Windows.Input;
using System.Windows.Threading;

namespace DigyVerif.Revit;

/// <summary>Affiche le déroulé de <see cref="Envoi"/>. Aucune décision n'est prise ici.</summary>
public partial class Fenetre : Window
{
    private readonly Envoi _envoi;

    public bool MaquetteEnvoyee => _envoi.EstFini;

    public Fenetre(MaquetteOuverte maquette)
    {
        // Une priorité basse laisse la fenêtre se dessiner avant que Revit ne se fige pour l'export.
        _envoi = new Envoi(maquette, new Reglages(Reglages.CheminParDefaut, new CoffreWindows()), async () => await Dispatcher.InvokeAsync(() => { }, DispatcherPriority.ContextIdle));
        InitializeComponent();
        DataContext = _envoi;
        Loaded += async (_, _) =>
        {
            if (_envoi.EnConnexion) ChampAdresse.Focus();
            await _envoi.Ouvrir();
        };
        KeyDown += (_, e) =>
        {
            if (e.Key == Key.Escape && !_envoi.EnTravail) Close();
        };
    }

    /// <summary>Fermer pendant l'envoi l'annule.</summary>
    protected override void OnClosing(CancelEventArgs e)
    {
        base.OnClosing(e);
        if (!e.Cancel) _envoi.Dispose();
    }

    private async void SeConnecter(object _, RoutedEventArgs e)
    {
        await _envoi.SeConnecter(ChampJeton.Password);
        if (!_envoi.EnConnexion) ChampJeton.Clear();
    }

    private async void Envoyer(object _, RoutedEventArgs e) => await _envoi.Envoyer();

    private async void Actualiser(object _, RoutedEventArgs e) => await _envoi.Actualiser();

    private void ChangerConnexion(object _, RoutedEventArgs e) => _envoi.ChangerConnexion();

    private void Annuler(object _, RoutedEventArgs e) => _envoi.Annuler();

    private void Fermer(object _, RoutedEventArgs e) => Close();

    private void OuvrirCompte(object _, RoutedEventArgs e) => Naviguer(_envoi.LienCompte);

    private void CreerProjet(object _, RoutedEventArgs e) => Naviguer(_envoi.LienNouveauProjet);

    private void OuvrirMaquette(object _, RoutedEventArgs e) => Naviguer(_envoi.LienMaquette);

    /// <summary>Ouvre le navigateur. L'adresse est toujours en http ou https : voir Serveur.LireAdresse.</summary>
    private void Naviguer(string? lien)
    {
        if (lien is null) return;
        try
        {
            Process.Start(new ProcessStartInfo(lien) { UseShellExecute = true })?.Dispose();
        }
        catch (Exception e) when (e is Win32Exception or InvalidOperationException)
        {
            MessageBox.Show(this, $"Le navigateur ne s’ouvre pas. Allez à l’adresse : {lien}", Title);
        }
    }
}
