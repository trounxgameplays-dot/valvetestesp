using System.Collections.ObjectModel;
using System.ComponentModel;
using System.IO;
using System.Globalization;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Input;
using Microsoft.Win32;
using System.Windows.Shapes;
using System.Windows.Threading;
using IOPath = System.IO.Path;
using Microsoft.AspNetCore.SignalR.Client;
using ProjectB.Contracts;

namespace ProjectB.Desktop;

public partial class MainWindow : Window
{
    private static readonly TimeSpan[] ReconnectDelays =
    {
        TimeSpan.FromSeconds(1),
        TimeSpan.FromSeconds(2),
        TimeSpan.FromSeconds(5),
        TimeSpan.FromSeconds(10),
        TimeSpan.FromSeconds(30)
    };

    private readonly HttpClient _http = new() { Timeout = TimeSpan.FromSeconds(3) };
    private readonly ObservableCollection<PlayerRow> _players = new();
    private readonly ObservableCollection<EventRow> _events = new();
    private readonly HashSet<string> _knownEventIds = new(StringComparer.Ordinal);
    private readonly ObservableCollection<DetectionRow> _detections = new();
    private readonly Dictionary<string, DetectionRow> _detectionRowsById = new(StringComparer.Ordinal);
    private readonly ObservableCollection<DetectionEvidenceRow> _detectionEvidence = new();
    private readonly ObservableCollection<AuditRow> _auditEntries = new();
    private string? _selectedSignalId;
    private ICollectionView? _eventsView;
    private readonly DispatcherTimer _timer = new() { Interval = TimeSpan.FromSeconds(5) };
    private readonly string _baseUrl = Environment.GetEnvironmentVariable("PROJECTB_API_URL") ?? "http://127.0.0.1:5098/";
    private readonly string _serverId = Environment.GetEnvironmentVariable("PROJECTB_SERVER_ID") ?? string.Empty;
    private readonly string _mapsDirectory = IOPath.GetFullPath(Environment.GetEnvironmentVariable("PROJECTB_MAPS_DIR") ?? IOPath.Combine(AppContext.BaseDirectory, "maps"));
    private ICollectionView? _playersView;
    private MatchSnapshot? _lastSnapshot;
    private BitmapSource? _mapImage;
    private string? _loadedMapName;
    private string? _selectedPlayerId;
    private HubConnection? _hubConnection;
    private CancellationTokenSource? _transportCts;
    private int _reconnectLoopRunning;
    private bool _polling;
    private bool _pollingEvents;

    public MainWindow()
    {
        InitializeComponent();

        _playersView = CollectionViewSource.GetDefaultView(_players);
        _playersView.Filter = FilterPlayer;
        PlayersList.ItemsSource = _playersView;
        _eventsView = CollectionViewSource.GetDefaultView(_events);
        _eventsView.Filter = FilterEvent;
        EventsList.ItemsSource = _eventsView;
        DetectionsList.ItemsSource = _detections;
        DetectionEvidenceList.ItemsSource = _detectionEvidence;
        AuditList.ItemsSource = _auditEntries;
        MapCanvas.MouseLeftButtonDown += MapCanvas_MouseLeftButtonDown;

        var configuredMapName = Environment.GetEnvironmentVariable("PROJECTB_MAP_NAME");
        if (!string.IsNullOrWhiteSpace(configuredMapName))
        {
            LoadMapImage(configuredMapName.Trim());
            MapMeta.Text = $"{configuredMapName.Trim()}   /   MAP CALIBRATION MODE";
        }

        var token = Environment.GetEnvironmentVariable("PROJECTB_API_TOKEN");
        if (!string.IsNullOrWhiteSpace(token))
            _http.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token.Trim());
        if (!string.IsNullOrWhiteSpace(_serverId))
            _http.DefaultRequestHeaders.TryAddWithoutValidation("X-ProjectB-ServerId", _serverId);

        Loaded += async (_, _) =>
        {
            _timer.Start();
            await StartRealtimeAsync();
            await PollAsync();
            await PollEventsAsync();
            await PollDetectionsAsync();
            await RefreshStorageAsync();
        };

        Closed += async (_, _) =>
        {
            _timer.Stop();
            _transportCts?.Cancel();

            if (_hubConnection is not null)
            {
                try
                {
                    await _hubConnection.StopAsync();
                    await _hubConnection.DisposeAsync();
                }
                catch (Exception)
                {
                    // The window is closing; transport shutdown is best-effort.
                }
            }

            _transportCts?.Dispose();
            _http.Dispose();
        };

