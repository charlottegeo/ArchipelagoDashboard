using System.Windows;
using System.Windows.Media;
using MaterialDesignThemes.Wpf;

namespace ArchipelagoDashboard;

public partial class App : Application
{
    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        ApplyArchipelagoMaterialTheme();

        new MainWindow().Show();
    }

    private static void ApplyArchipelagoMaterialTheme()
    {
        Color primary = (Color)ColorConverter.ConvertFromString("#B0197E")!;
        Color secondary = (Color)ColorConverter.ConvertFromString("#E11C52")!;

        var paletteHelper = new PaletteHelper();
        var theme = paletteHelper.GetTheme();
        theme.SetPrimaryColor(primary);
        theme.SetSecondaryColor(secondary);
        theme.SetBaseTheme(BaseTheme.Dark);
        paletteHelper.SetTheme(theme);
    }
}
