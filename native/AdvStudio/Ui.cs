using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Effects;
using System.Windows.Shapes;

namespace AdvStudio;

public static class Ui
{
    public static Brush Brush(string key) => (Brush)Application.Current.Resources[key];

    public static CornerRadius Radius => (CornerRadius)Application.Current.Resources["Radius"];

    public static TextBlock Text(string text, string style = "Body", double? size = null)
    {
        var block = new TextBlock { Text = text, TextWrapping = TextWrapping.Wrap };
        if (Application.Current.Resources[style] is Style s) block.Style = s;
        if (size.HasValue) block.FontSize = size.Value;
        return block;
    }

    public static TextBlock Icon(string glyph, double size = 18, string colorKey = "DimBrush")
    {
        return new TextBlock
        {
            Text = glyph,
            FontFamily = new FontFamily("Segoe MDL2 Assets"),
            FontSize = size,
            Foreground = Brush(colorKey),
            VerticalAlignment = VerticalAlignment.Center,
            HorizontalAlignment = HorizontalAlignment.Center,
        };
    }

    public static StackPanel Stack(double spacing = 8, Orientation orientation = Orientation.Vertical)
    {
        return new StackPanel { Orientation = orientation, Margin = new Thickness(0) };
    }

    private static T With<T>(this T value, Action<T> action)
    {
        action(value);
        return value;
    }

    public static Border Card(UIElement child, double padding = 18, string? backgroundKey = null)
    {
        var border = new Border
        {
            Background = Brush(backgroundKey ?? "SurfaceBrush"),
            BorderBrush = Brush("BorderBrush"),
            BorderThickness = new Thickness(1),
            CornerRadius = Radius,
            Padding = new Thickness(padding),
            Child = child,
        };
        return border;
    }

    public static Border Glass(UIElement child, double padding = 18)
    {
        if (!AppState.Themes.Current.Components.Glass) return Card(child, padding);
        var border = Card(child, padding, "GlassBrush");
        border.Effect = new DropShadowEffect
        {
            BlurRadius = 34,
            ShadowDepth = 0,
            Opacity = 0.18,
            Color = Color.FromRgb(0x7C, 0x5C, 0xFF),
        };
        return border;
    }

    public static Button MakeButton(string text, string style, RoutedEventHandler? click = null)
    {
        var button = new Button { Content = text };
        if (Application.Current.Resources[style] is Style s) button.Style = s;
        if (click != null) button.Click += click;
        return button;
    }

    public static Button IconButton(string glyph, RoutedEventHandler? click = null, string? tooltip = null)
    {
        var button = new Button { Content = Icon(glyph, 16) };
        if (Application.Current.Resources["IconButton"] is Style s) button.Style = s;
        if (click != null) button.Click += click;
        if (tooltip != null) button.ToolTip = tooltip;
        return button;
    }

    public static Border Badge(string text, string colorKey = "BrandBrush")
    {
        var color = ((SolidColorBrush)Brush(colorKey)).Color;
        return new Border
        {
            Background = new SolidColorBrush(Color.FromArgb(38, color.R, color.G, color.B)),
            BorderBrush = new SolidColorBrush(Color.FromArgb(80, color.R, color.G, color.B)),
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(99),
            Padding = new Thickness(9, 3, 9, 3),
            Child = new TextBlock
            {
                Text = text,
                FontSize = 11,
                Foreground = new SolidColorBrush(color),
                FontFamily = new FontFamily("Microsoft YaHei UI"),
            },
        };
    }

    public static Border Divider(double margin = 14)
    {
        return new Border
        {
            Height = 1,
            Background = Brush("BorderBrush"),
            Margin = new Thickness(0, margin, 0, margin),
        };
    }

    public static Border SpotlightCard(UIElement content, out Border glow)
    {
        if (!AppState.Themes.Current.Components.Spotlight)
        {
            glow = new Border { Opacity = 0 };
            return Card(content, 20);
        }
        var overlay = new Border
        {
            CornerRadius = Radius,
            Opacity = 0,
            IsHitTestVisible = false,
        };
        glow = overlay;
        var grid = new Grid();
        grid.Children.Add(overlay);
        grid.Children.Add(content);

        var card = new Border
        {
            Background = Brush("SurfaceBrush"),
            BorderBrush = Brush("BorderBrush"),
            BorderThickness = new Thickness(1),
            CornerRadius = Radius,
            Padding = new Thickness(20),
            Child = grid,
            RenderTransform = new TranslateTransform(),
            Effect = new DropShadowEffect
            {
                BlurRadius = 28,
                ShadowDepth = 7,
                Opacity = 0.22,
                Color = Colors.Black,
            },
        };

        var translate = (TranslateTransform)card.RenderTransform;
        card.MouseMove += (_, e) =>
        {
            if (card.ActualWidth <= 1 || card.ActualHeight <= 1) return;
            var p = e.GetPosition(card);
            var brand = ((SolidColorBrush)Brush("BrandBrush")).Color;
            var brush = new RadialGradientBrush
            {
                Center = new Point(p.X / card.ActualWidth, p.Y / card.ActualHeight),
                GradientOrigin = new Point(p.X / card.ActualWidth, p.Y / card.ActualHeight),
                RadiusX = 0.65,
                RadiusY = 0.65,
            };
            brush.GradientStops.Add(new GradientStop(Color.FromArgb(70, brand.R, brand.G, brand.B), 0));
            brush.GradientStops.Add(new GradientStop(Color.FromArgb(0, brand.R, brand.G, brand.B), 1));
            overlay.Background = brush;
        };
        card.MouseEnter += (_, _) =>
        {
            overlay.BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation(1, TimeSpan.FromMilliseconds(220)));
            translate.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(-3, TimeSpan.FromMilliseconds(220)));
            var brand = ((SolidColorBrush)Brush("BrandBrush")).Color;
            card.BorderBrush = new SolidColorBrush(Color.FromArgb(110, brand.R, brand.G, brand.B));
        };
        card.MouseLeave += (_, _) =>
        {
            overlay.BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation(0, TimeSpan.FromMilliseconds(260)));
            translate.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(0, TimeSpan.FromMilliseconds(260)));
            card.BorderBrush = Brush("BorderBrush");
        };
        return card;
    }

    public static Border GlowDot(Color color, double size)
    {
        var ellipse = new Ellipse
        {
            Width = size,
            Height = size,
            Fill = new SolidColorBrush(color),
            Effect = new BlurEffect { Radius = size * 0.55 },
            Opacity = 0.5,
            IsHitTestVisible = false,
        };
        return new Border { Child = ellipse, IsHitTestVisible = false };
    }
}
