using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Shapes;
using System.Windows.Controls;
using System.Windows.Threading;
using ProjectB.Contracts;

namespace ProjectB.Overlay;

/// <summary>
/// Transparent screen-space overlay. It receives enemy bots and only human players whose
/// full-body line of sight was confirmed by the dedicated server. No client process is inspected.
/// </summary>
public partial class BotEspOverlayWindow : Window
{
    private const int GwlExStyle = -20;
    private const long WsExTransparent = 0x00000020L;
    private const long WsExToolWindow = 0x00000080L;
    private readonly DispatcherTimer _renderTimer = new() { Interval = TimeSpan.FromMilliseconds(33) };
    private BotEspSnapshot? _snapshot;
    private DateTimeOffset _receivedAtUtc;
    private HwndSource? _source;

    private static readonly Brush TextBrush = new SolidColorBrush(Color.FromRgb(230, 239, 250));
    private static readonly Brush MutedBrush = new SolidColorBrush(Color.FromRgb(148, 163, 184));
    private static readonly Brush CtBrush = new SolidColorBrush(Color.FromRgb(80, 190, 255));
    private static readonly Brush TBrush = new SolidColorBrush(Color.FromRgb(255, 174, 92));

    public BotEspOverlayWindow()
    {
        InitializeComponent();
        _renderTimer.Tick += (_, _) => RenderSnapshot();
    }

    public void SetSnapshot(BotEspSnapshot snapshot)
    {
        _snapshot = snapshot;
        _receivedAtUtc = DateTimeOffset.UtcNow;
        if (IsVisible)
            RenderSnapshot();
    }

    private void Window_Loaded(object sender, RoutedEventArgs e)
    {
        Left = SystemParameters.VirtualScreenLeft;
        Top = SystemParameters.VirtualScreenTop;
        Width = SystemParameters.VirtualScreenWidth;
        Height = SystemParameters.VirtualScreenHeight;

        var handle = new WindowInteropHelper(this).Handle;
        _source = HwndSource.FromHwnd(handle);
        try
        {
            var style = GetWindowLongPtr(handle, GwlExStyle).ToInt64();
            var result = SetWindowLongPtr(
                handle, GwlExStyle, new IntPtr(style | WsExTransparent | WsExToolWindow));
            var error = Marshal.GetLastWin32Error();
            if (result == IntPtr.Zero && error != 0)
                throw new Win32Exception(error);
        }
        catch (Exception exception)
        {
            App.Log($"Bot ESP click-through style could not be applied: {exception}");
        }

        _renderTimer.Start();
        RenderSnapshot();
    }

    private void Window_Closed(object? sender, EventArgs e)
    {
        _renderTimer.Stop();
        _source = null;
    }

    private void RenderSnapshot()
    {
        OverlayCanvas.Children.Clear();

        var snapshot = _snapshot;
        if (snapshot is null ||
            DateTimeOffset.UtcNow - _receivedAtUtc > TimeSpan.FromMilliseconds(1500))
        {
            AddStatus("PROJECT B · BOT ESP · AGUARDANDO SERVIDOR DE TESTE");
            return;
        }

        var botCount = snapshot.EnemyBots.Count;
        var playerCount = snapshot.VisibleEnemyPlayers.Count;
        if (botCount == 0 && playerCount == 0)
        {
            AddStatus(`${snapshot.ObserverDisplayName}  ·  NENHUM ALVO VISÍVEL`);
            return;
        }

        AddStatus(`${snapshot.ObserverDisplayName}  ·  ${botCount} BOTS  ·  ${playerCount} PLAYERS VISÍVEIS`);

        var width = ActualWidth > 0 ? ActualWidth : SystemParameters.VirtualScreenWidth;
        var height = ActualHeight > 0 ? ActualHeight : SystemParameters.VirtualScreenHeight;
        foreach (var bot in snapshot.EnemyBots)
            DrawTarget(snapshot.Camera, bot, "BOT", width, height);

        foreach (var player in snapshot.VisibleEnemyPlayers)
        {
            var target = new BotEspTarget
            {
                BotId = player.PlayerId,
                DisplayName = player.DisplayName,
                Team = player.Team,
                OriginX = player.OriginX,
                OriginY = player.OriginY,
                OriginZ = player.OriginZ,
                MinsX = player.MinsX,
                MinsY = player.MinsY,
                MinsZ = player.MinsZ,
                MaxsX = player.MaxsX,
                MaxsY = player.MaxsY,
                MaxsZ = player.MaxsZ,
                Health = player.Health,
                IsAlive = player.IsAlive
            };
            DrawTarget(snapshot.Camera, target, "PLAYER", width, height);
        }
    }

    private void DrawTarget(
        BotEspCamera camera,
        BotEspTarget target,
        string kind,
        double width,
        double height)
    {
        if (!TryProjectBot(camera, target, width, height, out var rect))
            return;

        var brush = string.Equals(target.Team, "CT", StringComparison.Ordinal)
            ? CtBrush
            : TBrush;

        var box = new Rectangle
        {
            Width = rect.Width,
            Height = rect.Height,
            Stroke = brush,
            StrokeThickness = 2,
            Fill = new SolidColorBrush(Color.FromArgb(15, 255, 255, 255)),
            IsHitTestVisible = false
        };
        Canvas.SetLeft(box, rect.Left);
        Canvas.SetTop(box, rect.Top);
        OverlayCanvas.Children.Add(box);

        var label = new TextBlock
        {
            Text = `${kind}  ${target.DisplayName}  ·  HP ${target.Health}`,
            Foreground = brush,
            Background = new SolidColorBrush(Color.FromArgb(185, 10, 18, 32)),
            FontFamily = new FontFamily("Segoe UI"),
            FontSize = 13,
            FontWeight = FontWeights.Bold,
            Padding = new Thickness(5, 2, 5, 2),
            IsHitTestVisible = false
        };
        Canvas.SetLeft(label, Math.Max(0, rect.Left));
        Canvas.SetTop(label, Math.Max(30, rect.Top - 25));
        OverlayCanvas.Children.Add(label);
    }

