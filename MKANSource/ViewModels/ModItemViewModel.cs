using System.ComponentModel;
using System.Runtime.CompilerServices;
using System.Windows.Media;
using MKAN.Models;
using MKAN.Services;

namespace MKAN.ViewModels;

public sealed class ModItemViewModel : INotifyPropertyChanged
{
    private PendingOperation _pendingOperation;
    private bool _isSelectedInGrid;

    public ModItemViewModel(
        ModPackage package,
        ModInstallState installState,
        string? installedVersion,
        List<DependencyCheckResult> requiredDeps,
        List<DependencyCheckResult> recommendedDeps,
        List<string> activeCkanConflicts)
    {
        Package = package;
        InstallState = installState;
        InstalledVersion = installedVersion;
        RequiredDependencies = requiredDeps;
        RecommendedDependencies = recommendedDeps;
        ActiveCkanConflicts = activeCkanConflicts;
    }

    public event PropertyChangedEventHandler? PropertyChanged;

    public ModPackage Package { get; }
    public ModInstallState InstallState { get; }
    public string? InstalledVersion { get; }
    public List<DependencyCheckResult> RequiredDependencies { get; }
    public List<DependencyCheckResult> RecommendedDependencies { get; }
    public List<string> ActiveCkanConflicts { get; }

    public string Id => Package.Id;
    public string Name => Package.Name;
    public string Author => Package.Author;
    public string Category => Package.Category;
    public string LatestVersion => Package.Version;
    public string InstalledVersionDisplay => string.IsNullOrWhiteSpace(InstalledVersion) ? "—" : InstalledVersion;
    public string FormattedSize => Package.SizeBytes > 0 ? ModInstallerService.FormatBytes(Package.SizeBytes) : "—";
    public string Summary => Package.Summary;
    public string Description => Package.Description;
    public string Changelog => Package.Changelog;
    public string KspVersion => Package.KspVersion;
    public string TargetFoldersDisplay => Package.TargetFolders.Count > 0 ? string.Join(", ", Package.TargetFolders) : "GameData";

    public bool HasMissingRequiredDependencies => RequiredDependencies.Any(d => !d.IsSatisfied);
    public bool HasConflicts => ActiveCkanConflicts.Count > 0;
    public bool HasRecommendedDependencies => RecommendedDependencies.Count > 0;

    public string ConflictsDisplay => HasConflicts
        ? $"CKAN'da çakışan mod kurulu: {string.Join(", ", ActiveCkanConflicts)} (MKAN kurulumunda üzerine yazılır)"
        : string.Empty;

    public bool IsChecked
    {
        get => PendingOperation switch
        {
            PendingOperation.Install => true,
            PendingOperation.Update => true,
            PendingOperation.Uninstall => false,
            _ => InstallState == ModInstallState.Installed || InstallState == ModInstallState.UpdateAvailable
        };
        set
        {
            if (value)
            {
                if (InstallState == ModInstallState.NotInstalled || InstallState == ModInstallState.ExternalInstalled)
                    PendingOperation = PendingOperation.Install;
                else if (InstallState == ModInstallState.UpdateAvailable)
                    PendingOperation = PendingOperation.Update;
                else
                    PendingOperation = PendingOperation.None;
            }
            else
            {
                if (InstallState == ModInstallState.Installed ||
                    InstallState == ModInstallState.UpdateAvailable ||
                    InstallState == ModInstallState.ExternalInstalled)
                {
                    PendingOperation = PendingOperation.Uninstall;
                }
                else
                {
                    PendingOperation = PendingOperation.None;
                }
            }
        }
    }

    public PendingOperation PendingOperation
    {
        get => _pendingOperation;
        set
        {
            if (_pendingOperation == value) return;
            _pendingOperation = value;
            OnPropertyChanged();
            OnPropertyChanged(nameof(IsChecked));
            OnPropertyChanged(nameof(StatusText));
            OnPropertyChanged(nameof(StatusBrush));
            OnPropertyChanged(nameof(PrimaryActionLabel));
        }
    }

    public bool IsSelectedInGrid
    {
        get => _isSelectedInGrid;
        set
        {
            if (_isSelectedInGrid == value) return;
            _isSelectedInGrid = value;
            OnPropertyChanged();
        }
    }

    public string StatusText
    {
        get
        {
            if (PendingOperation == PendingOperation.Install) return "Kurulacak";
            if (PendingOperation == PendingOperation.Update) return "Güncellenecek";
            if (PendingOperation == PendingOperation.Uninstall) return "Kaldırılacak";

            return InstallState switch
            {
                ModInstallState.UpdateAvailable => "Güncelleme Var",
                ModInstallState.Installed => HasMissingRequiredDependencies ? "Eksik CKAN Modu" : "Kurulu",
                ModInstallState.ExternalInstalled => "Harici / CKAN Kurulu",
                _ => HasMissingRequiredDependencies ? "Önkoşul Gerekli" : "Kurulu Değil"
            };
        }
    }

    public Brush StatusBrush
    {
        get
        {
            string hex = PendingOperation switch
            {
                PendingOperation.Install => "#3B82F6",
                PendingOperation.Update => "#06B6D4",
                PendingOperation.Uninstall => "#EF4444",
                _ => InstallState switch
                {
                    ModInstallState.UpdateAvailable => "#F59E0B",
                    ModInstallState.Installed => HasMissingRequiredDependencies ? "#EF4444" : "#22C55E",
                    ModInstallState.ExternalInstalled => "#A855F7",
                    _ => HasMissingRequiredDependencies ? "#F97316" : "#64748B"
                }
            };
            return new SolidColorBrush((Color)ColorConverter.ConvertFromString(hex));
        }
    }

    public string PrimaryActionLabel => InstallState switch
    {
        ModInstallState.UpdateAvailable => "Güncellemeye İşaretle",
        ModInstallState.Installed => PendingOperation == PendingOperation.Uninstall ? "Kaldırmayı İptal Et" : "Kaldırmaya İşaretle",
        ModInstallState.ExternalInstalled => "MKAN Sürümüne Geçir",
        _ => PendingOperation == PendingOperation.Install ? "Seçimi Kaldır" : "Kuruluma İşaretle"
    };

    public void ToggleQuickAction()
    {
        if (InstallState == ModInstallState.UpdateAvailable)
        {
            PendingOperation = PendingOperation == PendingOperation.Update
                ? PendingOperation.None
                : PendingOperation.Update;
        }
        else if (InstallState == ModInstallState.Installed)
        {
            PendingOperation = PendingOperation == PendingOperation.Uninstall
                ? PendingOperation.None
                : PendingOperation.Uninstall;
        }
        else
        {
            PendingOperation = PendingOperation == PendingOperation.Install
                ? PendingOperation.None
                : PendingOperation.Install;
        }
    }

    private void OnPropertyChanged([CallerMemberName] string? propName = null) =>
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propName));
}
