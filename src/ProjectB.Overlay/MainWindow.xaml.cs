using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.NetworkInformation;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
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
    private BotEspNetworkSettings _networkSettings = new();
    private DateTimeOffset? _lastBotEspUpdateUtc;
    private static readonly System.Text.Json.JsonSerializerOptions BotEspJsonOptions =
        new(System.Text.Json.JsonSerializerDefaults.Web);
    private DateTimeOffset? _lastGsiUpdateUtc;

    public MainWindow()
    {
        App.Log("MainWindow constructor: InitializeComponent starting.");
        InitializeComponent();
        _networkSettings = BotEspIntegrationInstaller.LoadNetworkSettings();
        SetNetworkFields(_networkSettings);
        SetDisconnected("INICIANDO RECEPTORES");
        _freshnessTimer.Tick += FreshnessTimer_Tick;
        App.Log("MainWindow constructor completed.");
    }

    private async void Window_Loaded(object sender, RoutedEventArgs e)
    {
        App.Log("Window_Loaded entered.");
        try
        {
            Left = Math.Max(10, SystemParameters.WorkArea.Right - Width - 28);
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
            await StartBotEspReceiverAsync(_networkSettings);

            _gsiToken = GsiIntegrationInstaller.GetOrCreateToken();
            App.Log("Local GSI token loaded/created.");
            _receiver = new GsiHttpReceiver();
            await _receiver.StartAsync(HandleGsiPayloadAsync);
            _freshnessTimer.Start();
            App.Log($"GSI receiver listening on 127.0.0.1:{GsiHttpReceiver.DefaultPort}/gsi.");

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

    private async Task<bool> StartBotEspReceiverAsync(BotEspNetworkSettings settings)
    {
        if (!settings.TryResolve(out var listenAddress, out var allowedRemoteAddress, out _, out var error))
        {
            NetworkStatusText.Text = error;
            EspBotButton.IsEnabled = false;
            return false;
        }

        if (!IPAddress.IsLoopback(listenAddress) && !IsAssignedLocalIPv4(listenAddress))
        {
            NetworkStatusText.Text =
                $"O IP {listenAddress} não está atribuído a este computador. Confira o ipconfig ou selecione o IP da interface VPN.";
            EspBotButton.IsEnabled = false;
            return false;
        }

        if (_botEspReceiver is not null)
        {
            try { await _botEspReceiver.DisposeAsync(); }
            catch (Exception ex) { App.Log($"Previous Bot ESP receiver shutdown error: {ex}"); }
            _botEspReceiver = null;
        }

        var receiver = new BotEspHttpReceiver(listenAddress, allowedRemoteAddress);
        try
        {
            await receiver.StartAsync(_botEspToken, HandleBotEspPayloadAsync);
            _botEspReceiver = receiver;

            _lastBotEspUpdateUtc = null;
            NetworkStatusText.Text = allowedRemoteAddress is null
                ? "Receiver local ativo em 127.0.0.1:5106. Aguardando o primeiro pacote do servidor dedicado nesta máquina."
                : $"Receiver ativo em {listenAddress}:5106. Origem permitida: {allowedRemoteAddress}. Aguardando feed pela VPN/rede isolada.";

            App.Log(allowedRemoteAddress is null
                ? "Bot ESP receiver listening on loopback 127.0.0.1:5106."
                : $"Bot ESP receiver listening on {listenAddress}:5106; allowed source {allowedRemoteAddress}.");

            EspBotButton.IsEnabled = !string.IsNullOrWhiteSpace(_observerSteamId);
            if (!string.IsNullOrWhiteSpace(_observerSteamId))
                RefreshServerConfigSnippet();

            return true;
        }
        catch (Exception ex)
        {
            try { await receiver.DisposeAsync(); }
            catch { }
            App.Log($"Bot ESP receiver could not start: {ex}");
            NetworkStatusText.Text = $"Não foi possível abrir {listenAddress}:{BotEspHttpReceiver.DefaultPort}. Verifique se a porta está livre. {ex.Message}";
            _botEspReceiver = null;
            EspBotButton.IsEnabled = false;
            return false;
        }
    }

    private static bool IsAssignedLocalIPv4(IPAddress address)
    {
        try
        {
            return NetworkInterface.GetAllNetworkInterfaces()
                .Where(adapter => adapter.OperationalStatus == OperationalStatus.Up)
                .SelectMany(adapter => adapter.GetIPProperties().UnicastAddresses)
                .Any(unicast => unicast.Address.Equals(address));
        }
        catch
        {
            return false;
        }
    }

    private void SetNetworkFields(BotEspNetworkSettings settings)
    {
        for (var index = 0; index < NetworkModeCombo.Items.Count; index++)
        {
            if (NetworkModeCombo.Items[index] is ComboBoxItem item &&
                string.Equals(item.Tag?.ToString(), settings.Mode, StringComparison.OrdinalIgnoreCase))
            {
                NetworkModeCombo.SelectedIndex = index;
                break;
            }
        }

        if (NetworkModeCombo.SelectedIndex < 0)
            NetworkModeCombo.SelectedIndex = 0;

        ServerIpTextBox.Text = settings.ServerIp;
        OverlayIpTextBox.Text = settings.OverlayIp;
        UpdateNetworkFieldsEnabled();
    }

    private bool IsPrivateNetworkMode =>
        (NetworkModeCombo.SelectedItem as ComboBoxItem)?.Tag?.ToString() == "private-network";

    private void UpdateNetworkFieldsEnabled()
    {
        var remote = IsPrivateNetworkMode;
        ServerIpTextBox.IsEnabled = remote;
        OverlayIpTextBox.IsEnabled = remote;
        ServerIpTextBox.Opacity = remote ? 1.0 : 0.55;
        OverlayIpTextBox.Opacity = remote ? 1.0 : 0.55;
    }

    private void NetworkModeCombo_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (ServerIpTextBox is null || OverlayIpTextBox is null)
            return;
        UpdateNetworkFieldsEnabled();
    }

    private async void ApplyNetworkSettings_Click(object sender, RoutedEventArgs e)
    {
        ApplyNetworkButton.IsEnabled = false;
        var originalText = ApplyNetworkButton.Content;
        ApplyNetworkButton.Content = "APLICANDO...";

        try
        {
            var mode = (NetworkModeCombo.SelectedItem as ComboBoxItem)?.Tag?.ToString() ?? "local";
            var settings = mode == "private-network"
                ? new BotEspNetworkSettings
                {
                    Mode = "private-network",
                    ServerIp = ServerIpTextBox.Text.Trim(),
                    OverlayIp = OverlayIpTextBox.Text.Trim()
                }
                : new BotEspNetworkSettings();

            if (!settings.TryResolve(out var listenAddress, out _, out var endpoint, out var error))
            {
                NetworkStatusText.Text = error;
                return;
            }

            if (!IPAddress.IsLoopback(listenAddress) && !IsAssignedLocalIPv4(listenAddress))
            {
                NetworkStatusText.Text =
                    $"O IP do overlay ({listenAddress}) não pertence a este computador. Rode ipconfig e informe um IPv4 ativo desta máquina.";
                return;
            }

            var previousSettings = _networkSettings;
            var settingsPath = BotEspIntegrationInstaller.SaveNetworkSettings(settings);

            if (!await StartBotEspReceiverAsync(settings))
            {
                BotEspIntegrationInstaller.SaveNetworkSettings(previousSettings);
                await StartBotEspReceiverAsync(previousSettings);
                SetNetworkFields(previousSettings);
                return;
            }

            _networkSettings = settings;
            if (!string.IsNullOrWhiteSpace(_observerSteamId))
                RefreshServerConfigSnippet();

            NetworkStatusText.Text += $" Configuração salva. Endpoint gerado: {endpoint} Arquivo: {BotEspIntegrationInstaller.GetServerConfigSnippetPath()}";
            App.Log($"Bot ESP network settings saved at {settingsPath}; endpoint={endpoint}; token omitted.");
        }
        catch (Exception ex)
        {
            App.Log($"Could not apply Bot ESP network settings: {ex}");
            NetworkStatusText.Text = $"Erro ao aplicar a rede: {ex.Message}";
        }
        finally
        {
            ApplyNetworkButton.IsEnabled = true;
            ApplyNetworkButton.Content = originalText;
        }
    }

    private void OpenConfigFolder_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            var path = GsiIntegrationInstaller.GetDataDirectory();
            Directory.CreateDirectory(path);
            Process.Start(new ProcessStartInfo
            {
                FileName = "explorer.exe",
                Arguments = $"\"{path}\"",
                UseShellExecute = true
            });
        }
        catch (Exception ex)
        {
            NetworkStatusText.Text = $"Não consegui abrir a pasta de configuração: {ex.Message}";
            App.Log($"Open config folder failed: {ex}");
        }
    }

    private void Header_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (e.ButtonState == MouseButtonState.Pressed)
            DragMove();
    }

    private void MinimizeButton_Click(object sender, RoutedEventArgs e) => WindowState = WindowState.Minimized;

    private void CloseButton_Click(object sender, RoutedEventArgs e) => Close();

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
        if (_lastBotEspUpdateUtc.HasValue &&
            DateTimeOffset.UtcNow - _lastBotEspUpdateUtc.Value > TimeSpan.FromMilliseconds(1500))
        {
            _lastBotEspUpdateUtc = null;
            _latestBotEspSnapshot = null;
            NetworkStatusText.Text = "Sem atualização do feed ESP. Aguardando pacote do servidor dedicado.";
        }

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
        _lastBotEspUpdateUtc = null;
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
        RoundText.Text = "—";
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
        RoundText.Text = snapshot.RoundNumber?.ToString() ?? snapshot.RoundPhase?.ToUpperInvariant() ?? "—";
        ScoreText.Text = $"CT {snapshot.CtScore?.ToString() ?? "—"}  :  {snapshot.TScore?.ToString() ?? "—"} T";
        var health = Math.Clamp(snapshot.Health.GetValueOrDefault(), 0, 100);
        var armor = Math.Clamp(snapshot.Armor.GetValueOrDefault(), 0, 100);
        HealthText.Text = snapshot.Health?.ToString() ?? "—";
        ArmorText.Text = snapshot.Armor?.ToString() ?? "—";
        HealthBar.Value = health;
        ArmorBar.Value = armor;
        HealthBar.Foreground = health <= 30
            ? new SolidColorBrush(Color.FromRgb(248, 113, 113))
            : new SolidColorBrush(Color.FromRgb(74, 222, 128));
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

        RefreshServerConfigSnippet();
    }

    private void RefreshServerConfigSnippet()
    {
        if (_botEspReceiver is null || string.IsNullOrWhiteSpace(_observerSteamId))
            return;

        try
        {
            var path = BotEspIntegrationInstaller.WriteServerConfigSnippet(
                _observerSteamId,
                _botEspToken);
            _botEspSnippetSteamId = _observerSteamId;
            App.Log($"Bot ESP server config snippet created at {path}; secret value was not logged.");
        }
        catch (Exception exception)
        {
            App.Log($"Could not create Bot ESP server config snippet: {exception}");
            NetworkStatusText.Text = $"Não foi possível gerar a configuração do servidor: {exception.Message}";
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

            // Bind every feed to the GSI identity currently received by this overlay.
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
                _lastBotEspUpdateUtc = DateTimeOffset.UtcNow;
                NetworkStatusText.Text =
                    $"FEED ATIVO · {snapshot.EnemyBots.Count} BOTS · {snapshot.VisibleEnemyPlayers.Count} PLAYERS VISÍVEIS · TICK {snapshot.Tick}";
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
                NetworkStatusText.Text = "ESP aguardando GSI e receiver ativo.";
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
            NetworkStatusText.Text = $"Falha ao abrir ESP: {exception.Message}";
        }
    }

    private IntPtr WindowProc(IntPtr hwnd, int message, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        if (message == WmHotkey)
        {
            switch (wParam.ToInt32())
            {
                case HotkeyToggle:
                    if (IsVisible) Hide();
                    else Show();
                    handled = true;
                    break;

                case HotkeyBotEsp:
                    ToggleBotEspOverlay();
                    handled = true;
                    break;

                case HotkeyQuit:
                    Application.Current.Shutdown();
                    handled = true;
                    break;
            }
        }

        return IntPtr.Zero;
    }

    private static void ApplyHudWindowStyle(IntPtr hwnd)
    {
        const int GwlExStyle = -20;
        const long WsExLayered = 0x00080000L;
        const long WsExToolWindow = 0x00000080L;
        var style = GetWindowLongPtr(hwnd, GwlExStyle).ToInt64();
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