        _timer.Tick += async (_, _) => { await PollAsync(); await PollEventsAsync(); await PollDetectionsAsync(); };
        SizeChanged += (_, _) => DrawPlayers();
        MapCanvas.SizeChanged += (_, _) => DrawPlayers();
    }

    private async Task StartRealtimeAsync()
    {
        var authorization = _http.DefaultRequestHeaders.Authorization;
        if (authorization is null)
        {
            RealtimeText.Text = "SIGNALR OFFLINE · API TOKEN NOT SET";
            return;
        }

        if (string.IsNullOrWhiteSpace(_serverId))
        {
            RealtimeText.Text = "SIGNALR OFFLINE · PROJECTB_SERVER_ID NOT SET";
            return;
        }

        try
        {
            var hubUrl = new Uri(new Uri(_baseUrl), "hubs/telemetry");
            var token = authorization.Parameter ?? string.Empty;
            _transportCts = new CancellationTokenSource();

            _hubConnection = new HubConnectionBuilder()
                .WithUrl(hubUrl, options =>
                {
                    options.Headers["Authorization"] = $"Bearer {token}";
                    options.Headers["X-ProjectB-ServerId"] = _serverId;
                })
                .WithAutomaticReconnect(ReconnectDelays)
                .WithServerTimeout(TimeSpan.FromSeconds(35))
                .WithKeepAliveInterval(TimeSpan.FromSeconds(10))
                .Build();

            _hubConnection.On<MatchSnapshot>("snapshot", snapshot =>
            {
                _ = Dispatcher.BeginInvoke(new Action(() => ApplySnapshot(snapshot, "SignalR")));
            });

            _hubConnection.On<MatchEventBatch>("events", batch =>
            {
                _ = Dispatcher.BeginInvoke(new Action(() => ApplyEvents(batch.Events, "SignalR")));
            });

            _hubConnection.On<DetectionSignalBatch>("detections", batch =>
            {
                _ = Dispatcher.BeginInvoke(new Action(() => ApplyDetections(batch.Signals)));
            });

            _hubConnection.On<DetectionSignal>("detection_review", signal =>
            {
                _ = Dispatcher.BeginInvoke(new Action(() => ApplyDetections(new[] { signal })));
            });

            _hubConnection.Reconnecting += error =>
            {
                _ = Dispatcher.BeginInvoke(new Action(() =>
                {
                    RealtimeText.Text = "SIGNALR RECONNECTING";
                    if (_lastSnapshot is null)
                        SetStatus("REALTIME TRANSPORT RECONNECTING", "#F59E0B");
                }));
                return Task.CompletedTask;
            };

            _hubConnection.Reconnected += connectionId =>
            {
                _ = Dispatcher.BeginInvoke(new Action(() =>
                {
                    RealtimeText.Text = "SIGNALR CONNECTED · HEARTBEAT 10s";
                }));
                return Task.CompletedTask;
            };

            _hubConnection.Closed += error =>
            {
                if (_transportCts is { IsCancellationRequested: false })
                {
                    _ = Dispatcher.BeginInvoke(new Action(() =>
                    {
                        RealtimeText.Text = "SIGNALR DISCONNECTED · RETRYING";
                    }));
                    StartReconnectLoop();
                }
                return Task.CompletedTask;
            };

            await _hubConnection.StartAsync(_transportCts.Token);
            RealtimeText.Text = "SIGNALR CONNECTED · HEARTBEAT 10s";
        }
        catch (Exception)
        {
            RealtimeText.Text = "SIGNALR OFFLINE · RETRYING";
            StartReconnectLoop();
        }
    }

    private void StartReconnectLoop()
    {
        var connection = _hubConnection;
        var cancellation = _transportCts;
        if (connection is null ||
            cancellation is null ||
            cancellation.IsCancellationRequested ||
            Interlocked.CompareExchange(ref _reconnectLoopRunning, 1, 0) != 0)
        {
            return;
        }

        _ = Task.Run(async () =>
        {
            var attempt = 0;
            try
            {
                while (!cancellation.IsCancellationRequested)
                {
                    var delay = ReconnectDelays[Math.Min(attempt, ReconnectDelays.Length - 1)];
                    await Task.Delay(delay, cancellation.Token);

                    if (connection.State != HubConnectionState.Disconnected)
                        continue;

                    try
                    {
                        await connection.StartAsync(cancellation.Token);
                        _ = Dispatcher.BeginInvoke(new Action(() =>
                        {
                            RealtimeText.Text = "SIGNALR CONNECTED · HEARTBEAT 10s";
                        }));
                        return;
                    }
                    catch (OperationCanceledException) when (cancellation.IsCancellationRequested)
                    {
                        break;
                    }
                    catch (Exception)
                    {
                        _ = Dispatcher.BeginInvoke(new Action(() =>
                        {
                            RealtimeText.Text = $"SIGNALR RETRY · NEXT {delay.TotalSeconds:0}s";
                        }));
                        attempt++;
                    }
                }
            }
            catch (OperationCanceledException)
            {
                // Application is closing.
            }
            finally
            {
                Interlocked.Exchange(ref _reconnectLoopRunning, 0);
            }
        });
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
                RealtimeText.Text = "SIGNALR AUTHENTICATION FAILED";
                LastUpdateText.Text = "The API rejected the configured bearer token.";
                return;
            }

            if (response.StatusCode == System.Net.HttpStatusCode.NoContent)
            {
                ClearSnapshot();
                SetStatus("API ONLINE · WAITING FOR DATA", "#60A5FA");
                RealtimeText.Text = _hubConnection?.State == HubConnectionState.Connected
                    ? "SIGNALR CONNECTED · WAITING FOR SNAPSHOT"
                    : "HTTP FALLBACK · WAITING FOR SNAPSHOT";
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

            ApplySnapshot(snapshot, "HTTP fallback");
        }
        catch (Exception ex) when (
            ex is HttpRequestException or
            TaskCanceledException or
            InvalidOperationException or
            UriFormatException or
            JsonException)
        {
            if (_hubConnection?.State == HubConnectionState.Connected)
            {
                LastUpdateText.Text = "HTTP fallback unavailable; SignalR stream is still connected.";
            }
            else
            {
                SetStatus("API DISCONNECTED", "#F97316");
                MetricAge.Text = "Offline";
                LastUpdateText.Text = ex is TaskCanceledException
                    ? "API request timed out."
                    : "Cannot reach the configured telemetry API.";
            }
        }
        finally
        {
            _polling = false;
        }
    }


    private async Task PollEventsAsync()
    {
        if (_pollingEvents || _http.DefaultRequestHeaders.Authorization is null)
            return;

        _pollingEvents = true;
        try
        {
            var query = "?limit=150";
            if (_lastSnapshot is not null)
                query += "&matchId=" + Uri.EscapeDataString(_lastSnapshot.MatchId);

            using var response = await _http.GetAsync(
                new Uri(new Uri(_baseUrl), "api/v1/events" + query));

            if (response.StatusCode == System.Net.HttpStatusCode.Unauthorized)
                return;

            response.EnsureSuccessStatusCode();
            var events = await response.Content.ReadFromJsonAsync<List<MatchEvent>>();
            if (events is not null)
                ApplyEvents(events, "HTTP fallback");
        }
        catch (Exception ex) when (
            ex is HttpRequestException or
            TaskCanceledException or
            InvalidOperationException or
            UriFormatException or
            JsonException)
        {
            // The event stream can recover through the next SignalR message or fallback poll.
        }
        finally
        {
            _pollingEvents = false;
        }
    }

    private void ApplyEvents(IEnumerable<MatchEvent> incoming, string source)
    {
        var currentMatchId = _lastSnapshot?.MatchId;
        foreach (var item in incoming
                     .Where(item => currentMatchId is null ||
                                    string.Equals(item.MatchId, currentMatchId, StringComparison.Ordinal))
                     .OrderBy(item => item.OccurredAtUtc)
                     .ThenBy(item => item.Sequence))
        {
            if (string.IsNullOrWhiteSpace(item.EventId) || !_knownEventIds.Add(item.EventId))
                continue;

            _events.Insert(0, new EventRow(
                item.EventId,
                item.MatchId,
                item.OccurredAtUtc.ToLocalTime().ToString("HH:mm:ss.fff"),
                GetEventTypeLabel(item.Type),
                item.Description,
                $"T{item.Tick:N0}",
                GetEventTypeBrush(item.Type)));

            while (_events.Count > 200)
            {
                _knownEventIds.Remove(_events[^1].EventId);
                _events.RemoveAt(_events.Count - 1);
            }
        }

        _eventsView?.Refresh();
        EventCount.Text = $"{_events.Count} RECENT EVENTS";
    }

    private void ClearEventTimeline()
    {
        _events.Clear();
        _knownEventIds.Clear();
        _eventsView?.Refresh();
        if (EventCount is not null)
            EventCount.Text = "0 RECENT EVENTS";
    }

    private bool FilterEvent(object item)
    {
        if (item is not EventRow eventRow)
            return false;

        var filter = (EventFilter.SelectedItem as ComboBoxItem)?.Tag?.ToString() ?? "ALL";
        return filter switch
        {
            "ROUND" => eventRow.TypeKey == "ROUND",
            "COMBAT" => eventRow.TypeKey == "COMBAT",
            "OBJECTIVE" => eventRow.TypeKey == "OBJECTIVE",
            _ => true
        };
    }

    private void EventFilter_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        _eventsView?.Refresh();
    }

    private static string GetEventTypeLabel(string eventType) => eventType switch
    {
        MatchEventTypes.RoundStarted => "ROUND STARTED",
        MatchEventTypes.PlayerDamaged => "PLAYER DAMAGED",
        MatchEventTypes.PlayerDied => "PLAYER ELIMINATED",
        MatchEventTypes.BombPlanted => "C4 PLANTED",
        MatchEventTypes.BombDefused => "C4 DEFUSED",
        MatchEventTypes.BombExploded => "C4 EXPLODED",
        _ => "MATCH EVENT"
    };

    private static Brush GetEventTypeBrush(string eventType) => eventType switch
    {
        MatchEventTypes.RoundStarted => new SolidColorBrush(Color.FromRgb(96, 165, 250)),
        MatchEventTypes.PlayerDamaged => new SolidColorBrush(Color.FromRgb(250, 204, 21)),
        MatchEventTypes.PlayerDied => new SolidColorBrush(Color.FromRgb(248, 113, 113)),
        MatchEventTypes.BombPlanted => new SolidColorBrush(Color.FromRgb(251, 146, 60)),
        MatchEventTypes.BombDefused => new SolidColorBrush(Color.FromRgb(74, 222, 128)),
        MatchEventTypes.BombExploded => new SolidColorBrush(Color.FromRgb(248, 113, 113)),
        _ => new SolidColorBrush(Color.FromRgb(148, 163, 184))
    };



    private async Task RefreshStorageAsync()
    {
        if (_http.DefaultRequestHeaders.Authorization is null)
        {
            StorageDatabaseText.Text = "Configure PROJECTB_API_TOKEN to inspect persistent storage.";
            return;
        }

        try
        {
            using var storageResponse = await _http.GetAsync(new Uri(new Uri(_baseUrl), "api/v1/storage"));
            if (storageResponse.StatusCode == System.Net.HttpStatusCode.Unauthorized)
            {
                StorageDatabaseText.Text = "API authentication failed.";
                return;
            }
            storageResponse.EnsureSuccessStatusCode();
            var stats = await storageResponse.Content.ReadFromJsonAsync<TelemetryStorageStatistics>();
            if (stats is not null)
            {
                StorageDatabaseText.Text =
                    $"SQLite · {stats.DatabaseFileName} · {FormatBytes(stats.DatabaseSizeBytes + stats.DatabaseWalSizeBytes)}";
                StorageCountsText.Text =
                    $"Snapshots {stats.SnapshotCount:N0} · Events {stats.EventCount:N0}\n" +
                    $"Signals {stats.DetectionCount:N0} · Audit {stats.AuditCount:N0}";
                StorageRetentionText.Text =
                    $"Retenção: snapshots {stats.Retention.SnapshotRetentionDays}d · eventos {stats.Retention.EventRetentionDays}d · " +
                    $"alertas {stats.Retention.DetectionRetentionDays}d · auditoria {stats.Retention.AuditRetentionDays}d";
            }

            using var auditResponse = await _http.GetAsync(new Uri(new Uri(_baseUrl), "api/v1/audit?limit=100"));
            auditResponse.EnsureSuccessStatusCode();
            var audit = await auditResponse.Content.ReadFromJsonAsync<List<AuditLogEntry>>();
            if (audit is not null)
            {
                _auditEntries.Clear();
                foreach (var entry in audit)
                {
                    var summary = entry.DetailsJson;
                    if (summary.Length > 180)
                        summary = summary[..177] + "...";
                    _auditEntries.Add(new AuditRow(
                        entry.Id,
                        entry.OccurredAtUtc.ToLocalTime().ToString("MM-dd HH:mm:ss"),
                        entry.Action,
                        $"{entry.Actor}{(string.IsNullOrWhiteSpace(entry.SubjectId) ? string.Empty : $" · {entry.SubjectId}")}\n{summary}"));
                }
                AuditCountText.Text = $"{_auditEntries.Count} RECORDS";
            }
        }
        catch (Exception ex) when (
            ex is HttpRequestException or
            TaskCanceledException or
            InvalidOperationException or
            UriFormatException or
            JsonException)
        {
            StorageDatabaseText.Text = "SQLite storage details unavailable · API offline.";
        }
    }

    private static string FormatBytes(long bytes)
    {
        if (bytes >= 1024L * 1024 * 1024)
            return $"{bytes / (1024d * 1024 * 1024):0.00} GB";
        if (bytes >= 1024L * 1024)
            return $"{bytes / (1024d * 1024):0.0} MB";
        if (bytes >= 1024)
            return $"{bytes / 1024d:0.0} KB";
        return $"{bytes:N0} B";
    }

    private async void RefreshStorage_Click(object sender, RoutedEventArgs e)
    {
        await RefreshStorageAsync();
    }

    private async void ExportEvents_Click(object sender, RoutedEventArgs e)
    {
        await DownloadExportAsync("events");
    }

    private async void ExportDetections_Click(object sender, RoutedEventArgs e)
    {
        await DownloadExportAsync("detections");
    }

    private async void ExportSnapshots_Click(object sender, RoutedEventArgs e)
    {
        await DownloadExportAsync("snapshots");
    }

    private async void ExportAudit_Click(object sender, RoutedEventArgs e)
    {
        await DownloadExportAsync("audit");
    }

    private async Task DownloadExportAsync(string dataset)
    {
        if (_http.DefaultRequestHeaders.Authorization is null)
        {
            LastUpdateText.Text = "Configure the API token before exporting.";
            return;
        }

        var format = (StorageExportFormat.SelectedItem as ComboBoxItem)?.Tag?.ToString() ?? "csv";
        var extension = format == "csv" ? "csv" : "json";
        var dialog = new SaveFileDialog
        {
            Title = $"Exportar {dataset} do Project B",
            FileName = $"projectb-{dataset}-{DateTime.Now:yyyyMMdd-HHmmss}.{extension}",
            Filter = format == "csv" ? "Arquivo CSV (*.csv)|*.csv" : "Arquivo JSON (*.json)|*.json",
            AddExtension = true,
            OverwritePrompt = true
        };
        if (dialog.ShowDialog(this) != true)
            return;

        try
        {
            var matchQuery = _lastSnapshot is null
                ? string.Empty
                : "&matchId=" + Uri.EscapeDataString(_lastSnapshot.MatchId);
            var uri = new Uri(
                new Uri(_baseUrl),
                $"api/v1/exports/{dataset}?format={format}{matchQuery}&limit=50000");
            using var response = await _http.GetAsync(uri);

            if (response.StatusCode == System.Net.HttpStatusCode.Unauthorized)
            {
                LastUpdateText.Text = "A API rejeitou o token configurado.";
                return;
            }

            response.EnsureSuccessStatusCode();
            var bytes = await response.Content.ReadAsByteArrayAsync();
            await File.WriteAllBytesAsync(dialog.FileName, bytes);
            LastUpdateText.Text = $"Exportação concluída: {IOPath.GetFileName(dialog.FileName)} · {FormatBytes(bytes.LongLength)}";
            await RefreshStorageAsync();
        }
        catch (Exception ex) when (
            ex is HttpRequestException or
            TaskCanceledException or
            IOException or
            UnauthorizedAccessException or
            InvalidOperationException or
            UriFormatException)
        {
            LastUpdateText.Text = $"Falha na exportação: {ex.Message}";
        }
    }

    private async Task PollDetectionsAsync()
    {
        if (_http.DefaultRequestHeaders.Authorization is null)
            return;

        try
        {
            var query = "?limit=150";
            if (_lastSnapshot is not null)
                query += "&matchId=" + Uri.EscapeDataString(_lastSnapshot.MatchId);

            using var response = await _http.GetAsync(
                new Uri(new Uri(_baseUrl), "api/v1/detections" + query));

            if (response.StatusCode == System.Net.HttpStatusCode.Unauthorized)
                return;

            response.EnsureSuccessStatusCode();
            var signals = await response.Content.ReadFromJsonAsync<List<DetectionSignal>>();
            if (signals is not null)
                ApplyDetections(signals);
        }
        catch (Exception ex) when (
            ex is HttpRequestException or
            TaskCanceledException or
            InvalidOperationException or
            UriFormatException or
            JsonException)
        {
            // Detection refresh recovers on the next poll or SignalR event.
        }
    }

    private void ApplyDetections(IEnumerable<DetectionSignal> incoming)
    {
        var currentMatchId = _lastSnapshot?.MatchId;
        var selectedId = _selectedSignalId;

        foreach (var signal in incoming
                     .Where(signal => currentMatchId is null ||
                                      string.Equals(signal.MatchId, currentMatchId, StringComparison.Ordinal))
                     .OrderByDescending(signal => signal.CreatedAtUtc))
        {
            if (string.IsNullOrWhiteSpace(signal.SignalId))
                continue;

            var row = new DetectionRow(
                signal.SignalId,
                signal.Title,
                string.IsNullOrWhiteSpace(signal.ActorDisplayName) ? "Jogador não identificado" : signal.ActorDisplayName,
                signal.Explanation,
                signal.ThresholdSummary,
                signal.Limitations,
                signal.ReviewStatus,
                signal.RoundNumber,
                signal.FirstTick,
                signal.LastTick,
                signal.Evidence.Count,
                signal);

            if (_detectionRowsById.TryGetValue(signal.SignalId, out var previous))
            {
                var index = _detections.IndexOf(previous);
                if (index >= 0)
                    _detections[index] = row;
            }
            else
            {
                _detections.Insert(0, row);
            }

            _detectionRowsById[signal.SignalId] = row;
        }

        while (_detections.Count > 150)
        {
            var oldest = _detections[^1];
            _detectionRowsById.Remove(oldest.SignalId);
            _detections.RemoveAt(_detections.Count - 1);
        }

        DetectionCount.Text = $"{_detections.Count} REVIEW SIGNALS";
        if (!string.IsNullOrWhiteSpace(selectedId) &&
            _detectionRowsById.TryGetValue(selectedId, out var selected))
        {
            DetectionsList.SelectedItem = selected;
        }
        else if (DetectionsList.SelectedItem is null && _detections.Count > 0)
        {
            DetectionsList.SelectedIndex = 0;
        }
    }

    private void ClearDetectionWorkspace()
    {
        _detections.Clear();
        _detectionRowsById.Clear();
        _detectionEvidence.Clear();
        _selectedSignalId = null;
        DetectionDetail.Text = "Selecione um sinal para ver a regra, o limite e a explicação.";
        DetectionNote.Text = string.Empty;
        DetectionCount.Text = "0 REVIEW SIGNALS";
    }

    private void DetectionsList_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        var row = DetectionsList.SelectedItem as DetectionRow;
        _selectedSignalId = row?.SignalId;
        UpdateDetectionDetails(row);
    }

    private void UpdateDetectionDetails(DetectionRow? row)
    {
        _detectionEvidence.Clear();
        if (row is null)
        {
            DetectionDetail.Text = "Selecione um sinal para ver a regra, o limite e a explicação.";
            return;
        }

        var signal = row.Signal;
        DetectionDetail.Text =
            $"{signal.Explanation}\nRegra: {signal.RuleId} · Rodada {signal.RoundNumber}\n" +
            $"Limite: {signal.ThresholdSummary}\n{signal.Limitations}\n" +
            $"Revisão: {signal.ReviewStatus.ToUpperInvariant()}" +
            (string.IsNullOrWhiteSpace(signal.ReviewNote) ? string.Empty : $" · Nota: {signal.ReviewNote}");

        foreach (var evidence in signal.Evidence.OrderBy(item => item.Tick))
        {
            _detectionEvidence.Add(new DetectionEvidenceRow(
                evidence.EventId,
                $"T{evidence.Tick:N0} · {evidence.EventType}",
                evidence.Description,
                $"EVENTO {evidence.EventId}"));
        }
    }

    private async void MarkDetectionReviewed_Click(object sender, RoutedEventArgs e)
    {
        await SubmitDetectionReviewAsync(DetectionReviewStatuses.Reviewed);
    }

    private async void MarkDetectionFalsePositive_Click(object sender, RoutedEventArgs e)
    {
        await SubmitDetectionReviewAsync(DetectionReviewStatuses.FalsePositive);
    }

    private async void ReopenDetection_Click(object sender, RoutedEventArgs e)
    {
        await SubmitDetectionReviewAsync(DetectionReviewStatuses.Pending);
    }

    private async Task SubmitDetectionReviewAsync(string status)
    {
        if (string.IsNullOrWhiteSpace(_selectedSignalId) ||
            _http.DefaultRequestHeaders.Authorization is null)
        {
            LastUpdateText.Text = "Selecione um sinal e configure o token da API antes de revisar.";
            return;
        }

        try
        {
            var uri = new Uri(
                new Uri(_baseUrl),
                $"api/v1/detections/{Uri.EscapeDataString(_selectedSignalId)}/review");
            using var response = await _http.PostAsJsonAsync(uri, new DetectionReviewUpdate
            {
                Status = status,
                Note = DetectionNote.Text
            });

            if (response.StatusCode == System.Net.HttpStatusCode.Unauthorized)
            {
                LastUpdateText.Text = "A API rejeitou o token configurado.";
                return;
            }

            response.EnsureSuccessStatusCode();
            var updated = await response.Content.ReadFromJsonAsync<DetectionSignal>();
            if (updated is not null)
            {
                ApplyDetections(new[] { updated });
                LastUpdateText.Text = $"Sinal atualizado: {updated.ReviewStatus}.";
            }
        }
        catch (Exception ex) when (
            ex is HttpRequestException or
            TaskCanceledException or
            InvalidOperationException or
            UriFormatException or
            JsonException)
        {
            LastUpdateText.Text = $"Não foi possível salvar a revisão: {ex.Message}";
        }
    }

    private async void DetectionEvidenceList_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (DetectionEvidenceList.SelectedItem is not DetectionEvidenceRow evidence)
            return;

        ObserverTabs.SelectedIndex = 1;
        var match = _events.FirstOrDefault(item =>
            string.Equals(item.EventId, evidence.EventId, StringComparison.Ordinal));
        if (match is null)
        {
            await PollEventsAsync();
            match = _events.FirstOrDefault(item =>
                string.Equals(item.EventId, evidence.EventId, StringComparison.Ordinal));
        }

        if (match is not null)
        {
            EventsList.SelectedItem = match;
            EventsList.ScrollIntoView(match);
        }
        else
        {
            LastUpdateText.Text = $"Evidência {evidence.EventId} não está mais no histórico em memória da API.";
        }
    }

    private void ApplySnapshot(MatchSnapshot snapshot, string source)
    {
        var validationErrors = SnapshotValidator.Validate(snapshot);
        if (validationErrors.Count > 0)
        {
            SetStatus("INVALID SERVER SNAPSHOT", "#F97316");
            LastUpdateText.Text = validationErrors[0];
            return;
        }

        if (_lastSnapshot is not null &&
            string.Equals(_lastSnapshot.MatchId, snapshot.MatchId, StringComparison.Ordinal) &&
            snapshot.Tick < _lastSnapshot.Tick)
        {
            return;
        }

        if (_lastSnapshot is null ||
            !string.Equals(_lastSnapshot.MatchId, snapshot.MatchId, StringComparison.Ordinal))
        {
            ClearEventTimeline();
            ClearDetectionWorkspace();
        }

        if (_lastSnapshot is null ||
            !string.Equals(_lastSnapshot.MatchId, snapshot.MatchId, StringComparison.Ordinal) ||
            _lastSnapshot.Tick != snapshot.Tick ||
            _lastSnapshot.CapturedAtUtc != snapshot.CapturedAtUtc)
        {
            UpdateSnapshot(snapshot);
        }

        UpdateFreshness(snapshot);

        if (source == "SignalR")
        {
            RealtimeText.Text = "SIGNALR CONNECTED · HEARTBEAT 10s";
        }
        else if (_hubConnection?.State != HubConnectionState.Connected)
        {
            RealtimeText.Text = "HTTP FALLBACK · SIGNALR RECONNECTING";
        }
    }

    private void UpdateSnapshot(MatchSnapshot snapshot)
    {
        _lastSnapshot = snapshot;
        LoadMapImage(snapshot.MapName);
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
        EmptyState.Visibility = snapshot.Players.Count == 0 && _mapImage is null ? Visibility.Visible : Visibility.Collapsed;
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
        _lastSnapshot = null;
        _selectedPlayerId = null;
        ClearEventTimeline();
        ClearDetectionWorkspace();
        _players.Clear();
        _playersView?.Refresh();
        EmptyState.Visibility = _mapImage is null ? Visibility.Visible : Visibility.Collapsed;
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

        var mapRect = GetMapContentRect(width, height);
        foreach (var player in _lastSnapshot.Players)
        {
            var x = mapRect.Left + player.X * mapRect.Width;
            var y = mapRect.Top + player.Y * mapRect.Height;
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


    private void LoadMapImage(string mapName)
    {
        if (string.Equals(_loadedMapName, mapName, StringComparison.OrdinalIgnoreCase))
            return;

        _loadedMapName = mapName;
        _mapImage = null;
        CalibrationModeCheckBox.IsChecked = false;
        CalibrationModeCheckBox.IsEnabled = false;
        MapCanvas.Background = (Brush)FindResource("MapGridBrush");

        if (string.IsNullOrWhiteSpace(mapName) ||
            !string.Equals(IOPath.GetFileName(mapName), mapName, StringComparison.Ordinal) ||
            mapName.IndexOfAny(IOPath.GetInvalidFileNameChars()) >= 0)
        {
            CalibrationModeCheckBox.ToolTip = "Map image name is invalid.";
            return;
        }

        var imagePath = new[] { ".png", ".jpg", ".jpeg" }
            .Select(extension => IOPath.Combine(_mapsDirectory, mapName + extension))
            .FirstOrDefault(File.Exists);

        if (imagePath is null)
        {
            CalibrationModeCheckBox.ToolTip =
                $"Copy the real map image to {_mapsDirectory} as {mapName}.png (or .jpg), then restart the desktop.";
            return;
        }

        try
        {
            var image = new BitmapImage();
            image.BeginInit();
            image.CacheOption = BitmapCacheOption.OnLoad;
            image.CreateOptions = BitmapCreateOptions.IgnoreImageCache;
            image.UriSource = new System.Uri(imagePath, System.UriKind.Absolute);
            image.EndInit();
            image.Freeze();

            _mapImage = image;
            if (_lastSnapshot is null)
                EmptyState.Visibility = Visibility.Collapsed;
            MapCanvas.Background = new ImageBrush(image)
            {
                Stretch = Stretch.Uniform,
                AlignmentX = AlignmentX.Center,
                AlignmentY = AlignmentY.Center,
                Opacity = 0.88
            };
            CalibrationModeCheckBox.IsEnabled = true;
            CalibrationModeCheckBox.ToolTip =
                "Enable this mode and click a landmark on the map. The command with its normalized coordinates is copied to the clipboard.";
        }
        catch (Exception exception)
        {
            _mapImage = null;
            MapCanvas.Background = (Brush)FindResource("MapGridBrush");
            CalibrationModeCheckBox.ToolTip = $"Could not load the local map image: {exception.Message}";
        }

        DrawPlayers();
    }

    private Rect GetMapContentRect(double width, double height)
    {
        if (_mapImage is null || _mapImage.PixelWidth <= 0 || _mapImage.PixelHeight <= 0 ||
            width <= 0 || height <= 0)
        {
            return new Rect(0, 0, Math.Max(width, 0), Math.Max(height, 0));
        }

        var scale = Math.Min(width / _mapImage.PixelWidth, height / _mapImage.PixelHeight);
        var renderedWidth = _mapImage.PixelWidth * scale;
        var renderedHeight = _mapImage.PixelHeight * scale;

        return new Rect(
            (width - renderedWidth) / 2,
            (height - renderedHeight) / 2,
            renderedWidth,
            renderedHeight);
    }

    private void MapCanvas_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (CalibrationModeCheckBox.IsChecked != true)
            return;

        if (_mapImage is null)
        {
            LastUpdateText.Text = "Load a real map image before selecting calibration landmarks.";
            e.Handled = true;
            return;
        }

        var point = e.GetPosition(MapCanvas);
        var mapRect = GetMapContentRect(MapCanvas.ActualWidth, MapCanvas.ActualHeight);
        if (mapRect.Width <= 0 || mapRect.Height <= 0 || !mapRect.Contains(point))
        {
            LastUpdateText.Text = "Click inside the map image, not in the empty margins.";
            e.Handled = true;
            return;
        }

        var mapX = (point.X - mapRect.Left) / mapRect.Width;
        var mapY = (point.Y - mapRect.Top) / mapRect.Height;
        var command = string.Create(
            CultureInfo.InvariantCulture,
            $"css_projectb_calibrate_mark {mapX:0.000000} {mapY:0.000000}");

        try
        {
            Clipboard.SetText(command);
            LastUpdateText.Text =
                $"Copied: {command}. Stand at this same landmark on the authorized CS2 server and run the command as a calibration admin.";
        }
        catch (Exception exception)
        {
            LastUpdateText.Text = $"Could not copy calibration command: {exception.Message}";
        }

        e.Handled = true;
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

    private sealed record EventRow(
        string EventId,
        string MatchId,
        string TimeLabel,
        string TypeLabel,
        string Description,
        string TickLabel,
        Brush TypeBrush)
    {
        public string TypeKey => TypeLabel switch
        {
            "ROUND STARTED" => "ROUND",
            "PLAYER DAMAGED" or "PLAYER ELIMINATED" => "COMBAT",
            "C4 PLANTED" or "C4 DEFUSED" or "C4 EXPLODED" => "OBJECTIVE",
            _ => "OTHER"
        };
    }

    private sealed record AuditRow(
        long Id,
        string TimeLabel,
        string Action,
        string Summary);

    private sealed record DetectionRow(
        string SignalId,
        string Title,
        string ActorLabel,
        string Explanation,
        string ThresholdSummary,
        string Limitations,
        string ReviewStatus,
        int RoundNumber,
        ulong FirstTick,
        ulong LastTick,
        int EvidenceCount,
        DetectionSignal Signal)
    {
        public string StatusLabel => ReviewStatus switch
        {
            DetectionReviewStatuses.Reviewed => "REVISADO",
            DetectionReviewStatuses.FalsePositive => "FALSO POSITIVO",
            _ => "PENDENTE"
        };
        public string TickRangeLabel => $"R{RoundNumber} · T{FirstTick:N0}–{LastTick:N0} · {EvidenceCount} evidências";
        public Brush StatusBrush => ReviewStatus switch
        {
            DetectionReviewStatuses.Reviewed => new SolidColorBrush(Color.FromRgb(74, 222, 128)),
            DetectionReviewStatuses.FalsePositive => new SolidColorBrush(Color.FromRgb(248, 113, 113)),
            _ => new SolidColorBrush(Color.FromRgb(250, 204, 21))
        };
    }

    private sealed record DetectionEvidenceRow(
        string EventId,
        string TickLabel,
        string Description,
        string EventIdLabel);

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
