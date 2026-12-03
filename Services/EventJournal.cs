namespace InputOS.Services;

// ============================================================================
// FONCTIONNALITÉ : JOURNAL DES ÉVÉNEMENTS (EN MÉMOIRE)
// ============================================================================

// 200 derniers événements, perdus à la fermeture. Aucun chemin de périphérique, numéro de série,
// nom de compte ni touche tapée : seulement ce qu'InputOS fait.
public static class EventJournal
{
    private const int Capacity = 200;
    private static readonly Queue<string> entries = new();

    // Peut être déclenché hors du fil de l'interface.
    public static event Action? Changed;

    // La clé est le texte français ; il est traduit à l'ajout.
    public static void Add(string key, params object?[] values)
    {
        string line = $"{DateTime.Now:HH:mm:ss}  {LocalizationService.Tf(key, values)}";
        lock (entries)
        {
            entries.Enqueue(line);
            while (entries.Count > Capacity) entries.Dequeue();
        }
        Changed?.Invoke();
    }

    // Le plus récent en premier.
    public static string Text()
    {
        lock (entries) return string.Join(Environment.NewLine, entries.Reverse());
    }

    public static void Clear()
    {
        lock (entries) entries.Clear();
        Changed?.Invoke();
    }
}

// ============================================================================
// FIN FONCTIONNALITÉ : JOURNAL DES ÉVÉNEMENTS
// ============================================================================
