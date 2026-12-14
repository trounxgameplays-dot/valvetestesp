using System;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;
using ProjectB.Contracts;

namespace ProjectB.Overlay;

public partial class MainWindow : Window
{
    private const int HotkeyToggle = 1, HotkeyQuit = 2, HotkeyBotEsp = 3, WmHotkey = 0x0312;
    private const uint ModControl = 0x0002, ModShift = 0x0004;
    private const int VkO = 0x4F, VkQ = 0x51, VkE = 0x45;
    private HwndSource? _source;
    private BotEspOverlayWindow? _botEspOverlay;
    private BotEspHttpReceiver? _botEspReceiver;
    private GsiHttpReceiver? _receiver;
    private readonly GsiStateAccumulator _accumulator = new();
    private readonly DispatcherTimer _freshnessTimer = new() { Interval = TimeSpan.FromSeconds(2) };
    private string _gsiToken = string.Empty;
    private string _botEspToken = string.Empty;
    private string? _observerSteamId;
    private string? _observerDisplayName;
    private BotEspSnapshot? _latestBotEspSnapshot;
    private string? _botEspSnippetSteamId;
    private static readonly System.Text.Json.JsonSerializerOptions BotEspJsonOptions =
        new(System.Text.Json.JsonSerializerDefaults.Web);
    private DateTimeOffset? _lastGsiUpdateUtc;

    public MainWindow()
    {
        App.Log("MainWindow constructor: InitializeComponent starting.");
        InitializeComponent();
        SetDisconnected("INICIANDO RECEPTOR LOCAL");
        _freshnessTimer.Tick += FreshnessTimer_Tick;
        App.Log("MainWindow constructor completed.");
    }

    private async void Window_Loaded(object sender, RoutedEventArgs e)
    {
        App.Log("Window_Loaded entered.");
        try
        {
            Left = Math.Max(0, SystemParameters.WorkArea.Right - Width - 28);
            Top = Math.Max(10, SystemParameters.WorkArea.Top + 28);
            var handle = new WindowInteropHelper(this).Handle;
            App.Log($"Window handle: 0x{handle.ToInt64():X}.");
            _source = HwndSource.FromHwnd(handle);
            _source?.AddHook(WindowProc);

            var toggleOk = RegisterHotKey(handle, HotkeyToggle, ModControl | ModShift, VkO);
            App.Log($"Toggle hotkey registered={toggleOk}; Win32={System.Runtime.InteropServices.Marshal.GetLastWin32Error()}.");
            var quitOk = RegisterHotKey(handle, HotkeyQuit, ModControl | ModShift, VkQ);
            App.Log($"Quit hotkey registered={quitOk}; Win32={System.Runtime.InteropServices.Marshal.GetLastWin32Error()}.");
            var espOk = RegisterHotKey(handle, HotkeyBotEsp, ModControl | ModShift, VkE);
            App.Log($"Bot ESP hotkey registered={espOk}; Win32={System.Runtime.InteropServices.Marshal.GetLastWin32Error()}.");

            try
            {
                ApplyHudWindowStyle(handle);
                App.Log("Interactive HUD window styles applied.");
            }
            catch (Exception ex)
            {
                App.Log($"Optional HUD window style skipped; HUD remains visible: {ex}");
            }

            _botEspToken = BotEspIntegrationInstaller.GetToken();
            try
            {
                _botEspReceiver = new BotEspHttpReceiver();
                await _botEspReceiver.StartAsync(_botEspToken, HandleBotEspPayloadAsync);
                App.Log($"Bot-only ESP receiver listening on 127.0.0.1:{BotEspHttpReceiver.DefaultPort}/bot-esp.");
            }
            catch (Exception botEspException)
            {
                App.Log($"Bot ESP receiver could not start; normal GSI HUD remains available: {botEspException}");
                _botEspReceiver = null;
                EspBotButton.IsEnabled = false;
            }

            _gsiToken = GsiIntegrationInstaller.GetOrCreateToken();
            App.Log("Local GSI token loaded/created.");
            _receiver = new GsiHttpReceiver();
            await _receiver.StartAsync(HandleGsiPayloadAsync);
            _freshnessTimer.Start();
            App.Log($"Receiver listening on 127.0.0.1:{GsiHttpReceiver.DefaultPort}/gsi.");

            var install = await GsiIntegrationInstaller.EnsureInstalledAsync(_gsiToken);
            App.Log($"GSI install success={install.Success}; message={install.Message}; path={install.ConfigPath ?? "(none)"}.");
            if (!install.Success)
            {
                SetReceiverError(install.Message);
                return;
            }

            StatusText.Text = "GSI ATIVO · ABRA O CS2";
            StatusDot.Fill = new SolidColorBrush(Color.FromRgb(245, 158, 11));
            MapText.Text = "GSI PROJECT B INSTALADO  ·  PORTA 5105";
        }
        catch (System.Net.Sockets.SocketException ex)
        {
            App.Log($"Socket startup error: {ex}");
            SetReceiverError("PORTA 5105 OCUPADA · FECHE OUTRO PROGRAMA QUE A UTILIZE");
        }
        catch (Exception ex)
        {
            App.Log($"Window_Loaded failed: {ex}");
            SetReceiverError($"FALHA AO INICIAR: {ex.Message}");
        }
    }

