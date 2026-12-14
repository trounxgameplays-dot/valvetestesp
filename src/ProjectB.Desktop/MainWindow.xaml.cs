using System.Collections.ObjectModel;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;
using System.Windows.Threading;
using ProjectB.Contracts;

namespace ProjectB.Desktop;

public partial class MainWindow : Window
{
    private readonly HttpClient _http = new() { Timeout = TimeSpan.FromSeconds(2) };
    private readonly ObservableCollection<PlayerRow> _players = new();
    private readonly DispatcherTimer _timer = new() { Interval = TimeSpan.FromMilliseconds(500) };
    private readonly string _baseUrl = Environment.GetEnvironmentVariable("PROJECTB_API_URL") ?? "http://127.0.0.1:5098/";
    private IReadOnlyList<PlayerSnapshot> _currentPlayers = Array.Empty<PlayerSnapshot>();
    private bool _polling;

    public MainWindow()
    {
        InitializeComponent();
        PlayersList.ItemsSource = _players;
        var token = Environment.GetEnvironmentVariable("PROJECTB_API_TOKEN");
        if (!string.IsNullOrWhiteSpace(token)) _http.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        Loaded += (_, _) => _timer.Start();
        Closed += (_, _) => { _timer.Stop(); _http.Dispose(); };
        _timer.Tick += async (_, _) => await PollAsync();
        SizeChanged += (_, _) => DrawPlayers();
    }

    private async Task PollAsync()
    {
        if (_polling) return;
        _polling = true;
        try
        {
            if (_http.DefaultRequestHeaders.Authorization is null)
            {
                SetStatus("TOKEN AUSENTE", "#F59E0B");
                return;
            }
            using var response = await _http.GetAsync(new Uri(new Uri(_baseUrl), "api/v1/snapshot"));
            if (response.StatusCode == System.Net.HttpStatusCode.NoContent)
            {
                SetStatus("API ONLINE · AGUARDANDO SNAPSHOT", "#60A5FA");
                return;
            }
            response.EnsureSuccessStatusCode();
            var snapshot = await response.Content.ReadFromJsonAsync<MatchSnapshot>();
            if (snapshot is not null) UpdateSnapshot(snapshot);
            SetStatus("TELEMETRIA AO VIVO", "#22C55E");
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or InvalidOperationException or UriFormatException)
        {
            SetStatus("API DESCONECTADA", "#F97316");
        }
        finally { _polling = false; }
    }

    private void UpdateSnapshot(MatchSnapshot snapshot)
    {
        _currentPlayers = snapshot.Players;
        MapMeta.Text = $"{snapshot.MapName}   /   MATCH {snapshot.MatchId}";
        TickText.Text = $"TICK {snapshot.Tick:N0}";
        ServerMeta.Text = $"SERVER {snapshot.ServerId}";
        PlayerCount.Text = $"{snapshot.Players.Count} PLAYERS";
        _players.Clear();
        foreach (var p in snapshot.Players.OrderBy(p => p.Team).ThenBy(p => p.DisplayName))
            _players.Add(new PlayerRow(p.DisplayName, p.Team, p.Health, p.Armor, TeamBrush(p.Team)));
        EmptyState.Visibility = snapshot.Players.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        DrawPlayers();
    }

    private void DrawPlayers()
    {
        MapCanvas.Children.Clear();
        var width = Math.Max(1, MapCanvas.ActualWidth);
        var height = Math.Max(1, MapCanvas.ActualHeight);
        foreach (var p in _currentPlayers)
        {
            var x = 8 + p.X * Math.Max(1, width - 28);
            var y = 8 + (1 - p.Y) * Math.Max(1, height - 28);
            var color = TeamBrush(p.Team);
            var dot = new Ellipse { Width = 12, Height = 12, Fill = color, Stroke = Brushes.White, StrokeThickness = 1.2, ToolTip = $"{p.DisplayName} · {p.Team} · HP {p.Health} · ARM {p.Armor}" };
            Canvas.SetLeft(dot, x); Canvas.SetTop(dot, y); MapCanvas.Children.Add(dot);
            var label = new System.Windows.Controls.TextBlock { Text = p.DisplayName, Foreground = Brushes.White, FontSize = 10, FontWeight = FontWeights.SemiBold };
            Canvas.SetLeft(label, x + 15); Canvas.SetTop(label, y - 2); MapCanvas.Children.Add(label);
        }
    }

    private void SetStatus(string text, string hex)
    {
        StatusText.Text = text;
        StatusDot.Fill = (SolidColorBrush)new BrushConverter().ConvertFromString(hex)!;
    }

    private static Brush TeamBrush(string team) => team switch
    {
        "CT" => new SolidColorBrush(Color.FromRgb(96, 165, 250)),
        "T" => new SolidColorBrush(Color.FromRgb(245, 158, 11)),
        _ => new SolidColorBrush(Color.FromRgb(148, 163, 184))
    };

    private sealed record PlayerRow(string DisplayName, string Team, int Health, int Armor, Brush TeamBrush);
}
