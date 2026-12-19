using System.Diagnostics;
using System.IO;
using System.Net.Http;

namespace MKAN.Services;

public sealed class SelfUpdateService
{
    private readonly HttpClient _http;

    public SelfUpdateService(HttpClient http)
    {
        _http = http;
    }

    public async Task DownloadAndRestartAsync(string downloadUrl, CancellationToken ct = default)
    {
        string? currentExe = Process.GetCurrentProcess().MainModule?.FileName;
        if (string.IsNullOrWhiteSpace(currentExe) ||
            !currentExe.EndsWith(".exe", StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidOperationException("Otomatik güncelleme yalnızca derlenmiş .exe üzerinden çalışır.");
        }

        string tempDir = Path.Combine(Path.GetTempPath(), "MKAN", "selfupdate");
        Directory.CreateDirectory(tempDir);
        string downloadedExe = Path.Combine(tempDir, "MKAN.new.exe");

        using HttpRequestMessage req = new(HttpMethod.Get, downloadUrl);
        req.Headers.UserAgent.ParseAdd("MKAN/1.0");
        using HttpResponseMessage resp = await _http.SendAsync(req, ct);
        resp.EnsureSuccessStatusCode();

        await using (Stream src = await resp.Content.ReadAsStreamAsync(ct))
        await using (FileStream dst = File.Create(downloadedExe))
        {
            await src.CopyToAsync(dst, ct);
        }

        string scriptPath = Path.Combine(tempDir, "apply_update.cmd");
        int pid = Environment.ProcessId;
        string script =
            "@echo off\r\n" +
            $"set \"PID={pid}\"\r\n" +
            ":waitloop\r\n" +
            "tasklist /FI \"PID eq %PID%\" 2>NUL | find /I \"%PID%\" >NUL\r\n" +
            "if not errorlevel 1 (\r\n" +
            "  timeout /t 1 /nobreak >NUL\r\n" +
            "  goto waitloop\r\n" +
            ")\r\n" +
            $"copy /Y \"{downloadedExe}\" \"{currentExe}\" >NUL\r\n" +
            $"start \"\" \"{currentExe}\"\r\n" +
            $"del \"{downloadedExe}\" >NUL 2>&1\r\n" +
            $"del \"%~f0\" >NUL 2>&1\r\n";

        await File.WriteAllTextAsync(scriptPath, script, ct);

        Process.Start(new ProcessStartInfo
        {
            FileName = "cmd.exe",
            Arguments = $"/c \"{scriptPath}\"",
            CreateNoWindow = true,
            UseShellExecute = false
        });
    }
}