    private async Task<bool> HandleGsiPayloadAsync(string json)
    {
        try
        {
            if (!_accumulator.TryApply(json, _gsiToken, out var snapshot, out var error))
            {
                App.Log($"GSI payload rejected: {error}.");
                if (error == "invalid_gsi_token")
                    await Dispatcher.InvokeAsync(() => SetReceiverError("TOKEN GSI INVÁLIDO · REINSTALE A INTEGRAÇÃO"));
                return false;
            }

            await Dispatcher.InvokeAsync(() =>
            {
                _lastGsiUpdateUtc = DateTimeOffset.UtcNow;
                ApplySnapshot(snapshot);
                UpdateBotEspObserverBinding(snapshot);
            });
            return true;
        }
        catch (Exception ex)
        {
            App.Log($"GSI payload handler failed: {ex}");
            return false;
        }
    }

    private void FreshnessTimer_Tick(object? sender, EventArgs e)
    {
        if (_lastGsiUpdateUtc.HasValue &&
            DateTimeOffset.UtcNow - _lastGsiUpdateUtc.Value > TimeSpan.FromSeconds(18))
        {
            _lastGsiUpdateUtc = null;
            _observerSteamId = null;
            _observerDisplayName = null;
            _latestBotEspSnapshot = null;
            EspBotButton.IsEnabled = false;
            _botEspOverlay?.Close();
            _botEspOverlay = null;
            SetDisconnected("CS2 DESCONECTADO");
        }
    }

    private async void Window_Closed(object? sender, EventArgs e)
    {
        App.Log("MainWindow closed.");
        _freshnessTimer.Stop();
        if (_botEspOverlay is not null)
        {
            _botEspOverlay.Close();
            _botEspOverlay = null;
        }
        if (_botEspReceiver is not null)
        {
            try { await _botEspReceiver.DisposeAsync(); }
            catch (Exception ex) { App.Log($"Bot ESP receiver shutdown error: {ex}"); }
        }
        if (_receiver is not null)
        {
            try { await _receiver.DisposeAsync(); }
            catch (Exception ex) { App.Log($"Receiver shutdown error: {ex}"); }
        }
        var handle = new WindowInteropHelper(this).Handle;
        if (handle != IntPtr.Zero)
        {
            UnregisterHotKey(handle, HotkeyToggle);
            UnregisterHotKey(handle, HotkeyQuit);
            UnregisterHotKey(handle, HotkeyBotEsp);
        }
        _source?.RemoveHook(WindowProc);
        _source = null;
    }

    public void SetDisconnected(string message)
    {
        _lastGsiUpdateUtc = null;
        _observerSteamId = null;
        _observerDisplayName = null;
        _latestBotEspSnapshot = null;
        EspBotButton.IsEnabled = false;
        if (_botEspOverlay is not null)
        {
            _botEspOverlay.Close();
            _botEspOverlay = null;
        }
        StatusText.Text = message;
        StatusDot.Fill = new SolidColorBrush(Color.FromRgb(245, 158, 11));
        MapText.Text = "ABRA O CS2 PARA INICIAR A INTEGRAÇÃO";
        PlayerText.Text = "—";
        RoundText.Text = "ROUND —";
        ScoreText.Text = "CT —  :  — T";
        HealthText.Text = "—";
        ArmorText.Text = "—";
        HealthBar.Value = 0;
        ArmorBar.Value = 0;
        MoneyText.Text = "$ —";
        KdaText.Text = "— / — / —";
        MvpText.Text = "MVP —  ·  SCORE —";
        WeaponText.Text = "—";
        AmmoText.Text = "— / —";
    }

