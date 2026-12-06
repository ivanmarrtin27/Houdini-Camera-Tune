using System.Windows;
using CameraTune.Localization;
using CameraTune.Settings;

namespace CameraTune;

public partial class App : Application
{
    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        var settings = SettingsStore.LoadOrDefault();
        LocalizationManager.Initialize(settings.Language);
    }
}