    private static bool TryProjectBot(
        BotEspCamera camera,
        BotEspTarget bot,
        double screenWidth,
        double screenHeight,
        out Rect rectangle)
    {
        rectangle = Rect.Empty;
        var yaw = camera.Yaw * Math.PI / 180.0;
        var pitch = camera.Pitch * Math.PI / 180.0;

        var cosYaw = Math.Cos(yaw);
        var sinYaw = Math.Sin(yaw);
        var cosPitch = Math.Cos(pitch);
        var sinPitch = Math.Sin(pitch);

        var forwardX = cosPitch * cosYaw;
        var forwardY = cosPitch * sinYaw;
        var forwardZ = -sinPitch;

        var rightX = -sinYaw;
        var rightY = cosYaw;
        const double rightZ = 0;

        var upX = sinPitch * cosYaw;
        var upY = sinPitch * sinYaw;
        var upZ = cosPitch;

        var halfFov = camera.FieldOfView * Math.PI / 360.0;
        var focalLength = screenWidth / (2.0 * Math.Tan(halfFov));
        if (!double.IsFinite(focalLength) || focalLength <= 0)
            return false;

        var minScreenX = double.PositiveInfinity;
        var minScreenY = double.PositiveInfinity;
        var maxScreenX = double.NegativeInfinity;
        var maxScreenY = double.NegativeInfinity;
        var projectedCorners = 0;

        for (var ix = 0; ix < 2; ix++)
        for (var iy = 0; iy < 2; iy++)
        for (var iz = 0; iz < 2; iz++)
        {
            var worldX = bot.OriginX + (ix == 0 ? bot.MinsX : bot.MaxsX);
            var worldY = bot.OriginY + (iy == 0 ? bot.MinsY : bot.MaxsY);
            var worldZ = bot.OriginZ + (iz == 0 ? bot.MinsZ : bot.MaxsZ);

            var dx = worldX - camera.X;
            var dy = worldY - camera.Y;
            var dz = worldZ - camera.Z;

            var depth = (dx * forwardX) + (dy * forwardY) + (dz * forwardZ);
            if (!double.IsFinite(depth) || depth <= 1.0)
                continue;

            var cameraRight = (dx * rightX) + (dy * rightY) + (dz * rightZ);
            var cameraUp = (dx * upX) + (dy * upY) + (dz * upZ);

            var screenX = (screenWidth / 2.0) + (cameraRight * focalLength / depth);
            var screenY = (screenHeight / 2.0) - (cameraUp * focalLength / depth);
            if (!double.IsFinite(screenX) || !double.IsFinite(screenY))
                continue;

            minScreenX = Math.Min(minScreenX, screenX);
            minScreenY = Math.Min(minScreenY, screenY);
            maxScreenX = Math.Max(maxScreenX, screenX);
            maxScreenY = Math.Max(maxScreenY, screenY);
            projectedCorners++;
        }

        if (projectedCorners < 2 ||
            maxScreenX < 0 || maxScreenY < 0 ||
            minScreenX > screenWidth || minScreenY > screenHeight)
            return false;

        var left = Math.Clamp(minScreenX, 0, screenWidth);
        var top = Math.Clamp(minScreenY, 0, screenHeight);
        var right = Math.Clamp(maxScreenX, 0, screenWidth);
        var bottom = Math.Clamp(maxScreenY, 0, screenHeight);
        var boxWidth = right - left;
        var boxHeight = bottom - top;

        if (boxWidth < 2 || boxHeight < 4 || boxWidth > screenWidth || boxHeight > screenHeight)
            return false;

        rectangle = new Rect(left, top, boxWidth, boxHeight);
        return true;
    }

    private void AddStatus(string message)
    {
        var label = new TextBlock
        {
            Text = message,
            Foreground = MutedBrush,
            Background = new SolidColorBrush(Color.FromArgb(175, 10, 18, 32)),
            FontFamily = new FontFamily("Segoe UI"),
            FontSize = 10,
            FontWeight = FontWeights.Bold,
            Padding = new Thickness(8, 4, 8, 4),
            IsHitTestVisible = false
        };
        Canvas.SetLeft(label, 18);
        Canvas.SetTop(label, 18);
        OverlayCanvas.Children.Add(label);
    }

    [DllImport("user32.dll", EntryPoint = "GetWindowLongPtrW", SetLastError = true)]
    private static extern IntPtr GetWindowLongPtr(IntPtr hWnd, int nIndex);

    [DllImport("user32.dll", EntryPoint = "SetWindowLongPtrW", SetLastError = true)]
    private static extern IntPtr SetWindowLongPtr(IntPtr hWnd, int nIndex, IntPtr dwNewLong);
}
