using System;
using System.Threading.Tasks;
using System.Windows;
using Panewise.Core;

namespace Panewise;

/// <summary>Het installatievenster: één scherm met twee opties en een knop.</summary>
public partial class InstallerWindow : Wpf.Ui.Controls.FluentWindow
{
    public InstallerWindow()
    {
        InitializeComponent();
        VersionText.Text = Text.Format("Install.Version", Installer.DisplayVersion);
        LocationText.Text = Text.Format("Install.Location", Installer.InstallDir);
        string? existing = Installer.InstalledVersion();
        if (existing is not null)
        {
            ExistingText.Text = Text.Format("Install.Existing", existing);
            ExistingText.Visibility = Visibility.Visible;
            InstallButton.Content = Text.Get("Install.Update");
            AutostartBox.IsChecked = Autostart.IsEnabled;
            DesktopBox.IsChecked = Installer.HasDesktopLink;
        }
    }

    async void Install_Click(object sender, RoutedEventArgs e)
    {
        bool autostart = AutostartBox.IsChecked == true, desktop = DesktopBox.IsChecked == true;
        InstallButton.IsEnabled = CancelButton.IsEnabled = AutostartBox.IsEnabled = DesktopBox.IsEnabled = false;
        ErrorText.Visibility = Visibility.Collapsed;
        BusyPanel.Visibility = Visibility.Visible;
        try
        {
            await Task.Run(() => Installer.Install(autostart, desktop));
            Installer.LaunchInstalled();
            Close();
        }
        catch (Exception ex)
        {
            ErrorText.Text = ex is InvalidOperationException ? ex.Message : Text.Format("Install.Failed", ex.Message);
            ErrorText.Visibility = Visibility.Visible;
            BusyPanel.Visibility = Visibility.Collapsed;
            InstallButton.IsEnabled = CancelButton.IsEnabled = AutostartBox.IsEnabled = DesktopBox.IsEnabled = true;
        }
    }

    void Cancel_Click(object sender, RoutedEventArgs e) => Close();
}
