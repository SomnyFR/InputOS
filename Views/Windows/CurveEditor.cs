using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;
using InputOS.Services;
using static InputOS.Services.LocalizationService;
using Brush = System.Windows.Media.Brush;
using ComboBox = System.Windows.Controls.ComboBox;
using Point = System.Windows.Point;

namespace InputOS;

// Courbe d'un stick : liste (linéaire, douce, agressive, personnalisée) et graphique avec 3 points à faire glisser.
// En abscisse la course du stick, en ordonnée la sortie. Glisser un point passe en « Personnalisée ».
public sealed class CurveEditor : StackPanel
{
    private const double Size = 170;

    private readonly ComboBox list = new();
    private readonly Polyline line = new() { StrokeThickness = 2 };
    private readonly Ellipse[] handles = [Dot(14), Dot(14), Dot(14)];
    private readonly Ellipse live = Dot(8);
    private double[] custom;

    public event Action? Changed;

    public int Curve => list.SelectedIndex;
    public double[] Points => (double[])custom.Clone();

    public CurveEditor(string title, int curve, double[]? points)
    {
        custom = points is { Length: 3 } ? points.Select(v => Math.Clamp(v, 0, 1)).ToArray() : [0.25, 0.5, 0.75];
        Margin = new Thickness(0, 0, 0, 4);

        foreach (string label in new[] { "Linéaire", "Douce", "Agressive", "Personnalisée" })
            list.Items.Add(new ComboBoxItem { Content = Tr(label) });
        list.SelectedIndex = Math.Clamp(curve, 0, AxisSettingsService.CustomCurve);
        list.SelectionChanged += (_, _) => { Draw(); Changed?.Invoke(); };

        Brush accent = Resource("AppAccentBrush"), border = Resource("AppBorderBrush");
        line.Stroke = accent;
        live.Fill = Brushes.White;
        live.Visibility = Visibility.Collapsed;

        Canvas canvas = new() { Width = Size, Height = Size, Background = Brushes.Transparent };
        for (int i = 1; i < 4; i++)
        {
            canvas.Children.Add(new Line { X1 = Size * i / 4, X2 = Size * i / 4, Y2 = Size, Stroke = border });
            canvas.Children.Add(new Line { Y1 = Size * i / 4, Y2 = Size * i / 4, X2 = Size, Stroke = border });
        }
        // Diagonale de référence (linéaire).
        canvas.Children.Add(new Line { Y1 = Size, X2 = Size, Stroke = Resource("AppSecondaryTextBrush"), StrokeDashArray = [3, 3], Opacity = 0.5 });
        canvas.Children.Add(line);
        canvas.Children.Add(live);
        for (int i = 0; i < handles.Length; i++)
        {
            int index = i;
            Ellipse handle = handles[i];
            handle.Fill = accent;
            handle.Stroke = Brushes.White;
            handle.StrokeThickness = 2;
            handle.Cursor = System.Windows.Input.Cursors.SizeNS;
            handle.MouseLeftButtonDown += (_, e) => { StartCustom(); handle.CaptureMouse(); e.Handled = true; };
            handle.MouseMove += (_, e) =>
            {
                if (!handle.IsMouseCaptured) return;
                double value = 1 - e.GetPosition(canvas).Y / Size;
                // La courbe reste croissante : un point ne dépasse pas ses voisins.
                custom[index] = Math.Clamp(value, index == 0 ? 0 : custom[index - 1], index == 2 ? 1 : custom[index + 1]);
                Draw();
                Changed?.Invoke();
            };
            handle.MouseLeftButtonUp += (_, _) => handle.ReleaseMouseCapture();
            canvas.Children.Add(handle);
        }

        Children.Add(new TextBlock { Text = Tr(title), FontWeight = FontWeights.SemiBold, HorizontalAlignment = System.Windows.HorizontalAlignment.Center, Margin = new Thickness(0, 0, 0, 6) });
        list.Width = Size;
        Children.Add(list);
        Children.Add(new Border
        {
            Margin = new Thickness(0, 8, 0, 0),
            Padding = new Thickness(8),
            CornerRadius = new CornerRadius(10),
            Background = Resource("AppBackgroundBrush"),
            HorizontalAlignment = System.Windows.HorizontalAlignment.Center,
            Child = canvas
        });
        Draw();
    }

    // Point blanc : position actuelle du stick sur la courbe (masqué au repos).
    public void ShowTravel(double travel)
    {
        live.Visibility = travel > 0.01 ? Visibility.Visible : Visibility.Collapsed;
        travel = Math.Clamp(travel, 0, 1);
        Place(live, travel, AxisSettingsService.Shape(travel, Curve, custom));
    }

    // Passer en personnalisée en partant de la forme actuellement affichée.
    private void StartCustom()
    {
        if (Curve == AxisSettingsService.CustomCurve) return;
        custom = [AxisSettingsService.Shape(0.25, Curve), AxisSettingsService.Shape(0.5, Curve), AxisSettingsService.Shape(0.75, Curve)];
        list.SelectedIndex = AxisSettingsService.CustomCurve;
    }

    private void Draw()
    {
        PointCollection points = [];
        for (int i = 0; i <= 40; i++)
        {
            double travel = i / 40.0;
            points.Add(new Point(travel * Size, (1 - AxisSettingsService.Shape(travel, Curve, custom)) * Size));
        }
        line.Points = points;
        for (int i = 0; i < handles.Length; i++)
        {
            double travel = (i + 1) / 4.0;
            Place(handles[i], travel, AxisSettingsService.Shape(travel, Curve, custom));
        }
    }

    private static void Place(Ellipse dot, double travel, double output)
    {
        Canvas.SetLeft(dot, travel * Size - dot.Width / 2);
        Canvas.SetTop(dot, (1 - output) * Size - dot.Height / 2);
    }

    private static Ellipse Dot(double diameter) => new() { Width = diameter, Height = diameter };

    private static Brush Resource(string key) => (Brush)System.Windows.Application.Current.FindResource(key);
}
