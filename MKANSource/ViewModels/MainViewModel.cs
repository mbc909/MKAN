using System.Collections.ObjectModel;
using System.ComponentModel;
using System.IO;
using System.Net.Http;
using System.Reflection;
using System.Runtime.CompilerServices;
using MKAN.Models;
using MKAN.Services;

namespace MKAN.ViewModels;

public enum ModFilterMode
{
    All,
    Installed,
    Updates,
    NotInstalled
}

public sealed class MainViewModel : INotifyPropertyChanged
{
    private readonly HttpClient _http;
    private readonly CatalogService _catalogService;
    private readonly ModInstallerService _installerService;
    private readonly SelfUpdateService _selfUpdateService;

    private MkanSettings _settings;
    private string _catalogBaseLocation = string.Empty;
    private string _kspPath = string.Empty;
    private string _kspVersion = "—";
    private string? _ckanExePath;
    private string _searchText = string.Empty;
    private ModFilterMode _filterMode = ModFilterMode.All;
    private ModItemViewModel? _selectedMod;
    private bool _isBusy;
    private double _progressPercent;
    private string _statusMessage = "Hazır.";
    private string _catalogTitle = "MKAN Mod Deposu";
    private bool _hasModUpdates;
    private string _modUpdateBannerText = string.Empty;
    private bool _hasAppUpdate;
    private string _appUpdateBannerText = string.Empty;
    private string? _appUpdateDownloadUrl;

    public MainViewModel()
    {
        _http = new HttpClient { Timeout = TimeSpan.FromMinutes(10) };
        _catalogService = new CatalogService(_http);
        _installerService = new ModInstallerService(_http);
        _selfUpdateService = new SelfUpdateService(_http);
        _settings = SettingsService.Load();

        string? detected = KspLocator.AutoDetectKspPath(_settings.KspPath);
        if (!string.IsNullOrWhiteSpace(detected))
        {
            _kspPath = detected;
            _settings.KspPath = detected;
            SettingsService.Save(_settings);
        }
    }

    public event PropertyChangedEventHandler? PropertyChanged;

    public ObservableCollection<ModItemViewModel> AllMods { get; } = new();
    public ObservableCollection<ModItemViewModel> FilteredMods { get; } = new();

    public string AppVersion =>
        Assembly.GetExecutingAssembly().GetName().Version?.ToString(3) ?? "1.0.0";

    public MkanSettings Settings => _settings;

    public string KspPath
    {
        get => _kspPath;
        set
        {
            if (_kspPath == value) return;
            _kspPath = value;
            _settings.KspPath = value;
            SettingsService.Save(_settings);
            OnPropertyChanged();
            OnPropertyChanged(nameof(HasValidKspPath));
            OnPropertyChanged(nameof(KspPathDisplay));
        }
    }

    public bool HasValidKspPath => KspLocator.IsValidKspDirectory(_kspPath);
    public string KspPathDisplay => string.IsNullOrWhiteSpace(_kspPath) ? "KSP klasörü seçilmedi" : _kspPath;

    public string KspVersion
    {
        get => _kspVersion;
        private set
        {
            if (_kspVersion == value) return;
            _kspVersion = value;
            OnPropertyChanged();
        }
    }

    public string? CkanExePath
    {
        get => _ckanExePath;
        private set
        {
            if (_ckanExePath == value) return;
            _ckanExePath = value;
            OnPropertyChanged();
            OnPropertyChanged(nameof(HasCkanExe));
        }
    }

    public bool HasCkanExe => !string.IsNullOrWhiteSpace(_ckanExePath) && File.Exists(_ckanExePath);

    public string CatalogTitle
    {
        get => _catalogTitle;
        private set
        {
            if (_catalogTitle == value) return;
            _catalogTitle = value;
            OnPropertyChanged();
        }
    }

    public string SearchText
    {
        get => _searchText;
        set
        {
            if (_searchText == value) return;
            _searchText = value;
            OnPropertyChanged();
            ApplyFilters();
        }
    }

    public ModFilterMode FilterMode
    {
        get => _filterMode;
        set
        {
            if (_filterMode == value) return;
            _filterMode = value;
            OnPropertyChanged();
            ApplyFilters();
        }
    }

    public ModItemViewModel? SelectedMod
    {
        get => _selectedMod;
        set
        {
            if (_selectedMod == value) return;
            _selectedMod = value;
            OnPropertyChanged();
            OnPropertyChanged(nameof(HasSelectedMod));
        }
    }

