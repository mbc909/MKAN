using System.Diagnostics;
using System.IO;
using System.Text;
using System.Windows;
using MKAN.ViewModels;

namespace MKAN.Views;

public partial class DependencyWarningDialog : Window
{
    private readonly string? _ckanExePath;

    public DependencyWarningDialog(List<ModItemViewModel> targets, string? ckanExePath)
    {
        InitializeComponent();
        _ckanExePath = ckanExePath;
        OpenCkanButton.Visibility = !string.IsNullOrWhiteSpace(ckanExePath) && File.Exists(ckanExePath)
            ? Visibility.Visible
            : Visibility.Collapsed;

        StringBuilder sb = new();
        List<string> conflicts = new();

        foreach (ModItemViewModel mod in targets)
        {
            List<string> missing = mod.RequiredDependencies
                .Where(d => !d.IsSatisfied)
                .Select(d =>
                {
                    string display = string.IsNullOrWhiteSpace(d.Dependency.DisplayName)
                        ? d.Dependency.CkanId
                        : d.Dependency.DisplayName;
                    return string.IsNullOrWhiteSpace(d.Dependency.Note)
                        ? $"• {display} (CKAN ID: {d.Dependency.CkanId})"
                        : $"• {display} (CKAN ID: {d.Dependency.CkanId}) — {d.Dependency.Note}";
                })
                .ToList();

            if (missing.Count > 0)
            {
                sb.AppendLine($"[{mod.Name}] için önce CKAN'dan şunları kur:");
                foreach (string line in missing)
                    sb.AppendLine("   " + line);
                sb.AppendLine();
            }

            if (mod.HasConflicts)
            {
                conflicts.Add($"• {mod.Name}: {mod.ConflictsDisplay}");
            }
        }

        if (sb.Length == 0)
            sb.AppendLine("Eksik zorunlu CKAN bağımlılığı bulunmadı.");

        DetailsTextBlock.Text = sb.ToString().TrimEnd();

        if (conflicts.Count > 0)
        {
            ConflictNoteTextBlock.Text = "Çakışma Bilgisi:\n" + string.Join("\n", conflicts);
            ConflictNoteTextBlock.Visibility = Visibility.Visible;
        }
    }

    public bool ProceedAnyway { get; private set; }

    private void OpenCkan_Click(object sender, RoutedEventArgs e)
    {
        if (string.IsNullOrWhiteSpace(_ckanExePath) || !File.Exists(_ckanExePath))
            return;

        try
        {
            Process.Start(new ProcessStartInfo
            {
                FileName = _ckanExePath,
                WorkingDirectory = Path.GetDirectoryName(_ckanExePath)!,
                UseShellExecute = true
            });
        }
        catch (Exception ex)
        {
            MessageBox.Show("CKAN başlatılamadı: " + ex.Message, "MKAN", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    private void ContinueAnyway_Click(object sender, RoutedEventArgs e)
    {
        ProceedAnyway = true;
        DialogResult = true;
    }

    private void Cancel_Click(object sender, RoutedEventArgs e)
    {
        ProceedAnyway = false;
        DialogResult = false;
    }
}
