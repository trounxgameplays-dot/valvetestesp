using System;
using System.IO;
using System.Windows;
using System.Windows.Threading;

namespace ProjectB.Overlay;

public partial class App : Application
{
    public static string LogPath { get; } = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "ProjectB", "logs", "overlay-startup.log");

    public static void Log(string message)
    {
        try
        {
            var directory = Path.GetDirectoryName(LogPath);
            if (!string.IsNullOrWhiteSpace(directory))
                Directory.CreateDirectory(directory);
            File.AppendAllText(LogPath,
                $"[{DateTimeOffset.Now:O}] {message}{Environment.NewLine}");
        }
        catch { }
    }

    protected override void OnStartup(StartupEventArgs e)
    {
        DispatcherUnhandledException += OnDispatcherUnhandledException;
        AppDomain.CurrentDomain.UnhandledException += (_, args) => Log($"FATAL: {args.ExceptionObject}");
        TaskScheduler.UnobservedTaskException += (_, args) =>
        {
            Log($"UNOBSERVED TASK: {args.Exception}");
            args.SetObserved();
        };

        Log("=== Project B Overlay startup ===");
        Log($"OS: {Environment.OSVersion}; 64-bit process: {Environment.Is64BitProcess}");
        base.OnStartup(e);

        try
        {
            var window = new MainWindow();
            MainWindow = window;
            window.Show();
            Log("MainWindow.Show() completed.");
        }
        catch (Exception ex)
        {
            Log($"WINDOW CREATION FAILED: {ex}");
            MessageBox.Show(
                $"A HUD não conseguiu abrir. O diagnóstico foi salvo em:\n{LogPath}\n\n{ex.Message}",
                "Project B — falha ao iniciar", MessageBoxButton.OK, MessageBoxImage.Error);
            Shutdown(-1);
        }
    }

    protected override void OnExit(ExitEventArgs e)
    {
        Log($"Application exit: {e.ApplicationExitCode}");
        base.OnExit(e);
    }

    private void OnDispatcherUnhandledException(object sender, DispatcherUnhandledExceptionEventArgs e)
    {
        Log($"DISPATCHER ERROR: {e.Exception}");
        MessageBox.Show(
            $"Ocorreu um erro na HUD. Diagnóstico salvo em:\n{LogPath}\n\n{e.Exception.Message}",
            "Project B — erro", MessageBoxButton.OK, MessageBoxImage.Error);
        e.Handled = true;
    }
}