    public bool HasSelectedMod => _selectedMod is not null;

    public bool IsBusy
    {
        get => _isBusy;
        private set
        {
            if (_isBusy == value) return;
            _isBusy = value;
            OnPropertyChanged();
            OnPropertyChanged(nameof(CanApplyChanges));
        }
    }

    public double ProgressPercent
    {
        get => _progressPercent;
        private set
        {
            if (Math.Abs(_progressPercent - value) < 0.01) return;
            _progressPercent = value;
            OnPropertyChanged();
        }
    }

    public string StatusMessage
    {
        get => _statusMessage;
        private set
        {
            if (_statusMessage == value) return;
            _statusMessage = value;
            OnPropertyChanged();
        }
    }

    public bool HasModUpdates
    {
        get => _hasModUpdates;
        private set
        {
            if (_hasModUpdates == value) return;
            _hasModUpdates = value;
            OnPropertyChanged();
        }
    }

    public string ModUpdateBannerText
    {
        get => _modUpdateBannerText;
        private set
        {
            if (_modUpdateBannerText == value) return;
            _modUpdateBannerText = value;
            OnPropertyChanged();
        }
    }

    public bool HasAppUpdate
    {
        get => _hasAppUpdate;
        private set
        {
            if (_hasAppUpdate == value) return;
            _hasAppUpdate = value;
            OnPropertyChanged();
        }
    }

    public string AppUpdateBannerText
    {
        get => _appUpdateBannerText;
        private set
        {
            if (_appUpdateBannerText == value) return;
            _appUpdateBannerText = value;
            OnPropertyChanged();
        }
    }

    public int PendingCount => AllMods.Count(m => m.PendingOperation != PendingOperation.None);
    public bool CanApplyChanges => !IsBusy && HasValidKspPath && PendingCount > 0;
    public string ApplyButtonText => PendingCount > 0 ? $"Değişiklikleri Uygula ({PendingCount})" : "Değişiklikleri Uygula";

    public async Task RefreshAsync()
    {
        if (IsBusy) return;
        IsBusy = true;
        ProgressPercent = 15;
        StatusMessage = "Katalog ve KSP ortamı taranıyor...";

        try
        {
            if (HasValidKspPath)
            {
                KspVersion = KspLocator.ReadKspVersion(_kspPath);
                CkanExePath = KspLocator.FindCkanExecutable(_kspPath);
            }
            else
            {
                KspVersion = "—";
                CkanExePath = KspLocator.FindCkanExecutable(null);
            }

            (CatalogRoot catalog, string baseLocation) = await _catalogService.FetchCatalogAsync(_settings.CatalogUrl);
            _catalogBaseLocation = baseLocation;
            CatalogTitle = string.IsNullOrWhiteSpace(catalog.Name) ? "MKAN Mod Deposu" : catalog.Name;

            CheckAppSelfUpdate(catalog);

            InstalledManifest manifest = HasValidKspPath
                ? ModInstallerService.LoadManifest(_kspPath)
                : new InstalledManifest();

            CkanEnvironmentSnapshot env = HasValidKspPath
                ? CkanInspector.Scan(_kspPath)
                : new CkanEnvironmentSnapshot();

            foreach (ModItemViewModel old in AllMods)
                old.PropertyChanged -= OnModItemPropertyChanged;

            AllMods.Clear();

            foreach (ModPackage pkg in catalog.Mods)
            {
                ModInstallState state = ModInstallState.NotInstalled;
                string? installedVersion = null;

                if (manifest.Mods.TryGetValue(pkg.Id, out InstalledModRecord? rec))
                {
                    installedVersion = rec.Version;
                    state = CatalogService.CompareVersions(pkg.Version, rec.Version) > 0
                        ? ModInstallState.UpdateAvailable
                        : ModInstallState.Installed;
                }
                else if (HasValidKspPath && IsTargetFolderPresent(pkg, env))
                {
                    installedVersion = "Harici";
                    state = ModInstallState.ExternalInstalled;
                }

                List<DependencyCheckResult> required = pkg.RequiredCkanMods
                    .Select(d => HasValidKspPath
                        ? CkanInspector.CheckDependency(d, env, _kspPath)
                        : new DependencyCheckResult { Dependency = d, IsSatisfied = false, Source = "KSP Seçilmedi" })
                    .ToList();

                List<DependencyCheckResult> recommended = pkg.RecommendedCkanMods
                    .Select(d => HasValidKspPath
                        ? CkanInspector.CheckDependency(d, env, _kspPath)
                        : new DependencyCheckResult { Dependency = d, IsSatisfied = false, Source = "KSP Seçilmedi" })
                    .ToList();

                List<string> conflicts = pkg.ConflictsWithCkan
                    .Where(c => env.InstalledCkanIds.Contains(c))
                    .ToList();

                ModItemViewModel vm = new(pkg, state, installedVersion, required, recommended, conflicts);
                vm.PropertyChanged += OnModItemPropertyChanged;
                AllMods.Add(vm);
            }

            UpdateModUpdateBanner();
            ApplyFilters();

            if (SelectedMod is null || !FilteredMods.Contains(SelectedMod))
                SelectedMod = FilteredMods.FirstOrDefault();

            NotifyPendingStateChanged();
            ProgressPercent = 100;
            StatusMessage = $"{AllMods.Count} mod listelendi. ({DateTime.Now:HH:mm:ss})";
        }
        catch (Exception ex)
        {
            ProgressPercent = 0;
            StatusMessage = "Katalog yüklenemedi: " + ex.Message;
        }
        finally
        {
            IsBusy = false;
        }
    }

