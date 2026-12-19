using System.Diagnostics;
using System.IO;
using System.Windows;
using Microsoft.Win32;
using MKAN.Services;
using MKAN.ViewModels;

namespace MKAN.Views;

public partial class MainWindow : Window
{
    private readonly MainViewModel _vm;

    public MainWindow()
    {
        InitializeComponent();
        _vm = new MainViewModel();
        DataContext = _vm;
        Loaded += MainWindow_Loaded;
    }

    private async void MainWindow_Loaded(object sender, RoutedEventArgs e)
    {
        if (_vm.Settings.CheckUpdatesOnStartup)
            await _vm.RefreshAsync();
    }

    private async void Refresh_Click(object sender, RoutedEventArgs e)
    {
        await _vm.RefreshAsync();
    }

    private async void PickKspFolder_Click(object sender, RoutedEventArgs e)
    {
        OpenFolderDialog dlg = new()
        {
            Title = "Kerbal Space Program Klasörünü Seç"
        };

        if (dlg.ShowDialog(this) != true)
            return;

        if (!KspLocator.IsValidKspDirectory(dlg.FolderName))
        {
            MessageBox.Show(
                "Seçilen klasör geçerli bir Kerbal Space Program kurulumu gibi görünmüyor (GameData/Squad bulunamadı).",
                "MKAN",
                MessageBoxButton.OK,
                MessageBoxImage.Warning);
            return;
        }

        _vm.KspPath = dlg.FolderName;
        await _vm.RefreshAsync();
    }

    private void OpenCkan_Click(object sender, RoutedEventArgs e)
    {
        if (string.IsNullOrWhiteSpace(_vm.CkanExePath) || !File.Exists(_vm.CkanExePath))
            return;

        try
        {
            Process.Start(new ProcessStartInfo
            {
                FileName = _vm.CkanExePath,
                WorkingDirectory = Path.GetDirectoryName(_vm.CkanExePath)!,
                UseShellExecute = true
            });
        }
        catch (Exception ex)
        {
            MessageBox.Show("CKAN başlatılamadı: " + ex.Message, "MKAN", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    private async void Settings_Click(object sender, RoutedEventArgs e)
    {
        SettingsDialog dlg = new(
            _vm.Settings.CatalogUrl,
            _vm.KspPath,
            _vm.Settings.CheckUpdatesOnStartup)
        {
            Owner = this
        };

        if (dlg.ShowDialog() == true)
        {
            _vm.UpdateSettings(dlg.CatalogUrl, dlg.KspPath, dlg.CheckUpdatesOnStartup);
            await _vm.RefreshAsync();
        }
    }

    private async void ApplyChanges_Click(object sender, RoutedEventArgs e)
    {
        await _vm.ApplyPendingChangesAsync(ConfirmDependenciesAndConflicts);
    }

    private async void OneClickUpdateMods_Click(object sender, RoutedEventArgs e)
    {
        _vm.QueueAllUpdates();
        await _vm.ApplyPendingChangesAsync(ConfirmDependenciesAndConflicts);
    }

    private async void UpdateSelf_Click(object sender, RoutedEventArgs e)
    {
        MessageBoxResult res = MessageBox.Show(
            "MKAN'ın yeni sürümü indirilip uygulama yeniden başlatılacak. Devam edilsin mi?",
            "MKAN Güncellemesi",
            MessageBoxButton.YesNo,
            MessageBoxImage.Question);

        if (res == MessageBoxResult.Yes)
            await _vm.PerformSelfUpdateAsync();
    }

    private void SelectFriendPack_Click(object sender, RoutedEventArgs e)
    {
        _vm.SelectFriendPack();
    }

    private void QuickToggleSelectedMod_Click(object sender, RoutedEventArgs e)
    {
        _vm.SelectedMod?.ToggleQuickAction();
    }

    private void FilterAll_Checked(object sender, RoutedEventArgs e)
    {
        if (_vm is not null) _vm.FilterMode = ModFilterMode.All;
    }

    private void FilterInstalled_Checked(object sender, RoutedEventArgs e)
    {
        if (_vm is not null) _vm.FilterMode = ModFilterMode.Installed;
    }

    private void FilterUpdates_Checked(object sender, RoutedEventArgs e)
    {
        if (_vm is not null) _vm.FilterMode = ModFilterMode.Updates;
    }

    private void FilterNotInstalled_Checked(object sender, RoutedEventArgs e)
    {
        if (_vm is not null) _vm.FilterMode = ModFilterMode.NotInstalled;
    }

    private bool ConfirmDependenciesAndConflicts(List<ModItemViewModel> targets)
    {
        DependencyWarningDialog dlg = new(targets, _vm.CkanExePath)
        {
            Owner = this
        };
        return dlg.ShowDialog() == true && dlg.ProceedAnyway;
    }
}
