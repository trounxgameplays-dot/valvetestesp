using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;
using System.Windows.Threading;

namespace ProjectB.Overlay;

/// <summary>
/// Offline X-ray scene based only on synthetic targets from the user's
/// SteamValveTrainingLab sample. It is intentionally independent of GSI/game data.
/// </summary>
public partial class EspLabWindow : Window
{
    private const double PlayerX = 165;
    private const double PlayerY = 325;
    private readonly DispatcherTimer _animationTimer = new()
    {
        Interval = TimeSpan.FromMilliseconds(50)
    };
    private readonly Random _random = new();
    private bool _espEnabled;
    private double _phase;
    private double _offsetX1;
    private double _offsetY1;
    private double _offsetX2;
    private double _offsetY2;

    private static readonly Brush GridBrush = MakeBrush(23, 38, 59);
    private static readonly Brush BorderBrushValue = MakeBrush(42, 59, 86);
    private static readonly Brush WallFill = MakeBrush(38, 54, 76);
    private static readonly Brush WallStroke = MakeBrush(96, 115, 141);
    private static readonly Brush TextBrush = MakeBrush(231, 237, 247);
    private static readonly Brush MutedBrush = MakeBrush(145, 162, 187);
    private static readonly Brush CyanBrush = MakeBrush(84, 214, 232);
    private static readonly Brush GreenBrush = MakeBrush(112, 224, 160);
    private static readonly Brush OrangeBrush = MakeBrush(255, 184, 107);

    public EspLabWindow()
    {
        InitializeComponent();
        _animationTimer.Tick += AnimationTimer_Tick;
        UpdateMode();
    }

    private void Window_Loaded(object sender, RoutedEventArgs e)
    {
        App.Log("ESP Lab loaded: synthetic offline scene.");
        DrawScene();
        _animationTimer.Start();
    }

    private void Window_Closed(object? sender, EventArgs e)
    {
        _animationTimer.Stop();
        App.Log("ESP Lab closed.");
    }

    private void AnimationTimer_Tick(object? sender, EventArgs e)
    {
        _phase += 0.035;
        DrawScene();
    }

    private void EspToggleButton_Click(object sender, RoutedEventArgs e)
    {
        ToggleEsp();
    }

    private void RandomizeButton_Click(object sender, RoutedEventArgs e)
    {
        RandomizeTargets();
    }

    private void CloseButton_Click(object sender, RoutedEventArgs e)
    {
        Close();
    }

