using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace RouteFit.App;

public partial class MainWindow : Window
{
    public MainWindow()
    {
        InitializeComponent();
    }

    /// <summary>Programmatic page switch (used by screenshot rendering).</summary>
    public void SelectPage(string page)
    {
        var map = new System.Collections.Generic.Dictionary<string, RadioButton?>
        {
            ["Dashboard"] = NavDashboard, ["Locations"] = NavLocations,
            ["Security"] = NavSecurity, ["Settings"] = NavSettings, ["Diagnostics"] = NavDiagnostics,
        };
        if (map.TryGetValue(page, out var btn) && btn is not null) btn.IsChecked = true;
    }

    /// <summary>Simple page switcher driven by the left rail radio buttons.</summary>
    private void OnNav(object sender, RoutedEventArgs e)
    {
        if (PageDashboard is null) return; // not yet realised during init

        var pages = new (RadioButton? Nav, FrameworkElement Page)[]
        {
            (NavDashboard, PageDashboard),
            (NavLocations, PageLocations),
            (NavSecurity, PageSecurity),
            (NavSettings, PageSettings),
            (NavDiagnostics, PageDiagnostics),
        };
        foreach (var (nav, page) in pages)
            page.Visibility = nav is { IsChecked: true } ? Visibility.Visible : Visibility.Collapsed;
    }
}