    public void ApplySnapshot(GsiHudSnapshot snapshot)
    {
        StatusText.Text = "GSI CONECTADO";
        StatusDot.Fill = new SolidColorBrush(Color.FromRgb(74, 222, 128));
        var map = string.IsNullOrWhiteSpace(snapshot.MapName) ? "MAPA —" : snapshot.MapName.ToUpperInvariant();
        var phase = snapshot.MapPhase ?? snapshot.RoundPhase ?? "—";
        MapText.Text = $"{map}   ·   {phase.ToUpperInvariant()}";
        PlayerText.Text = snapshot.PlayerName ?? "JOGADOR LOCAL";
        RoundText.Text = snapshot.RoundNumber.HasValue ? $"ROUND {snapshot.RoundNumber.Value}" : $"ROUND {snapshot.RoundPhase?.ToUpperInvariant() ?? "—"}";
        ScoreText.Text = $"CT {snapshot.CtScore?.ToString() ?? "—"}  :  {snapshot.TScore?.ToString() ?? "—"} T";
        var health = Math.Clamp(snapshot.Health.GetValueOrDefault(), 0, 100);
        var armor = Math.Clamp(snapshot.Armor.GetValueOrDefault(), 0, 100);
        HealthText.Text = snapshot.Health?.ToString() ?? "—";
        ArmorText.Text = snapshot.Armor?.ToString() ?? "—";
        HealthBar.Value = health;
        ArmorBar.Value = armor;
        HealthBar.Foreground = health <= 30
            ? new SolidColorBrush(Color.FromRgb(248, 113, 113))
            : new SolidColorBrush(Color.FromRgb(34, 197, 94));
        MoneyText.Text = snapshot.Money.HasValue ? $"$ {snapshot.Money.Value:N0}" : "$ —";
        KdaText.Text = $"{snapshot.Kills?.ToString() ?? "—"} / {snapshot.Assists?.ToString() ?? "—"} / {snapshot.Deaths?.ToString() ?? "—"}";
        MvpText.Text = $"MVP {snapshot.Mvps?.ToString() ?? "—"}  ·  SCORE {snapshot.Score?.ToString() ?? "—"}";
        WeaponText.Text = snapshot.ActiveWeapon?.Replace("weapon_", "", StringComparison.OrdinalIgnoreCase).ToUpperInvariant() ?? "—";
        AmmoText.Text = snapshot.AmmoClip.HasValue
            ? $"{snapshot.AmmoClip.Value} / {snapshot.AmmoReserve?.ToString() ?? "—"}"
            : "— / —";
    }

    public void SetReceiverError(string message)
    {
        App.Log($"Receiver status error: {message}");
        StatusText.Text = "CONFIGURAÇÃO NECESSÁRIA";
        StatusDot.Fill = new SolidColorBrush(Color.FromRgb(248, 113, 113));
        MapText.Text = message;
    }

    private IntPtr WindowProc(IntPtr hwnd, int message, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        if (message == WmHotkey)
        {
            var id = wParam.ToInt32();
            if (id == HotkeyToggle)
            {
                if (IsVisible) Hide();
                else Show();
                handled = true;
            }
            else if (id == HotkeyBotEsp)
            {
                ToggleBotEspOverlay();
                handled = true;
            }
            else if (id == HotkeyQuit)
            {
                Application.Current.Shutdown();
                handled = true;
            }
        }
        return IntPtr.Zero;
    }

    private void UpdateBotEspObserverBinding(GsiHudSnapshot snapshot)
    {
        if (string.IsNullOrWhiteSpace(snapshot.ProviderSteamId))
            return;

        _observerSteamId = snapshot.ProviderSteamId;
        _observerDisplayName = snapshot.PlayerName;
        EspBotButton.IsEnabled = _botEspReceiver is not null;

        if (_botEspReceiver is null ||
            string.Equals(_botEspSnippetSteamId, _observerSteamId, StringComparison.Ordinal))
            return;

        try
        {
            var path = BotEspIntegrationInstaller.WriteServerConfigSnippet(
                _observerSteamId,
                _botEspToken);
            _botEspSnippetSteamId = _observerSteamId;
            App.Log($"Bot-only server config snippet created at {path}; secret value was not logged.");
        }
        catch (Exception exception)
        {
            App.Log($"Could not create Bot ESP server config snippet: {exception}");
            EspBotButton.IsEnabled = false;
        }
    }