    private void Window_PreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.F1)
        {
            ToggleEsp();
            e.Handled = true;
        }
        else if (e.Key == Key.R)
        {
            RandomizeTargets();
            e.Handled = true;
        }
        else if (e.Key == Key.Escape)
        {
            Close();
            e.Handled = true;
        }
    }

    private void ToggleEsp()
    {
        _espEnabled = !_espEnabled;
        UpdateMode();
        DrawScene();
        App.Log($"ESP Lab mode changed: enabled={_espEnabled}.");
    }

    private void RandomizeTargets()
    {
        _offsetX1 = _random.Next(-28, 29);
        _offsetY1 = _random.Next(-22, 23);
        _offsetX2 = _random.Next(-28, 29);
        _offsetY2 = _random.Next(-22, 23);
        _phase = _random.NextDouble() * Math.Tau;
        DrawScene();
    }

    private void UpdateMode()
    {
        ModeText.Text = _espEnabled ? "ESP ATIVO · X-RAY" : "ESP DESATIVADO";
        ModeText.Foreground = _espEnabled ? OrangeBrush : GreenBrush;
        ModeText.Parent.SetValue(Border.BackgroundProperty,
            _espEnabled ? MakeBrush(74, 52, 32) : MakeBrush(25, 58, 50));
        EspToggleButton.Content = _espEnabled ? "DESATIVAR ESP  [F1]" : "ATIVAR ESP  [F1]";
        EspToggleButton.Background = _espEnabled ? MakeBrush(74, 52, 32) : MakeBrush(22, 68, 90);
        EspToggleButton.BorderBrush = _espEnabled ? OrangeBrush : MakeBrush(42, 135, 159);
        EspToggleButton.Foreground = _espEnabled ? MakeBrush(255, 224, 190) : MakeBrush(232, 251, 255);
    }

    private void DrawScene()
    {
        SceneCanvas.Children.Clear();
        DrawGrid();
        AddText("ZONA DE TESTE  /  ENTIDADES SINTÉTICAS", 50, 42, MutedBrush, 9, true);

        // Same fictional obstacles and target zones as SteamValveTrainingLab.
        DrawWall(405, 155, 545, 355, "OBSTÁCULO A");
        DrawWall(760, 82, 855, 245, "OBSTÁCULO B");

        var player = (X: PlayerX, Y: PlayerY);
        var visibleX = 290 + Math.Sin(_phase * 0.55) * 7;
        var visibleY = 160 + Math.Cos(_phase * 0.47) * 5;
        AddLine(player.X + 15, player.Y - 5, visibleX - 15, visibleY + 5,
            MakeBrush(50, 107, 102), 2, true);
        DrawPlayer(player.X, player.Y);
        DrawTarget(visibleX, visibleY, "BOT VISÍVEL", GreenBrush, false, null);

        if (_espEnabled)
        {
            var targetOne = (
                X: 650 + _offsetX1 + Math.Sin(_phase) * 22,
                Y: 275 + _offsetY1 + Math.Cos(_phase * 0.82) * 15);
            var targetTwo = (
                X: 900 + _offsetX2 + Math.Sin(_phase * 0.73 + 1.1) * 24,
                Y: 155 + _offsetY2 + Math.Cos(_phase * 0.91 + 0.4) * 17);

            AddLine(player.X + 14, player.Y - 5, targetOne.X, targetOne.Y,
                OrangeBrush, 1.5, true);
            AddLine(player.X + 14, player.Y - 5, targetTwo.X, targetTwo.Y,
                OrangeBrush, 1.5, true);
            DrawTarget(targetOne.X, targetOne.Y, "BOT OCULTO 01", OrangeBrush, true,
                "ATRÁS DO OBSTÁCULO A");
            DrawTarget(targetTwo.X, targetTwo.Y, "BOT OCULTO 02", OrangeBrush, true,
                "ATRÁS DO OBSTÁCULO B");
            AddText("X-RAY ATIVO  ·  2 ALVOS SINTÉTICOS", 50, 78, OrangeBrush, 9, true);
        }
        else
        {
            AddText("2 ALVOS FICTÍCIOS OCULTOS", 730, 430, MutedBrush, 10, true);
            AddText("Ative ESP para revelar os marcadores de teste atrás dos obstáculos",
                50, 78, MutedBrush, 9, false);
        }

        AddText("Cenário ilustrativo — não representa uma partida real", 50, 462,
            MakeBrush(113, 132, 158), 9, false);
    }

    private void DrawGrid()
    {
        for (var x = 30; x < 1060; x += 40)
            AddLine(x, 20, x, 485, GridBrush, 1);
        for (var y = 20; y < 486; y += 40)
            AddLine(30, y, 1050, y, GridBrush, 1);

        var frame = new Rectangle
        {
            Width = 1020,
            Height = 465,
            Stroke = BorderBrushValue,
            StrokeThickness = 1,
            Fill = Brushes.Transparent
        };
        Canvas.SetLeft(frame, 30);
        Canvas.SetTop(frame, 20);
        SceneCanvas.Children.Add(frame);
    }

    private void DrawWall(double x1, double y1, double x2, double y2, string label)
    {
        var wall = new Rectangle
        {
            Width = x2 - x1,
            Height = y2 - y1,
            Fill = WallFill,
            Stroke = WallStroke,
            StrokeThickness = 2
        };
        Canvas.SetLeft(wall, x1);
        Canvas.SetTop(wall, y1);
        SceneCanvas.Children.Add(wall);

        AddLine(x1 + 8, y1 + 8, x2 - 8, y1 + 8, MakeBrush(60, 82, 111), 2);
        AddText(label, (x1 + x2) / 2 - 44, (y1 + y2) / 2 - 7, MutedBrush, 9, true);
    }

    private void DrawPlayer(double x, double y)
    {
        AddEllipse(x - 18, y - 18, 36, 36, MakeBrush(18, 61, 80), CyanBrush, 3);
        AddEllipse(x - 5, y - 5, 10, 10, CyanBrush, Brushes.Transparent, 0);
        AddLine(x + 8, y, x + 30, y - 8, CyanBrush, 3);
        AddText("VOCÊ", x - 18, y + 25, CyanBrush, 10, true);
    }

    private void DrawTarget(
        double x,
        double y,
        string label,
        Brush color,
        bool hidden,
        string? subtitle)
    {
        // ESP-style 2D box around a synthetic target. Dashed orange boxes
        // are the two lab-only entities located beyond the wall geometry.
        var box = new Rectangle
        {
            Width = hidden ? 36 : 34,
            Height = hidden ? 66 : 58,
            Stroke = color,
            StrokeThickness = 2,
            StrokeDashArray = hidden ? new DoubleCollection { 5, 4 } : null,
            Fill = Brushes.Transparent
        };
        Canvas.SetLeft(box, x - (hidden ? 18 : 17));
        Canvas.SetTop(box, y - (hidden ? 38 : 34));
        SceneCanvas.Children.Add(box);

        AddEllipse(x - 5, y - 5, 10, 10, color, Brushes.Transparent, 0);
        AddLine(x - 24, y, x + 24, y, color, 1.2);
        AddLine(x, y - 24, x, y + 24, color, 1.2);
        AddText(label, x - 55, y + 34, color, 9, true);
        if (subtitle is not null)
            AddText(subtitle, x - 60, y - 56, color, 8, true);
    }

    private void AddEllipse(double x, double y, double width, double height,
        Brush fill, Brush stroke, double strokeWidth)
    {
        var shape = new Ellipse
        {
            Width = width,
            Height = height,
            Fill = fill,
            Stroke = stroke,
            StrokeThickness = strokeWidth
        };
        Canvas.SetLeft(shape, x);
        Canvas.SetTop(shape, y);
        SceneCanvas.Children.Add(shape);
    }

    private void AddLine(double x1, double y1, double x2, double y2,
        Brush stroke, double thickness, bool dashed = false)
    {
        var line = new Line
        {
            X1 = x1,
            Y1 = y1,
            X2 = x2,
            Y2 = y2,
            Stroke = stroke,
            StrokeThickness = thickness
        };
        if (dashed)
            line.StrokeDashArray = new DoubleCollection { 4, 5 };
        SceneCanvas.Children.Add(line);
    }

    private void AddText(string value, double x, double y, Brush foreground,
        double size, bool bold)
    {
        var label = new TextBlock
        {
            Text = value,
            Foreground = foreground,
            FontFamily = new FontFamily("Segoe UI"),
            FontSize = size,
            FontWeight = bold ? FontWeights.Bold : FontWeights.Normal
        };
        Canvas.SetLeft(label, x);
        Canvas.SetTop(label, y);
        SceneCanvas.Children.Add(label);
    }

    private static SolidColorBrush MakeBrush(byte r, byte g, byte b) =>
        new(Color.FromRgb(r, g, b));
}