    public void SelectFriendPack()
    {
        foreach (ModItemViewModel mod in AllMods)
        {
            if (!mod.Package.IsDefaultPack) continue;

            if (mod.InstallState == ModInstallState.NotInstalled ||
                mod.InstallState == ModInstallState.ExternalInstalled)
            {
                mod.PendingOperation = PendingOperation.Install;
            }
            else if (mod.InstallState == ModInstallState.UpdateAvailable)
            {
                mod.PendingOperation = PendingOperation.Update;
            }
        }
    }

    public void QueueAllUpdates()
    {
        foreach (ModItemViewModel mod in AllMods)
        {
            if (mod.InstallState == ModInstallState.UpdateAvailable)
            {
                mod.PendingOperation = PendingOperation.Update;
            }
        }
    }

    public async Task ApplyPendingChangesAsync(Func<List<ModItemViewModel>, bool> confirmDependenciesAndConflicts)
    {
        if (!HasValidKspPath || IsBusy) return;

        List<ModItemViewModel> pending = AllMods
            .Where(m => m.PendingOperation != PendingOperation.None)
            .ToList();

        if (pending.Count == 0) return;

        List<ModItemViewModel> installsOrUpdates = pending
            .Where(m => m.PendingOperation == PendingOperation.Install ||
                        m.PendingOperation == PendingOperation.Update)
            .ToList();

        bool needsDialog = installsOrUpdates.Any(m => m.HasMissingRequiredDependencies || m.HasConflicts);
        if (needsDialog && !confirmDependenciesAndConflicts(installsOrUpdates))
        {
            StatusMessage = "Kurulum iptal edildi. Önce eksik CKAN modlarını kurabilirsin.";
            return;
        }

        IsBusy = true;
        ProgressPercent = 0;

        try
        {
            for (int i = 0; i < pending.Count; i++)
            {
                ModItemViewModel item = pending[i];
                double basePct = 100.0 * i / pending.Count;
                double slice = 100.0 / pending.Count;

                if (item.PendingOperation == PendingOperation.Uninstall)
                {
                    StatusMessage = $"{item.Name} kaldırılıyor...";
                    ProgressPercent = basePct + slice * 0.5;
                    await Task.Run(() => _installerService.Uninstall(item.Package, _kspPath));
                    ProgressPercent = basePct + slice;
                }
                else
                {
                    Progress<InstallProgress> progress = new(p =>
                    {
                        StatusMessage = p.Message;
                        ProgressPercent = basePct + (slice * p.Percentage / 100.0);
                    });

                    await _installerService.InstallOrUpdateAsync(
                        item.Package,
                        _catalogBaseLocation,
                        _kspPath,
                        progress);
                }
            }

            StatusMessage = "Tüm değişiklikler başarıyla uygulandı!";
        }
        catch (Exception ex)
        {
            StatusMessage = "İşlem hatası: " + ex.Message;
        }
        finally
        {
            IsBusy = false;
        }

        await RefreshAsync();
    }

