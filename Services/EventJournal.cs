using System.IO;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace InputOS.Services;

// ============================================================================
// FONCTIONNALITÉ : JOURNAL DES ÉVÉNEMENTS (UN FICHIER PAR LANCEMENT)
// ============================================================================

// Événements et modifications de réglages. Aucun chemin de périphérique, numéro de série,
// nom de compte ni touche tapée : seulement ce qu'InputOS fait.
public static class EventJournal
{
    private const int KeptFiles = 30;
    private static readonly object gate = new();
    private static string? currentFile;

    public static string Directory { get; set; } = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "InputOS", "journaux");

    // Peut être déclenché hors du fil de l'interface.
    public static event Action? Changed;

    // Fichier du lancement en cours, créé au premier événement.
    public static string CurrentFile
    {
        get
        {
            lock (gate)
                return currentFile ??= Path.Combine(Directory, $"journal_{DateTime.Now:yyyy-MM-dd_HH-mm-ss}_{Environment.ProcessId}.log");
        }
    }

    // La clé est le texte français ; il est traduit à l'ajout.
    public static void Add(string key, params object?[] values) => Write(LocalizationService.Tf(key, values));

    private static void Write(string text)
    {
        lock (gate)
        {
            try
            {
                string file = CurrentFile;
                if (!File.Exists(file)) { System.IO.Directory.CreateDirectory(Directory); Prune(); }
                File.AppendAllText(file, $"{DateTime.Now:HH:mm:ss}  {text}{Environment.NewLine}");
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
        }
        Changed?.Invoke();
    }

    // Les plus récents d'abord ; les plus anciens au-delà de la limite sont supprimés.
    public static string[] Files() => System.IO.Directory.Exists(Directory)
        ? System.IO.Directory.GetFiles(Directory, "journal_*.log").OrderByDescending(Path.GetFileName, StringComparer.Ordinal).ToArray()
        : [];

    private static void Prune()
    {
        foreach (string old in Files().Skip(KeptFiles - 1)) File.Delete(old);
    }

    // Contenu d'un journal, le plus récent en premier.
    public static string Read(string file)
    {
        try { return File.Exists(file) ? string.Join(Environment.NewLine, File.ReadAllLines(file).Reverse()) : ""; }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return ""; }
    }

    public static long GetSize() => Files().Sum(file => new FileInfo(file).Length);

    public static void DeleteAll()
    {
        lock (gate)
            foreach (string file in Files()) File.Delete(file);
        Changed?.Invoke();
    }

    // ---- Modifications de réglages : une ligne par valeur changée. ----

    private static readonly Dictionary<string, string> Labels = new()
    {
        ["Color"] = "couleur", ["Brightness"] = "luminosité", ["BarMode"] = "mode de la barre", ["PlayerLed"] = "LED joueur",
        ["MicMode"] = "LED du micro", ["Name"] = "nom", ["LeftDeadzone"] = "zone morte gauche", ["RightDeadzone"] = "zone morte droite",
        ["LeftCurve"] = "courbe gauche", ["RightCurve"] = "courbe droite", ["LeftPoints"] = "points de la courbe gauche",
        ["RightPoints"] = "points de la courbe droite", ["TriggerStart"] = "début de course des gâchettes",
        ["InvertLeftY"] = "axe Y gauche inversé", ["InvertRightY"] = "axe Y droit inversé", ["TouchMouse"] = "pavé en souris",
        ["TouchSpeed"] = "vitesse du pointeur", ["Tap"] = "toucher bref", ["Scroll"] = "défilement", ["GyroMode"] = "gyroscope",
        ["GyroSpeed"] = "sensibilité du gyroscope", ["GyroInvertY"] = "visée verticale inversée", ["LeftMotor"] = "moteur gauche",
        ["RightMotor"] = "moteur droit", ["LeftTriggerMotor"] = "moteur de la gâchette gauche", ["RightTriggerMotor"] = "moteur de la gâchette droite", ["Left"] = "gâchette L2", ["Right"] = "gâchette R2", ["CloseToTray"] = "fermer vers la zone de notification",
        ["DebugMode"] = "mode debug", ["Language"] = "langue", ["Effect"] = "effet", ["Start"] = "début", ["Force"] = "force", ["Speed"] = "vitesse"
    };

    // Valeurs des listes, affichées en clair.
    private static readonly Dictionary<string, string[]> Choices = new()
    {
        ["BarMode"] = ["Couleur fixe", "Pulsation", "Clignotement lent", "Clignotement rapide", "Arc-en-ciel", "Suivi du son du PC", "Rouge quand le micro de Windows est coupé"],
        ["PlayerLed"] = ["Inchangées", "Joueur 1", "Joueur 2", "Joueur 3", "Joueur 4", "Éteintes"],
        ["MicMode"] = ["Inchangée", "Éteinte", "Allumée", "Pulsation", "Clignotement lent", "Clignotement rapide", "Suivi du son du PC", "Allumée quand le micro de Windows est coupé"],
        ["LeftCurve"] = ["Linéaire", "Douce", "Agressive", "Personnalisée"],
        ["RightCurve"] = ["Linéaire", "Douce", "Agressive", "Personnalisée"],
        ["GyroMode"] = ["Désactivé", "Toujours actif", "En maintenant L2", "En maintenant R2", "En touchant le pavé tactile"],
        ["Effect"] = ["Désactivées", "Résistance", "Cran (arme)", "Vibration"]
    };

    // Page du menu où se trouve chaque réglage, quand un même fichier en couvre plusieurs.
    private static readonly Dictionary<string, string> Pages = new()
    {
        ["LeftMotor"] = "Vibrations", ["RightMotor"] = "Vibrations", ["LeftTriggerMotor"] = "Vibrations", ["RightTriggerMotor"] = "Vibrations", ["Left"] = "Gâchettes", ["Right"] = "Gâchettes",
        ["TouchMouse"] = "Pavé tactile", ["TouchSpeed"] = "Pavé tactile", ["Tap"] = "Pavé tactile", ["Scroll"] = "Pavé tactile",
        ["GyroMode"] = "Gyroscope", ["GyroSpeed"] = "Gyroscope", ["GyroInvertY"] = "Gyroscope"
    };

    // category : page par défaut des réglages comparés.
    public static void Changes(string category, object before, object after)
    {
        try
        {
            Compare(category, "", JsonSerializer.SerializeToNode(before, before.GetType()) as JsonObject,
                JsonSerializer.SerializeToNode(after, after.GetType()) as JsonObject);
        }
        catch (Exception e) when (e is JsonException or NotSupportedException) { }
    }

    private static void Compare(string category, string prefix, JsonObject? before, JsonObject? after)
    {
        if (after == null) return;
        foreach ((string key, JsonNode? value) in after)
        {
            // Seuls les réglages connus sont notés (ni numéro de version ni liste interne).
            if (!Labels.TryGetValue(key, out string? label)) continue;
            JsonNode? old = before?[key];
            if (JsonNode.DeepEquals(old, value)) continue;
            string name = prefix + LocalizationService.Tr(label);
            string page = Pages.GetValueOrDefault(key, category);
            if (value is JsonObject child) Compare(page, name + ", ", old as JsonObject, child);
            else Write($"{LocalizationService.Tr(page)} — {name} : {Show(key, old)} → {Show(key, value)}");
        }
    }

    private static string Show(string key, JsonNode? value)
    {
        if (value == null) return "—";
        if (Choices.TryGetValue(key, out string[]? names) && value is JsonValue number && number.TryGetValue(out int index) &&
            index >= 0 && index < names.Length) return LocalizationService.Tr(names[index]);
        if (value is JsonValue flag && flag.TryGetValue(out bool on)) return LocalizationService.Tr(on ? "oui" : "non");
        if (value is JsonValue real && real.TryGetValue(out double amount)) return amount.ToString("0.##");
        if (value is JsonArray list) return string.Join(" / ", list.Select(item => item is JsonValue v && v.TryGetValue(out double d) ? d.ToString("0.##") : "?"));
        return value.ToString();
    }
}

// ============================================================================
// FIN FONCTIONNALITÉ : JOURNAL DES ÉVÉNEMENTS
// ============================================================================
