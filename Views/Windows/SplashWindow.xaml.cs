using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Animation;

namespace InputOS;

// ============================================================================
// FONCTIONNALITÉ : ANIMATION DE LANCEMENT (« Input » glisse hors de « OS »)
// ============================================================================
public partial class SplashWindow : Window
{
    public event Action? Finished;

    public SplashWindow()
    {
        InitializeComponent();
        SourceInitialized += (_, _) => App.RoundCorners(new System.Windows.Interop.WindowInteropHelper(this).Handle);
        Loaded += async (_, _) => await PlayAsync();
    }

    // « OS » est déjà là ; « Input » sort d'un seul glissement de derrière lui.
    private async Task PlayAsync()
    {
        double width = PrefixText.ActualWidth;
        PrefixSlide.X = width;
        await Task.Delay(450);
        DoubleAnimation slide = new(width, 0, TimeSpan.FromMilliseconds(1100))
        {
            EasingFunction = new SineEase { EasingMode = EasingMode.EaseInOut }
        };
        // Pas de SetDesiredFrameRate : sans lui, WPF suit l'écran ; une autre cadence fait sauter des images.
        PrefixSlide.BeginAnimation(TranslateTransform.XProperty, slide);
        await Task.Delay(1900);
        Finished?.Invoke();
    }
}
// ============================================================================
// FIN FONCTIONNALITÉ : ANIMATION DE LANCEMENT
// ============================================================================
