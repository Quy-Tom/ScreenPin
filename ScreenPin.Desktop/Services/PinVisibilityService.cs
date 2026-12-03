using System;
using System.Linq;
using System.Windows;
using ScreenPin.Views;
using ScreenPin.Rendering;

using Application = System.Windows.Application;

namespace ScreenPin.Services;

public sealed class PinVisibilityService
{
    public static PinVisibilityService Instance { get; }
        = new PinVisibilityService();

    public event Action? VisibilityChanged;

    private PinVisibilityService()
    {
    }

    private static PinWindow[] GetWpfPins()
    {
        return Application.Current.Windows
            .OfType<PinWindow>()
            .ToArray();
    }

    public int TotalPinCount =>
        GetWpfPins().Length +
        GpuPinWindow.GetActivePins().Length;

    public int VisiblePinCount =>
        GetWpfPins().Count(pin => pin.IsVisible) +
        GpuPinWindow.GetActivePins()
            .Count(pin => !pin.IsHidden);

    public int HiddenPinCount =>
        TotalPinCount - VisiblePinCount;

    public bool AreAllPinsHidden =>
        TotalPinCount > 0 &&
        VisiblePinCount == 0;

    public void HideAll()
    {
        Application.Current.Dispatcher.VerifyAccess();

        foreach (var pin in GetWpfPins())
        {
            if (pin.IsVisible)
                pin.Hide();
        }

        foreach (var pin in GpuPinWindow.GetActivePins())
        {
            pin.SetVisibility(false);
        }

        NotifyVisibilityChanged();
    }

    public void ShowAll()
    {
        Application.Current.Dispatcher.VerifyAccess();

        foreach (var pin in GetWpfPins())
        {
            if (!pin.IsVisible)
                pin.Show();
        }

        foreach (var pin in GpuPinWindow.GetActivePins())
        {
            pin.SetVisibility(true);
        }

        NotifyVisibilityChanged();
    }

    public void ToggleAll()
    {
        Application.Current.Dispatcher.VerifyAccess();

        if (TotalPinCount == 0)
            return;

        if (AreAllPinsHidden)
        {
            ShowAll();
        }
        else
        {
            HideAll();
        }
    }

    public void NotifyVisibilityChanged()
    {
        VisibilityChanged?.Invoke();
    }
}