    private async Task<bool> HandleBotEspPayloadAsync(string json)
    {
        try
        {
            var snapshot = System.Text.Json.JsonSerializer.Deserialize<BotEspSnapshot>(
                json, BotEspJsonOptions);
            var errors = BotEspSnapshotValidator.Validate(snapshot);
            if (errors.Count > 0 || snapshot is null)
            {
                App.Log($"Bot ESP payload rejected by contract validator: {string.Join("; ", errors)}");
                return false;
            }

            // The feed must be bound to the same SteamID and nickname currently
            // identified by the local GSI provider. Only server-validated bots and line-of-sight-confirmed enemy players cross this path.
            if (string.IsNullOrWhiteSpace(_observerSteamId) ||
                !string.Equals(snapshot.ObserverSteamId, _observerSteamId, StringComparison.Ordinal) ||
                !string.Equals(snapshot.ObserverDisplayName, _observerDisplayName, StringComparison.OrdinalIgnoreCase))
            {
                App.Log("Bot ESP feed rejected because observer identity does not match current local GSI identity.");
                return false;
            }

            await Dispatcher.InvokeAsync(() =>
            {
                _latestBotEspSnapshot = snapshot;
                _botEspOverlay?.SetSnapshot(snapshot);
            });
            return true;
        }
        catch (Exception exception)
        {
            App.Log($"Bot ESP payload handler failed: {exception}");
            return false;
        }
    }

    private void EspBotButton_Click(object sender, RoutedEventArgs e) => ToggleBotEspOverlay();

    private void ToggleBotEspOverlay()
    {
        try
        {
            if (_observerSteamId is null || _botEspReceiver is null)
            {
                SetReceiverError("ESP BOT AGUARDANDO IDENTIDADE GSI");
                return;
            }

            if (_botEspOverlay is null)
            {
                _botEspOverlay = new BotEspOverlayWindow();
                _botEspOverlay.Closed += (_, _) => _botEspOverlay = null;
                if (_latestBotEspSnapshot is not null)
                    _botEspOverlay.SetSnapshot(_latestBotEspSnapshot);
                _botEspOverlay.Show();
                App.Log("Live ESP overlay opened.");
                return;
            }

            if (_botEspOverlay.IsVisible)
            {
                _botEspOverlay.Hide();
                App.Log("Live ESP overlay hidden.");
            }
            else
            {
                _botEspOverlay.Show();
                if (_latestBotEspSnapshot is not null)
                    _botEspOverlay.SetSnapshot(_latestBotEspSnapshot);
                App.Log("Live ESP overlay shown.");
            }
        }
        catch (Exception exception)
        {
            App.Log($"Bot ESP overlay failed: {exception}");
            SetReceiverError($"FALHA AO ABRIR ESP BOT: {exception.Message}");
        }
    }

    private static void ApplyHudWindowStyle(IntPtr hwnd)
    {
        const int GwlExStyle = -20;
        const long WsExLayered = 0x00080000L;
        const long WsExToolWindow = 0x00000080L;
        var style = GetWindowLongPtr(hwnd, GwlExStyle).ToInt64();
        // The compact HUD includes an interactive ESP BOT button. The separate
        // full-screen BotEspOverlayWindow remains click-through.
        var result = SetWindowLongPtr(hwnd, GwlExStyle,
            new IntPtr(style | WsExLayered | WsExToolWindow));
        var error = System.Runtime.InteropServices.Marshal.GetLastWin32Error();
        if (result == IntPtr.Zero && error != 0)
            throw new System.ComponentModel.Win32Exception(error);
    }

    [System.Runtime.InteropServices.DllImport("user32.dll", SetLastError = true)]
    private static extern bool RegisterHotKey(IntPtr hWnd, int id, uint fsModifiers, int vk);
    [System.Runtime.InteropServices.DllImport("user32.dll", SetLastError = true)]
    private static extern bool UnregisterHotKey(IntPtr hWnd, int id);
    [System.Runtime.InteropServices.DllImport("user32.dll", EntryPoint = "GetWindowLongPtrW", SetLastError = true)]
    private static extern IntPtr GetWindowLongPtr(IntPtr hWnd, int nIndex);
    [System.Runtime.InteropServices.DllImport("user32.dll", EntryPoint = "SetWindowLongPtrW", SetLastError = true)]
    private static extern IntPtr SetWindowLongPtr(IntPtr hWnd, int nIndex, IntPtr dwNewLong);
}