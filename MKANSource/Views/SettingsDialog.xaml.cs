using System.Windows;
using Microsoft.Win32;

namespace MKAN.Views;

public partial class SettingsDialog : Window
{
    public SettingsDialog(string catalogUrl, string kspPath, bool checkOnStartup)
    {
        InitializeComponent();
        CatalogUrlBox.Text = catalogUrl;
        KspPathBox.Text = kspPath;
        StartupCheckBox.IsChecked = checkOnStartup;
    }

    public string CatalogUrl => CatalogUrlBox.Text.Trim();
    public string KspPath => KspPathBox.Text.Trim();
    public bool CheckUpdatesOnStartup => StartupCheckBox.IsChecked == true;

    private void BrowseCatalog_Click(object sender, RoutedEventArgs e)
    {
        OpenFileDialog dlg = new()
        {
            Title = "Yerel catalog.json Seç",
            Filter = "JSON Dosyaları (*.json)|*.json|Tüm Dosyalar (*.*)|*.*"
        };

        if (dlg.ShowDialog(this) == true)
            CatalogUrlBox.Text = dlg.FileName;
    }

    private void BrowseKsp_Click(object sender, RoutedEventArgs e)
    {
        OpenFolderDialog dlg = new()
        {
            Title = "Kerbal Space Program Ana Klasörünü Seç"
        };

        if (dlg.ShowDialog(this) == true)
            KspPathBox.Text = dlg.FolderName;
    }

    private void Save_Click(object sender, RoutedEventArgs e)
    {
        DialogResult = true;
    }

    private void Cancel_Click(object sender, RoutedEventArgs e)
    {
        DialogResult = false;
    }
}
