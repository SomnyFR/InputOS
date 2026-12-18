using static InputOS.Services.LocalizationService;
using System.IO;
using Velopack;
using Velopack.Sources;
using System.Windows.Threading;

namespace InputOS.Services;

public sealed class ApplicationUpdateService
{
    // ============================================================================
    // FONCTIONNALITÉ : MISES À JOUR GITHUB RELEASES, TÉLÉCHARGÉES ET INSTALLÉES SUR ACCORD
    // ============================================================================
#if UPDATE_TEST
    // Build de test isolée uniquement : source locale, jamais compilée dans une build de publication.
    private static readonly string? TestUrl = Environment.GetEnvironmentVariable("INPUTOS_UPDATE_TEST_URL");
    private static GithubReleaseUpdateSource CreateSource() => TestUrl is { Length: > 0 } ? new(TestUrl) : new();
    private readonly UpdateManager legacy = new(CreateSource());
#else
    private static GithubReleaseUpdateSource CreateSource() => new();
    // Repli : ancienne source par index (releases.win.json), utilisée seulement si la nouvelle échoue ou ne trouve rien.
    private readonly UpdateManager legacy = new(new GithubSource("https://github.com/SomnyFR/InputOS", null, false));
#endif
    private readonly GithubReleaseUpdateSource source = CreateSource();
    private readonly UpdateManager primary;
    private UpdateManager manager;
    private readonly CancellationTokenSource cancellation = new();
    private readonly DispatcherTimer timer = new() { Interval = TimeSpan.FromHours(4) };
    private bool busy;
    public string Status { get; private set; } = Tr("Recherche des mises à jour au démarrage. Rien n’est téléchargé sans votre accord.");
    public bool IsBusy => busy;
    public bool CanDownload => !busy && available != null;
    public bool CanRestart => !busy && manager.UpdatePendingRestart != null;
    // Trouvée mais pas encore téléchargée.
    private (UpdateManager Source, UpdateInfo Info)? available;
    // Versions déjà proposées pendant ce lancement : une seule fenêtre chacune.
    private string? askedDownload, askedInstall, downloadedNow;
    // Dernière version refusée : reste bloquant au lancement suivant, même sans Internet.
    private static readonly string RefusedFile = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "InputOS", "maj-refusee.txt");
    // Correctif silencieux téléchargé, à installer au prochain lancement.
    private static readonly string SilentFile = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "InputOS", "maj-silencieuse.txt");
    public event EventHandler? Changed;

    public ApplicationUpdateService() => manager = primary = new(source);

    /// <summary>Au lancement, avant toute fenêtre : installe le correctif silencieux qui attend. Vrai = fermer, InputOS redémarre.</summary>
    public static bool TryApplySilent(string[] args)
    {
        try
        {
            if (!File.Exists(SilentFile)) return false;
            var version = File.ReadAllText(SilentFile).Trim();
            File.Delete(SilentFile); // un seul essai : jamais de redémarrage en boucle si l'installation échoue
            var updates = new UpdateManager(CreateSource());
            if (!updates.IsInstalled || updates.UpdatePendingRestart is not { } pending || pending.Version.ToString() != version) return false;
            EventJournal.Add("Mise à jour {0} : installation.", version);
            updates.WaitExitThenApplyUpdates(pending, silent: true, restart: true,
                [.. args.Where(a => a != App.RestartArgument), App.RestartArgument]);
            return true;
        }
        catch (Exception) { return false; } // InputOS démarre normalement ; la mise à jour sera reproposée
    }

    public void Start()
    {
        if (manager.IsInstalled && ReadFile(RefusedFile) is { } refused && SemanticVersion.TryParse(refused, out var version)
            && version > manager.CurrentVersion) UpdateGate.Block(refused);
        timer.Tick += Timer_Tick;
        timer.Start();
        _ = CheckAsync();
    }
    private async void Timer_Tick(object? sender, EventArgs e) => await CheckAsync();

    public async Task CheckAsync()
    {
        if (busy) return;
        if (!manager.IsInstalled)
        {
            Status = Tr("Cette copie utilise l’ancien installateur ou le mode développement. Installez la version avec mises à jour automatiques pour activer cette fonction.");
            Changed?.Invoke(this, EventArgs.Empty);
            return;
        }
        busy = true;
        SetStatus(Tr("Recherche d’une mise à jour…"));
        try
        {
            if (primary.UpdatePendingRestart != null || legacy.UpdatePendingRestart != null)
            {
                manager = primary.UpdatePendingRestart != null ? primary : legacy;
                var waiting = manager.UpdatePendingRestart!.Version.ToString();
                if (ReadFile(SilentFile) == waiting) SetStatus(Tf("Le correctif {0} s’installera au prochain lancement.", waiting));
                else OfferInstall();
                return;
            }
            available = null;
            // La source de secours n'est interrogée que si la principale échoue ou ne trouve rien.
            Exception? failure = null;
            var upToDateSeen = false;
            foreach (var candidate in new[] { primary, legacy })
            {
                try
                {
                    if (candidate == legacy) SetStatus(Tr("Recherche d’une mise à jour (source de secours)…"));
                    var update = await candidate.CheckForUpdatesAsync();
                    cancellation.Token.ThrowIfCancellationRequested();
                    if (update == null) { upToDateSeen = true; continue; }
                    if (candidate == primary && source.SilentSince is { } since && primary.CurrentVersion >= since)
                    {
                        await DownloadSilentAsync(update);
                        return;
                    }
                    available = (candidate, update);
                    OfferDownload(update.TargetFullRelease.Version.ToString(), failed: false);
                    return;
                }
                catch (OperationCanceledException) { throw; }
                catch (Exception ex) { failure = ex; }
            }
            // À jour seulement si au moins une source a répondu sans erreur ; indisponible si les deux ont échoué.
            if (failure != null && !upToDateSeen) throw failure;
            ForgetRefused(); // version retirée de GitHub : ne plus bloquer au prochain lancement
            SetStatus(Tr("InputOS est à jour."));
        }
        catch (OperationCanceledException) { }
        catch (Exception)
        {
            SetStatus(Tr("Mise à jour indisponible pour le moment. InputOS continue de fonctionner ; une nouvelle vérification sera faite plus tard."));
        }
        finally
        {
            busy = false;
            Changed?.Invoke(this, EventArgs.Empty);
        }
    }

    // Correctif silencieux : ni fenêtre ni blocage. En cas d'échec, nouvel essai à la prochaine recherche.
    private async Task DownloadSilentAsync(UpdateInfo update)
    {
        var version = update.TargetFullRelease.Version.ToString();
        try
        {
            EventJournal.Add("Mise à jour {0} : téléchargement.", version);
            await primary.DownloadUpdatesAsync(update, null, cancellation.Token);
            Directory.CreateDirectory(Path.GetDirectoryName(SilentFile)!);
            File.WriteAllText(SilentFile, version);
            manager = primary;
            SetStatus(Tf("Le correctif {0} s’installera au prochain lancement.", version));
        }
        catch (OperationCanceledException) { throw; }
        catch (Exception)
        {
            SetStatus(Tr("Mise à jour indisponible pour le moment. InputOS continue de fonctionner ; une nouvelle vérification sera faite plus tard."));
        }
    }

    // Sinon, appelé seulement par un clic : « Télécharger » dans la fenêtre ou dans les paramètres.
    public async Task DownloadAsync()
    {
        if (busy || available is not { } found) return;
        var target = found.Info.TargetFullRelease.Version;
        var version = target.ToString();
        var done = false;
        busy = true;
        SetStatus(Tr("Téléchargement de la mise à jour…"));
        try
        {
            EventJournal.Add("Mise à jour {0} : téléchargement.", version);
            foreach (var candidate in new[] { found.Source, found.Source == primary ? legacy : primary })
            {
                try
                {
                    var update = candidate == found.Source ? found.Info : await candidate.CheckForUpdatesAsync();
                    // L'accord porte sur cette version : la source de secours ne doit pas en prendre une autre.
                    if (update == null || update.TargetFullRelease.Version != target) continue;
                    await candidate.DownloadUpdatesAsync(update, progress =>
                        System.Windows.Application.Current.Dispatcher.BeginInvoke(() => SetStatus(Tf("Téléchargement de la mise à jour : {0} %", progress))), cancellation.Token);
                    manager = candidate;
                    available = null;
                    downloadedNow = version;
                    done = true;
                    break;
                }
                catch (OperationCanceledException) { throw; }
                catch (Exception) { }
            }
            if (!done)
            {
                SetStatus(Tr("Le téléchargement a échoué. Réessayez."));
                OfferDownload(version, failed: true);
            }
        }
        catch (OperationCanceledException) { }
        finally
        {
            busy = false;
            Changed?.Invoke(this, EventArgs.Empty);
        }
        if (done) OfferInstall();
    }

    public void Restart()
    {
        if (busy || manager.UpdatePendingRestart is not { } pending) return;
        EventJournal.Add("Mise à jour {0} : installation.", pending.Version.ToString());
        Apply(pending);
    }

    // ---- Sans la mise à jour, seul le testeur reste disponible. ----

    private void OfferDownload(string version, bool failed)
    {
        SetStatus(failed ? Tr("Le téléchargement a échoué. Réessayez.") : Tf("La version {0} d’InputOS est disponible.", version));
        if (!failed && askedDownload == version) return;
        askedDownload = version;
        new UpdateNoticeWindow(
            failed ? Tr("Le téléchargement a échoué. Réessayez.") : Tf("La version {0} d’InputOS est disponible. Voulez-vous la télécharger ?", version),
            Tr("Rien n’est téléchargé ni installé sans votre accord. Sans cette mise à jour, seul le testeur reste disponible : la personnalisation et les autres fonctions sont désactivées."),
            Tr("Ne pas télécharger"), Tr("Télécharger"),
            yes: () => _ = DownloadAsync(),
            no: () => Refuse(version)).Show();
    }

    private void OfferInstall()
    {
        if (manager.UpdatePendingRestart is not { } pending) return;
        var version = pending.Version.ToString();
        available = null;
        // Déjà téléchargée à un lancement précédent : pas installée, donc bloquant tout de suite.
        if (downloadedNow != version) UpdateGate.Block(version);
        SetStatus(Tf("La version {0} est téléchargée. Elle ne sera installée qu’à votre demande.", version));
        if (askedInstall == version) return;
        askedInstall = version;
        new UpdateNoticeWindow(
            Tf("La version {0} d’InputOS est téléchargée. Voulez-vous l’installer maintenant ?", version),
            Tr("InputOS redémarrera. Sans cette mise à jour, seul le testeur reste disponible : la personnalisation et les autres fonctions sont désactivées."),
            Tr("Plus tard"), Tr("Installer"),
            yes: () =>
            {
                try { Restart(); }
                catch (Exception)
                {
                    UpdateGate.Block(version);
                    SetStatus(Tr("La mise à jour n’a pas pu s’installer. Réessayez depuis les paramètres ou réinstallez InputOS."));
                }
            },
            no: () => Refuse(version)).Show();
    }

    private static void Refuse(string version)
    {
        UpdateGate.Block(version);
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(RefusedFile)!);
            File.WriteAllText(RefusedFile, version);
        }
        catch (Exception) { } // sans le fichier, la question sera simplement reposée
    }

    private static string? ReadFile(string path)
    {
        try { return File.Exists(path) ? File.ReadAllText(path).Trim() : null; }
        catch (Exception) { return null; }
    }

    private static void ForgetRefused()
    {
        try { File.Delete(RefusedFile); }
        catch (Exception) { }
    }

    private void Apply(VelopackAsset pending)
    {
        // Velopack quitte sans fermeture normale : remettre la manette et la souris au repos avant.
        ControllerEffects.StopAll();
        MotionDevice.StopAll();
        Thread.Sleep(150);
        // Rester en arrière-plan si la fenêtre l'était.
        List<string> arguments = [App.RestartArgument];
        if (System.Windows.Application.Current.MainWindow is { IsVisible: false }) arguments.Add(StartupService.BackgroundArgument);
        manager.ApplyUpdatesAndRestart(pending, arguments.ToArray());
    }
    public void Stop()
    {
        timer.Stop();
        timer.Tick -= Timer_Tick;
        cancellation.Cancel();
    }
    private void SetStatus(string status)
    {
        Status = status;
        Changed?.Invoke(this, EventArgs.Empty);
    }
    // ============================================================================
    // FIN FONCTIONNALITÉ : MISES À JOUR GITHUB RELEASES
    // ============================================================================
}
