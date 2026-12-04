using System;
using System.IO;
using System.Windows;

namespace ScreenPin.Views;

public partial class SettingsWindow
{
    private bool _browserPairingKeyVisible;

    private static string ReadBrowserPairingKey()
    {
        string path = Path.Combine(Environment.GetFolderPath(
            Environment.SpecialFolder.LocalApplicationData),
            "ScreenPin", "browser-pairing.key");
        if (!File.Exists(path))
            throw new InvalidOperationException("Pairing key is unavailable. Restart ScreenPin and try again.");
        string key = File.ReadAllText(path).Trim();
        if (key.Length != 64 || !Array.TrueForAll(key.ToCharArray(), Uri.IsHexDigit))
            throw new InvalidOperationException("Pairing key is invalid. Restart ScreenPin and try again.");
        return key;
    }

    private void HideBrowserPairingKey()
    {
        BrowserPairingKeyText.Text = "••••••••••••••••••••••••";
        TogglePairingKeyButton.Content = "Show key";
        _browserPairingKeyVisible = false;
    }

    private void TogglePairingKey_Click(object sender, RoutedEventArgs e)
    {
        if (_browserPairingKeyVisible)
        {
            HideBrowserPairingKey();
            return;
        }
        try
        {
            BrowserPairingKeyText.Text = ReadBrowserPairingKey();
            TogglePairingKeyButton.Content = "Hide key";
            _browserPairingKeyVisible = true;
            BrowserPairingFeedback.Text = "Keep your pairing key private.";
        }
        catch (Exception ex)
        {
            HideBrowserPairingKey();
            BrowserPairingFeedback.Text = ex.Message;
        }
    }

    private void CopyPairingKey_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            System.Windows.Clipboard.SetText(ReadBrowserPairingKey());
            BrowserPairingFeedback.Text = "Pairing key copied. Paste it into the ScreenPin extension.";
        }
        catch (Exception ex)
        {
            BrowserPairingFeedback.Text = ex.Message;
        }
    }
}
