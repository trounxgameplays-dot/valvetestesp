using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Media;
using System.Windows.Shapes;
using System.Windows.Threading;
using ProjectB.Contracts;

namespace ProjectB.Desktop;

public partial class MainWindow : Window
{
    private readonly HttpClient _http = new() { Timeout = TimeSpan.FromSeconds(3) };
    private readonly ObservableCollection<PlayerRow> _players = new();
    private readonly DispatcherTimer _timer = new() { Interval = TimeSpan.FromMilliseconds(500) };
    private readonly string _baseUrl = Environment.GetEnvironmentVariable("PROJECTB_API_URL") ?? "http://127.0.0.1:5098/";
    private ICollectionView? _playersView;
    private MatchSnapshot? _lastSnapshot;
    private string? _selectedPlayerId;
    private bool _polling;

    public MainWindow()
    {
        InitializeComponent();

        _playersView = CollectionViewSource.GetDefaultView(_players);
        _playersView.Filter = FilterPlayer;
        PlayersList.ItemsSource = _playersView;

        var token = Environment.GetEnvironmentVariable("PROJECTB_API_TOKEN");
        if (!string.IsNullOrWhiteSpace(token))
            _http.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token.Trim());

        Loaded += async (_, _) =>
        {
            _timer.Start();
            await PollAsync();
        };
        Closed += (_, _) =>
        {
            _timer.Stop();
            _http.Dispose();
        };
        _timer.Tick += async (_, _) => await PollAsync();
        SizeChanged += (_, _) => DrawPlayers();
        MapCanvas.SizeChanged += (_, _) => DrawPlayers();
    }

    private async Task PollAsync()
    {
        if (_polling) return;
        _polling = true;

        try
        {
            if (_http.DefaultRequestHeaders.Authorization is null)
            {
                SetStatus("API TOKEN NOT SET", "#F59E0B");
                LastUpdateText.Text = "Set PROJECTB_API_TOKEN before launch.";
                return;
            }

            using var response = await _http.GetAsync(new Uri(new Uri(_baseUrl), "api/v1/snapshot"));

            if (response.StatusCode == System.Net.HttpStatusCode.Unauthorized)
            {
                SetStatus("AUTHENTICATION FAILED", "#F97316");
                LastUpdateText.Text = "The API rejected the configured bearer token.";
                return;
            }

            if (response.StatusCode == System.Net.HttpStatusCode.NoContent)
            {
                ClearSnapshot();
                SetStatus("API ONLINE · WAITING FOR DATA", "#60A5FA");
                LastUpdateText.Text = "API reachable. No snapshot has been published.";
                return;
            }

            response.EnsureSuccessStatusCode();
            var snapshot = await response.Content.ReadFromJsonAsync<MatchSnapshot>();

            if (snapshot is null)
            {
                SetStatus("EMPTY API RESPONSE", "#F59E0B");
                return;
            }

            var validationErrors = SnapshotValidator.Validate(snapshot);
            if (validationErrors.Count > 0)
            {
                SetStatus("INVALID SERVER SNAPSHOT", "#F97316");
                LastUpdateText.Text = validationErrors[0];
                return;
            }

            if (_lastSnapshot is null ||
                !string.Equals(_lastSnapshot.MatchId, snapshot.MatchId, StringComparison.Ordinal) ||
                _lastSnapshot.Tick != snapshot.Tick ||
                _lastSnapshot.CapturedAtUtc != snapshot.CapturedAtUtc)
            {
                UpdateSnapshot(snapshot);
            }

            UpdateFreshness(snapshot);
        }
        catch (Exception ex) when (
            ex is HttpRequestException or
            TaskCanceledException or
            InvalidOperationException or
            UriFormatException or
            JsonException)
        {
            SetStatus("API DISCONNECTED", "#F97316");
            MetricAge.Text = "Offline";
            LastUpdateText.Text = ex is TaskCanceledException
                ? "API request timed out."
                : "Cannot reach the configured telemetry API.";
        }
        finally
        {
            _polling = false;
        }
    }

    private void UpdateSnapshot(MatchSnapshot snapshot)
    {
        _lastSnapshot = snapshot;
        MapMeta.Text = $"{snapshot.MapName}   /   MATCH {snapshot.MatchId}";
        TickText.Text = $"TICK {snapshot.Tick:N0}";
        ServerMeta.Text = $"SERVER {snapshot.ServerId}";
        MetricPlayers.Text = snapshot.Players.Count.ToString();
        MetricAlive.Text = snapshot.Players.Count(p => p.IsAlive).ToString();
        MetricTick.Text = snapshot.Tick.ToString("N0");
        PlayerCount.Text = $"{snapshot.Players.Count} PLAYERS  ·  {snapshot.Players.Count(p => p.IsAlive)} ALIVE";

        _players.Clear();
        foreach (var player in snapshot.Players
                     .OrderBy(p => p.Team, StringComparer.Ordinal)
                     .ThenBy(p => p.DisplayName, StringComparer.OrdinalIgnoreCase))
        {
            _players.Add(new PlayerRow(
                player.PlayerId,
                player.DisplayName,
                player.Team,
                player.Health,
                player.Armor,
                player.IsAlive ? "ALIVE" : "DEAD",
                TeamBrush(player.Team),
                player.IsAlive ? AliveBrush : DeadBrush));
        }

        _playersView?.Refresh();
        EmptyState.Visibility = snapshot.Players.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        LastUpdateText.Text = $"Server time: {snapshot.CapturedAtUtc.ToLocalTime():HH:mm:ss.fff}";
        DrawPlayers();
    }

    private void UpdateFreshness(MatchSnapshot snapshot)
    {
        var age = DateTimeOffset.UtcNow - snapshot.CapturedAtUtc;
        if (age < TimeSpan.FromSeconds(-10))
        {
            MetricAge.Text = "Clock skew";
            SetStatus("SERVER CLOCK AHEAD", "#F59E0B");
            return;
        }

        if (age < TimeSpan.Zero) age = TimeSpan.Zero;
        MetricAge.Text = age.TotalSeconds < 10
            ? $"{age.TotalSeconds:0.0}s"
            : $"{age.TotalSeconds:0}s";

        if (age <= TimeSpan.FromSeconds(2))
            SetStatus("LIVE TELEMETRY", "#22C55E");
        else if (age <= TimeSpan.FromSeconds(5))
            SetStatus("TELEMETRY DELAYED", "#F59E0B");
        else
            SetStatus("SNAPSHOT STALE", "#F97316");
    }

    private void ClearSnapshot()
    {
        if (_lastSnapshot is null) return;

        _lastSnapshot = null;
        _selectedPlayerId = null;
        _currentPlayersClear();
        _players.Clear();
        _playersView?.Refresh();
        EmptyState.Visibility = Visibility.Visible;
        MapMeta.Text = "Waiting for authorized server telemetry";
        TickText.Text = "TICK —";
        ServerMeta.Text = "SERVER —";
        PlayerCount.Text = "0 PLAYERS";
        MetricPlayers.Text = "—";
        MetricAlive.Text = "—";
        MetricTick.Text = "—";
        MetricAge.Text = "Waiting";
        DrawPlayers();
    }

    // The map only renders rows received from the validated server snapshot.
    private void _currentPlayersClear() { }

    private bool FilterPlayer(object item)
    {
        if (item is not PlayerRow player) return false;

        var selectedTeam = (TeamFilter.SelectedItem as ComboBoxItem)?.Tag?.ToString() ?? "ALL";
        if (selectedTeam != "ALL" && !string.Equals(player.Team, selectedTeam, StringComparison.Ordinal))
            return false;

        var query = PlayerSearch?.Text?.Trim();
        if (string.IsNullOrEmpty(query)) return true;

        return player.DisplayName.Contains(query, StringComparison.OrdinalIgnoreCase) ||
               player.PlayerId.Contains(query, StringComparison.OrdinalIgnoreCase);
    }

    private void PlayerSearch_TextChanged(object sender, TextChangedEventArgs e)
    {
        _playersView?.Refresh();
    }

    private void TeamFilter_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        _playersView?.Refresh();
    }

    private void PlayersList_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        _selectedPlayerId = (PlayersList.SelectedItem as PlayerRow)?.PlayerId;
        DrawPlayers();
    }

    private void DrawPlayers()
    {
        if (MapCanvas is null) return;

        MapCanvas.Children.Clear();
        var width = MapCanvas.ActualWidth;
        var height = MapCanvas.ActualHeight;
        if (width < 20 || height < 20 || _lastSnapshot is null) return;

        foreach (var player in _lastSnapshot.Players)
        {
            var x = 14 + player.X * Math.Max(1, width - 36);
            var y = 14 + (1 - player.Y) * Math.Max(1, height - 36);
            var teamColor = TeamBrush(player.Team);
            var opacity = player.IsAlive ? 1.0 : 0.42;
            var isSelected = string.Equals(_selectedPlayerId, player.PlayerId, StringComparison.Ordinal);

            if (isSelected)
            {
                var halo = new Ellipse
                {
                    Width = 27,
                    Height = 27,
                    Stroke = new SolidColorBrush(Color.FromRgb(250, 204, 21)),
                    StrokeThickness = 2,
                    Fill = Brushes.Transparent
                };
                Canvas.SetLeft(halo, x - 13.5);
                Canvas.SetTop(halo, y - 13.5);
                MapCanvas.Children.Add(halo);
            }

            var direction = new Polygon
            {
                Points = new PointCollection
                {
                    new(0, -9), new(6, 7), new(0, 4), new(-6, 7)
                },
                Fill = teamColor,
                Stroke = Brushes.White,
                StrokeThickness = 0.8,
                Opacity = opacity,
                RenderTransformOrigin = new Point(0.5, 0.5),
                RenderTransform = new RotateTransform(player.Yaw),
                ToolTip = $"{player.DisplayName} · {player.Team} · HP {player.Health} · ARM {player.Armor} · X {player.X:0.000} / Y {player.Y:0.000}"
            };
            Canvas.SetLeft(direction, x - 7);
            Canvas.SetTop(direction, y - 8);
            MapCanvas.Children.Add(direction);

            var label = new TextBlock
            {
                Text = player.DisplayName,
                Foreground = Brushes.White,
                FontSize = 10,
                FontWeight = isSelected ? FontWeights.Bold : FontWeights.SemiBold,
                Opacity = opacity,
                Background = new SolidColorBrush(Color.FromArgb(170, 8, 15, 28)),
                Padding = new Thickness(3, 1, 3, 1)
            };
            Canvas.SetLeft(label, x + 12);
            Canvas.SetTop(label, y - 8);
            MapCanvas.Children.Add(label);
        }
    }

    private void SetStatus(string text, string hex)
    {
        StatusText.Text = text;
        StatusDot.Fill = (SolidColorBrush)new BrushConverter().ConvertFromString(hex)!;
    }

    private static readonly Brush AliveBrush = new SolidColorBrush(Color.FromRgb(74, 222, 128));
    private static readonly Brush DeadBrush = new SolidColorBrush(Color.FromRgb(148, 163, 184));

    private static Brush TeamBrush(string team) => team switch
    {
        "CT" => new SolidColorBrush(Color.FromRgb(96, 165, 250)),
        "T" => new SolidColorBrush(Color.FromRgb(245, 158, 11)),
        _ => new SolidColorBrush(Color.FromRgb(148, 163, 184))
    };

    private sealed record PlayerRow(
        string PlayerId,
        string DisplayName,
        string Team,
        int Health,
        int Armor,
        string StateLabel,
        Brush TeamBrush,
        Brush StateBrush);
}
