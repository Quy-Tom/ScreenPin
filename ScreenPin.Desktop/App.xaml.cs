using System.Windows;
using ScreenPin.Services;

namespace ScreenPin;

/// <summary>
/// Interaction logic for App.xaml
/// </summary>
public partial class App : System.Windows.Application
{
    public static bool IsStartupLaunch
    {
        get;
        private set;
    }

    private Mutex? _instanceMutex;

    private bool _ownsMutex;


    protected override void OnStartup(
        StartupEventArgs e)
    {
        _instanceMutex = new Mutex(
            initiallyOwned: true,
            name: @"Local\ScreenPin.SingleInstance",
            createdNew: out bool createdNew);

        _ownsMutex = createdNew;

        if (!createdNew)
        {
            _instanceMutex.Dispose();
            _instanceMutex = null;

            Shutdown();

            return;
        }

        IsStartupLaunch = Array.Exists(
            e.Args,
            arg => string.Equals(
                arg,
                "--startup",
                StringComparison.OrdinalIgnoreCase));

        SettingsService.Instance.Load();

        base.OnStartup(e);
    }

    protected override void OnExit(ExitEventArgs e)
    {
        try
        {
            base.OnExit(e);
        }
        finally
        {
            if (_instanceMutex != null)
            {
                if (_ownsMutex)
                {
                    _instanceMutex.ReleaseMutex();

                    _ownsMutex = false;
                }

                _instanceMutex.Dispose();

                _instanceMutex = null;
            }
        }
    }

}

