using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using RouteFit.App.ViewModels;

namespace RouteFit.App;

public partial class App : Application
{
    protected override async void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        // Headless screenshot mode: render the real window tree to PNGs.
        // Usage: RouteFit.exe --render-shots C:\path\to\out
        var shotsIdx = Array.IndexOf(e.Args, "--render-shots");
        if (shotsIdx >= 0 && shotsIdx + 1 < e.Args.Length)
        {
            try { await RenderScreenshotsAsync(e.Args[shotsIdx + 1]); }
            catch (Exception ex) { File.WriteAllText(Path.Combine(e.Args[shotsIdx + 1], "error.txt"), ex.ToString()); }
            Shutdown(0);
            return;
        }

        DispatcherUnhandledException += (_, args) =>
        {
            MessageBox.Show($"RouteFit hit an unexpected error:\n\n{args.Exception.Message}",
                "RouteFit", MessageBoxButton.OK, MessageBoxImage.Error);
            args.Handled = true;
        };

        var vm = new MainViewModel();
        var window = new MainWindow { DataContext = vm };

        vm.UpdateReady = () =>
        {
            var dlg = new UpdateDialog(vm) { Owner = window };
            dlg.ShowDialog();
        };

        window.Show();

        try { await vm.InitialiseAsync(); }
        catch (Exception ex)
        {
            MessageBox.Show($"RouteFit started, but could not read its initial state:\n\n{ex.Message}",
                "RouteFit", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }

        // First-run setup wizard.
        try
        {
            if (!vm.SettingsSetupComplete)
            {
                var wizard = new SetupWizard(vm) { Owner = window };
                wizard.ShowDialog();
                vm.MarkSetupComplete();
            }
        }
        catch { /* wizard failure must not block the app */ }

        _ = Dispatcher.InvokeAsync(async () =>
        {
            await Task.Delay(TimeSpan.FromSeconds(4));
            try { await vm.CheckForUpdatesOnStartupAsync(); } catch { /* offline is fine */ }
        });
    }

    /// <summary>
    /// Renders each page of the real UI to a PNG. Uses RenderTargetBitmap so it
    /// works without an interactive desktop (session 0), producing genuine
    /// captures of the actual application, not mockups.
    /// </summary>
    private static async Task RenderScreenshotsAsync(string outDir)
    {
        Directory.CreateDirectory(outDir);
        var vm = new MainViewModel();
        var window = new MainWindow { DataContext = vm, Width = 1120, Height = 760 };
        window.Show();
        await vm.InitialiseAsync();
        await Task.Delay(600); // let layout settle

        var pages = new (string Name, Action Select)[]
        {
            ("dashboard", () => window.SelectPage("Dashboard")),
            ("locations", () => window.SelectPage("Locations")),
            ("security", () => window.SelectPage("Security")),
            ("diagnostics", () => window.SelectPage("Diagnostics")),
            ("settings", () => window.SelectPage("Settings")),
        };

        foreach (var (name, select) in pages)
        {
            select();
            await Task.Delay(250);
            window.UpdateLayout();
            SaveVisual(window, Path.Combine(outDir, name + ".png"));
        }

        window.Close();
    }

    private static void SaveVisual(FrameworkElement element, string path)
    {
        element.UpdateLayout();
        var w = (int)Math.Ceiling(element.ActualWidth);
        var h = (int)Math.Ceiling(element.ActualHeight);
        if (w <= 0 || h <= 0) { w = 1120; h = 760; }

        var bmp = new RenderTargetBitmap(w, h, 96, 96, PixelFormats.Pbgra32);
        // Render via a VisualBrush drawing context so element opacity/effects apply.
        var dv = new DrawingVisual();
        using (var dc = dv.RenderOpen())
        {
            var brush = new VisualBrush(element) { Stretch = Stretch.None, AlignmentX = AlignmentX.Left, AlignmentY = AlignmentY.Top };
            dc.DrawRectangle(brush, null, new Rect(0, 0, w, h));
        }
        bmp.Render(dv);

        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(bmp));
        using var fs = File.Create(path);
        encoder.Save(fs);
    }
}