    public async Task PerformSelfUpdateAsync()
    {
        if (string.IsNullOrWhiteSpace(_appUpdateDownloadUrl) || IsBusy) return;

        IsBusy = true;
        ProgressPercent = 30;
        StatusMessage = "MKAN güncellemesi indiriliyor...";

        try
        {
            await _selfUpdateService.DownloadAndRestartAsync(_appUpdateDownloadUrl);
            ProgressPercent = 100;
            StatusMessage = "MKAN yeniden başlatılıyor...";
            System.Windows.Application.Current.Shutdown();
        }
        catch (Exception ex)
        {
            StatusMessage = "MKAN kendi güncellemesi başarısız: " + ex.Message;
            IsBusy = false;
        }
    }

    public void UpdateSettings(string catalogUrl, string kspPath, bool checkUpdatesOnStartup)
    {
        _settings.CatalogUrl = catalogUrl.Trim();
        _settings.CheckUpdatesOnStartup = checkUpdatesOnStartup;
        KspPath = kspPath.Trim();
        SettingsService.Save(_settings);
    }

    private void ApplyFilters()
    {
        FilteredMods.Clear();
        string query = _searchText.Trim();

        IEnumerable<ModItemViewModel> items = AllMods.Where(m =>
        {
            bool matchesFilter = _filterMode switch
            {
                ModFilterMode.Installed => m.InstallState == ModInstallState.Installed ||
                                           m.InstallState == ModInstallState.UpdateAvailable ||
                                           m.InstallState == ModInstallState.ExternalInstalled,
                ModFilterMode.Updates => m.InstallState == ModInstallState.UpdateAvailable,
                ModFilterMode.NotInstalled => m.InstallState == ModInstallState.NotInstalled,
                _ => true
            };

            if (!matchesFilter) return false;

            if (string.IsNullOrEmpty(query)) return true;

            return m.Name.Contains(query, StringComparison.OrdinalIgnoreCase) ||
                   m.Summary.Contains(query, StringComparison.OrdinalIgnoreCase) ||
                   m.Category.Contains(query, StringComparison.OrdinalIgnoreCase);
        });

        foreach (ModItemViewModel item in items)
            FilteredMods.Add(item);
    }

    private void UpdateModUpdateBanner()
    {
        List<ModItemViewModel> updates = AllMods
            .Where(m => m.InstallState == ModInstallState.UpdateAvailable)
            .ToList();

        HasModUpdates = updates.Count > 0;
        if (HasModUpdates)
        {
            string summary = string.Join(", ", updates.Select(u => $"{u.Name} ({u.InstalledVersion} -> {u.LatestVersion})"));
            ModUpdateBannerText = $"{updates.Count} mod için güncelleme var: {summary}";
        }
        else
        {
            ModUpdateBannerText = string.Empty;
        }
    }

    private void CheckAppSelfUpdate(CatalogRoot catalog)
    {
        if (!string.IsNullOrWhiteSpace(catalog.AppVersion) &&
            !string.IsNullOrWhiteSpace(catalog.AppDownloadUrl) &&
            CatalogService.CompareVersions(catalog.AppVersion, AppVersion) > 0)
        {
            HasAppUpdate = true;
            _appUpdateDownloadUrl = catalog.AppDownloadUrl;
            AppUpdateBannerText = $"MKAN için yeni sürüm mevcut: v{AppVersion} -> v{catalog.AppVersion}";
        }
        else
        {
            HasAppUpdate = false;
            _appUpdateDownloadUrl = null;
            AppUpdateBannerText = string.Empty;
        }
    }

    private static bool IsTargetFolderPresent(ModPackage pkg, CkanEnvironmentSnapshot env)
    {
        foreach (string folder in pkg.TargetFolders)
        {
            string topName = folder.Replace('\\', '/')
                .Replace("GameData/", "", StringComparison.OrdinalIgnoreCase)
                .Trim('/');

            if (!string.IsNullOrWhiteSpace(topName) && env.GameDataFolders.Contains(topName))
                return true;
        }
        return false;
    }

    private void OnModItemPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(ModItemViewModel.PendingOperation))
            NotifyPendingStateChanged();
    }

    private void NotifyPendingStateChanged()
    {
        OnPropertyChanged(nameof(PendingCount));
        OnPropertyChanged(nameof(CanApplyChanges));
        OnPropertyChanged(nameof(ApplyButtonText));
    }

    private void OnPropertyChanged([CallerMemberName] string? propName = null) =>
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propName));
}
