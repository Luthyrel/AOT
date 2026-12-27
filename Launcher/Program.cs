using System.Diagnostics;
using System.IO.Compression;
using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text.Json;

namespace ShiganshinaLauncher;

internal static class Program
{
    [STAThread]
    private static void Main()
    {
        ApplicationConfiguration.Initialize();
        Application.Run(new LauncherForm());
    }
}

internal sealed class LauncherForm : Form
{
    private const string ReleasesApi = "https://api.github.com/repos/Luthyrel/AOT/releases?per_page=100";
    private const string GameAssetName = "Game-Windows.zip";
    private const string InstallInfoName = ".shiganshina-install.json";
    private static readonly HttpClient Http = CreateHttpClient();

    private readonly TextBox pathBox = new();
    private readonly Label status = new();
    private readonly Label version = new();
    private readonly Label notesTitle = new();
    private readonly TextBox notesBox = new();
    private readonly ProgressBar progress = new();
    private readonly Button installButton = new();
    private readonly Button playButton = new();
    private readonly Button browseButton = new();
    private GameRelease? latest;
    private bool busy;

    private string InstallPath => Path.GetFullPath(pathBox.Text.Trim());

    public LauncherForm()
    {
        Text = "Attack on Titan: Shiganshina";
        StartPosition = FormStartPosition.CenterScreen;
        Size = new Size(800, 690);
        MinimumSize = new Size(800, 690);
        FormBorderStyle = FormBorderStyle.FixedSingle;
        MaximizeBox = false;
        BackColor = Color.FromArgb(17, 20, 27);
        ForeColor = Color.White;
        Font = new Font("Segoe UI", 10F);

        var title = new Label { Text = "ATTACK ON TITAN", AutoSize = true, Location = new Point(34, 28), Font = new Font("Segoe UI", 25F, FontStyle.Bold) };
        var subtitle = new Label { Text = "SHIGANSHINA", AutoSize = true, Location = new Point(39, 76), ForeColor = Color.FromArgb(106, 194, 181), Font = new Font("Segoe UI", 12F, FontStyle.Bold) };

        version.Text = "Sürüm kontrol ediliyor...";
        version.AutoSize = true;
        version.Location = new Point(40, 135);
        version.ForeColor = Color.Gainsboro;

        var pathLabel = new Label { Text = "Oyun klasörü", AutoSize = true, Location = new Point(40, 205), ForeColor = Color.Gainsboro };
        pathBox.Location = new Point(40, 232);
        pathBox.Size = new Size(610, 32);
        pathBox.Text = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Programs", "Attack on Titan Shiganshina");
        pathBox.BackColor = Color.FromArgb(31, 36, 45);
        pathBox.ForeColor = Color.White;
        pathBox.BorderStyle = BorderStyle.FixedSingle;

        browseButton.Text = "Gözat";
        browseButton.Location = new Point(665, 230);
        browseButton.Size = new Size(95, 34);
        StyleButton(browseButton, Color.FromArgb(54, 63, 76));
        browseButton.Click += (_, _) => BrowseFolder();

        status.Location = new Point(40, 295);
        status.Size = new Size(720, 48);
        status.ForeColor = Color.Gainsboro;
        status.Text = "GitHub sürüm kontrolü bekleniyor.";

        notesTitle.Text = "SÜRÜM NOTLARI";
        notesTitle.AutoSize = true;
        notesTitle.Location = new Point(40, 350);
        notesTitle.ForeColor = Color.FromArgb(106, 194, 181);
        notesTitle.Font = new Font("Segoe UI Semibold", 10F, FontStyle.Bold);

        notesBox.Location = new Point(40, 378);
        notesBox.Size = new Size(720, 145);
        notesBox.Multiline = true;
        notesBox.ReadOnly = true;
        notesBox.ScrollBars = ScrollBars.Vertical;
        notesBox.WordWrap = true;
        notesBox.BackColor = Color.FromArgb(25, 29, 37);
        notesBox.ForeColor = Color.Gainsboro;
        notesBox.BorderStyle = BorderStyle.FixedSingle;
        notesBox.Font = new Font("Segoe UI", 9.5F);
        notesBox.Text = "Sürüm notları yükleniyor...";

        progress.Location = new Point(40, 540);
        progress.Size = new Size(720, 14);
        progress.Visible = false;

        installButton.Text = "KONTROL EDİLİYOR";
        installButton.Location = new Point(40, 575);
        installButton.Size = new Size(220, 48);
        StyleButton(installButton, Color.FromArgb(42, 137, 126));
        installButton.Click += async (_, _) => await InstallOrUpdateAsync();

        playButton.Text = "OYNA";
        playButton.Location = new Point(278, 575);
        playButton.Size = new Size(160, 48);
        StyleButton(playButton, Color.FromArgb(57, 67, 82));
        playButton.Click += (_, _) => LaunchGame();

        Controls.AddRange([title, subtitle, version, pathLabel, pathBox, browseButton, status, notesTitle, notesBox, progress, installButton, playButton]);
        Shown += async (_, _) =>
        {
            if (await CheckForLauncherUpdateAsync()) return;
            await CheckForUpdatesAsync();
        };
        RefreshButtons();
    }

    private static HttpClient CreateHttpClient()
    {
        var client = new HttpClient { Timeout = TimeSpan.FromMinutes(30) };
        client.DefaultRequestHeaders.UserAgent.Add(new ProductInfoHeaderValue("ShiganshinaLauncher", "1.0"));
        client.DefaultRequestHeaders.Accept.Add(new MediaTypeWithQualityHeaderValue("application/vnd.github+json"));
        return client;
    }

    private static void StyleButton(Button button, Color color)
    {
        button.FlatStyle = FlatStyle.Flat;
        button.FlatAppearance.BorderSize = 0;
        button.BackColor = color;
        button.ForeColor = Color.White;
        button.Font = new Font("Segoe UI Semibold", 10F, FontStyle.Bold);
        button.Cursor = Cursors.Hand;
    }

    private void BrowseFolder()
    {
        using var dialog = new FolderBrowserDialog
        {
            Description = "Oyunun kurulacağı ana klasörü seç",
            UseDescriptionForTitle = true,
            SelectedPath = Directory.Exists(pathBox.Text) ? pathBox.Text : Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData)
        };
        if (dialog.ShowDialog(this) == DialogResult.OK)
        {
            pathBox.Text = Path.Combine(dialog.SelectedPath, "Attack on Titan Shiganshina");
            RefreshButtons();
        }
    }

    private async Task<bool> CheckForLauncherUpdateAsync()
    {
        try
        {
            SetBusy(true, "Launcher güncellemesi kontrol ediliyor...");
            using var response = await Http.GetAsync(ReleasesApi);
            response.EnsureSuccessStatusCode();
            await using var stream = await response.Content.ReadAsStreamAsync();
            using var json = await JsonDocument.ParseAsync(stream);

            JsonElement? launcherAsset = null;
            foreach (var release in json.RootElement.EnumerateArray())
            {
                if (release.GetProperty("draft").GetBoolean()) continue;
                var tag = release.GetProperty("tag_name").GetString() ?? "";
                if (!tag.StartsWith("launcher-v", StringComparison.OrdinalIgnoreCase)) continue;

                foreach (var asset in release.GetProperty("assets").EnumerateArray())
                {
                    if (string.Equals(asset.GetProperty("name").GetString(), "ShiganshinaLauncher.exe", StringComparison.OrdinalIgnoreCase))
                    {
                        launcherAsset = asset.Clone();
                        break;
                    }
                }
                if (launcherAsset.HasValue) break;
            }

            if (!launcherAsset.HasValue ||
                !launcherAsset.Value.TryGetProperty("digest", out var digestElement))
                return false;

            var expectedHash = (digestElement.GetString() ?? "").Replace("sha256:", "", StringComparison.OrdinalIgnoreCase).Trim();
            if (expectedHash.Length != 64) return false;

            var currentExe = Application.ExecutablePath;
            await using var currentStream = File.OpenRead(currentExe);
            var currentHash = Convert.ToHexString(await SHA256.HashDataAsync(currentStream));
            if (string.Equals(currentHash, expectedHash, StringComparison.OrdinalIgnoreCase))
                return false;

            var answer = MessageBox.Show(this,
                "Launcher için yeni bir güncelleme bulundu.\n\nGüncelleme şimdi indirilecek ve launcher yeniden başlatılacak. Oyun dosyaların etkilenmeyecek.",
                "Launcher güncellemesi", MessageBoxButtons.YesNo, MessageBoxIcon.Information);
            if (answer != DialogResult.Yes) return false;

            var stagedExe = currentExe + ".update";
            var backupExe = currentExe + ".previous";
            var scriptPath = Path.Combine(Path.GetTempPath(), "ShiganshinaLauncherUpdate-" + Guid.NewGuid().ToString("N") + ".ps1");

            try
            {
                SetBusy(true, "Launcher güncellemesi indiriliyor...");
                progress.Visible = true;
                progress.Value = 0;
                await DownloadAsync(launcherAsset.Value.GetProperty("browser_download_url").GetString() ?? "", stagedExe);

                await using var stagedStream = File.OpenRead(stagedExe);
                var stagedHash = Convert.ToHexString(await SHA256.HashDataAsync(stagedStream));
                if (!string.Equals(stagedHash, expectedHash, StringComparison.OrdinalIgnoreCase))
                    throw new InvalidDataException("İndirilen launcher dosyasının doğrulaması başarısız oldu.");

                var script = $@"
$ErrorActionPreference = 'Stop'
$launcherPid = {Environment.ProcessId}
$target = '{EscapePowerShellLiteral(currentExe)}'
$staged = '{EscapePowerShellLiteral(stagedExe)}'
$backup = '{EscapePowerShellLiteral(backupExe)}'
try {{
    Wait-Process -Id $launcherPid -ErrorAction SilentlyContinue
    if (Test-Path -LiteralPath $target) {{ Copy-Item -LiteralPath $target -Destination $backup -Force }}
    Move-Item -LiteralPath $staged -Destination $target -Force
    Start-Process -FilePath $target
    if (Test-Path -LiteralPath $backup) {{ Remove-Item -LiteralPath $backup -Force }}
}} catch {{
    if (Test-Path -LiteralPath $backup) {{
        if (Test-Path -LiteralPath $target) {{ Remove-Item -LiteralPath $target -Force }}
        Move-Item -LiteralPath $backup -Destination $target -Force
    }}
}}
Remove-Item -LiteralPath $MyInvocation.MyCommand.Path -Force
";
                await File.WriteAllTextAsync(scriptPath, script);
                var updater = new ProcessStartInfo
                {
                    FileName = "powershell.exe",
                    Arguments = "-NoProfile -ExecutionPolicy Bypass -WindowStyle Hidden -File \"" + scriptPath + "\"",
                    UseShellExecute = false,
                    CreateNoWindow = true
                };
                var updaterProcess = Process.Start(updater);
                if (updaterProcess is null)
                    throw new InvalidOperationException("Güncelleme işlemi başlatılamadı.");
                updaterProcess.Dispose();
                SetStatus("Launcher güncelleniyor, yeniden başlatılacak...");
                Close();
                return true;
            }
            catch
            {
                if (File.Exists(stagedExe)) File.Delete(stagedExe);
                if (File.Exists(scriptPath)) File.Delete(scriptPath);
                throw;
            }
        }
        catch (Exception ex)
        {
            SetStatus("Launcher güncellemesi kontrol edilemedi: " + ex.Message);
            return false;
        }
        finally
        {
            progress.Visible = false;
            SetBusy(false);
        }
    }

    private static string EscapePowerShellLiteral(string value) => value.Replace("'", "''");

    private async Task CheckForUpdatesAsync()
    {
        SetBusy(true, "GitHub üzerinden oyun sürümü kontrol ediliyor...");
        try
        {
            using var response = await Http.GetAsync(ReleasesApi);
            response.EnsureSuccessStatusCode();
            await using var stream = await response.Content.ReadAsStreamAsync();
            using var json = await JsonDocument.ParseAsync(stream);

            latest = json.RootElement.EnumerateArray()
                .Where(item => !item.GetProperty("draft").GetBoolean())
                .Where(item => (item.GetProperty("tag_name").GetString() ?? "").StartsWith("game-v", StringComparison.OrdinalIgnoreCase))
                .Select(ParseRelease)
                .FirstOrDefault(item => item is not null);

            if (latest is null)
            {
                version.Text = "Henüz oyun sürümü yayınlanmadı.";
                notesBox.Text = "Bu sürüm için sürüm notu bulunmuyor.";
                SetStatus("Oyun sürümü yayınlandığında burada görünecek.");
            }
            else
            {
                version.Text = "En son oyun sürümü: " + latest.Tag;
                notesBox.Text = string.IsNullOrWhiteSpace(latest.Notes) ? "Bu sürüm için sürüm notu bulunmuyor." : latest.Notes.Replace("\r\n", Environment.NewLine).Replace("\n", Environment.NewLine);
                SetStatus("Sürüm kontrolü tamamlandı.");
            }
        }
        catch (Exception ex)
        {
            version.Text = "Sürüm bilgisi alınamadı.";
            notesBox.Text = "Sürüm notları şu anda alınamıyor.";
            SetStatus("GitHub'a bağlanılamadı. İnternet bağlantını kontrol edip tekrar dene. " + ex.Message);
        }
        finally
        {
            SetBusy(false);
            RefreshButtons();
        }
    }

    private static GameRelease? ParseRelease(JsonElement release)
    {
        foreach (var asset in release.GetProperty("assets").EnumerateArray())
        {
            if (string.Equals(asset.GetProperty("name").GetString(), GameAssetName, StringComparison.OrdinalIgnoreCase))
                return new GameRelease(
                    release.GetProperty("tag_name").GetString() ?? "",
                    asset.GetProperty("browser_download_url").GetString() ?? "",
                    release.TryGetProperty("body", out var body) ? body.GetString() ?? "" : "");
        }
        return null;
    }

    private async Task InstallOrUpdateAsync()
    {
        if (busy || latest is null) return;

        try
        {
            if (IsGameRunning())
            {
                MessageBox.Show(this, "Güncellemeden önce oyunu tamamen kapatmalısın.", "Oyun açık",
                    MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }

            var parent = Path.GetDirectoryName(InstallPath) ?? throw new InvalidOperationException("Kurulum klasörü geçersiz.");
            Directory.CreateDirectory(parent);
            var staging = Path.Combine(parent, ".shiganshina-staging-" + Guid.NewGuid().ToString("N"));
            var backup = Path.Combine(parent, ".shiganshina-backup-" + Guid.NewGuid().ToString("N"));
            var zipPath = Path.Combine(Path.GetTempPath(), "shiganshina-" + Guid.NewGuid().ToString("N") + ".zip");

            SetBusy(true, "Oyun paketi indiriliyor...");
            progress.Visible = true;
            progress.Value = 0;

            try
            {
                await DownloadAsync(latest.DownloadUrl, zipPath);
                SetStatus("Dosyalar hazırlanıyor...");
                ExtractSafely(zipPath, staging);

                var exe = FindGameExe(staging) ?? throw new InvalidDataException("Pakette oyun .exe dosyası bulunamadı.");
                var relativeExe = Path.GetRelativePath(staging, exe);

                if (Directory.Exists(InstallPath))
                {
                    var oldData = Path.Combine(InstallPath, "UserData");
                    if (Directory.Exists(oldData)) CopyDirectory(oldData, Path.Combine(staging, "UserData"));
                    Directory.Move(InstallPath, backup);
                }

                try
                {
                    Directory.Move(staging, InstallPath);
                    var installInfo = new InstalledGame(latest.Tag, relativeExe);
                    await File.WriteAllTextAsync(Path.Combine(InstallPath, InstallInfoName),
                        JsonSerializer.Serialize(installInfo, new JsonSerializerOptions { WriteIndented = true }));
                    if (Directory.Exists(backup)) Directory.Delete(backup, true);
                }
                catch
                {
                    if (!Directory.Exists(InstallPath) && Directory.Exists(backup))
                        Directory.Move(backup, InstallPath);
                    throw;
                }

                SetStatus("Kurulum tamamlandı. Oynamaya hazırsın!");
                MessageBox.Show(this, "Attack on Titan: Shiganshina başarıyla kuruldu/güncellendi.",
                    "Tamamlandı", MessageBoxButtons.OK, MessageBoxIcon.Information);
            }
            finally
            {
                if (File.Exists(zipPath)) File.Delete(zipPath);
                if (Directory.Exists(staging)) Directory.Delete(staging, true);
            }
        }
        catch (Exception ex)
        {
            SetStatus("İşlem tamamlanamadı: " + ex.Message);
            MessageBox.Show(this, ex.Message, "Kurulum hatası", MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
        finally
        {
            progress.Visible = false;
            SetBusy(false);
            RefreshButtons();
        }
    }

    private async Task DownloadAsync(string url, string destination)
    {
        using var response = await Http.GetAsync(url, HttpCompletionOption.ResponseHeadersRead);
        response.EnsureSuccessStatusCode();
        var total = response.Content.Headers.ContentLength ?? 0;
        await using var input = await response.Content.ReadAsStreamAsync();
        await using var output = new FileStream(destination, FileMode.Create, FileAccess.Write, FileShare.None, 131072, true);
        var buffer = new byte[131072];
        long received = 0;
        int count;
        while ((count = await input.ReadAsync(buffer)) > 0)
        {
            await output.WriteAsync(buffer.AsMemory(0, count));
            received += count;
            if (total > 0)
            {
                var percent = (int)Math.Clamp(received * 100 / total, 0, 100);
                progress.Value = percent;
                SetStatus($"İndiriliyor... {percent}% ({FormatBytes(received)} / {FormatBytes(total)})");
            }
            else SetStatus("İndiriliyor... " + FormatBytes(received));
        }
    }

    private static void ExtractSafely(string zipPath, string destination)
    {
        Directory.CreateDirectory(destination);
        var root = Path.GetFullPath(destination) + Path.DirectorySeparatorChar;
        using var archive = ZipFile.OpenRead(zipPath);
        foreach (var entry in archive.Entries)
        {
            if (string.IsNullOrEmpty(entry.FullName)) continue;
            var target = Path.GetFullPath(Path.Combine(destination, entry.FullName));
            if (!target.StartsWith(root, StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException("Güncelleme paketi güvenli olmayan bir dosya yolu içeriyor.");
            if (entry.FullName.EndsWith("/", StringComparison.Ordinal) || entry.FullName.EndsWith("\\", StringComparison.Ordinal))
            {
                Directory.CreateDirectory(target);
                continue;
            }
            Directory.CreateDirectory(Path.GetDirectoryName(target)!);
            entry.ExtractToFile(target, true);
        }
    }

    private static string? FindGameExe(string root)
    {
        return Directory.GetFiles(root, "*.exe", SearchOption.AllDirectories)
            .Where(path => !Path.GetFileName(path).StartsWith("UnityCrashHandler", StringComparison.OrdinalIgnoreCase))
            .OrderByDescending(path =>
                Path.GetFileName(path).Contains("Shiganshina", StringComparison.OrdinalIgnoreCase) ||
                Path.GetFileName(path).Contains("Attack", StringComparison.OrdinalIgnoreCase))
            .FirstOrDefault();
    }

    private bool IsGameRunning()
    {
        var installed = ReadInstalled();
        if (installed is null) return false;
        var exePath = Path.Combine(InstallPath, installed.ExecutableRelativePath);
        return Process.GetProcessesByName(Path.GetFileNameWithoutExtension(exePath)).Length > 0;
    }

    private void LaunchGame()
    {
        var installed = ReadInstalled();
        if (installed is null) return;
        var exe = Path.GetFullPath(Path.Combine(InstallPath, installed.ExecutableRelativePath));
        if (!File.Exists(exe))
        {
            SetStatus("Oyun dosyası bulunamadı. Yeniden yüklemeyi dene.");
            RefreshButtons();
            return;
        }
        try
        {
            Process.Start(new ProcessStartInfo { FileName = exe, WorkingDirectory = Path.GetDirectoryName(exe)!, UseShellExecute = true });
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, ex.Message, "Oyun başlatılamadı", MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
    }

    private InstalledGame? ReadInstalled()
    {
        try
        {
            var file = Path.Combine(InstallPath, InstallInfoName);
            return File.Exists(file) ? JsonSerializer.Deserialize<InstalledGame>(File.ReadAllText(file)) : null;
        }
        catch { return null; }
    }

    private void RefreshButtons()
    {
        var installed = ReadInstalled();
        var valid = installed is not null && File.Exists(Path.Combine(InstallPath, installed.ExecutableRelativePath));
        playButton.Enabled = valid && !busy;
        if (busy) return;

        var needsUpdate = latest is not null &&
            (!valid || !string.Equals(installed!.Version, latest.Tag, StringComparison.OrdinalIgnoreCase));
        installButton.Text = !valid ? "OYUNU YÜKLE" : needsUpdate ? "GÜNCELLE" : "GÜNCEL";
        installButton.Enabled = needsUpdate && latest is not null;
    }

    private void SetBusy(bool value, string? message = null)
    {
        busy = value;
        pathBox.Enabled = !value;
        browseButton.Enabled = !value;
        if (message is not null) SetStatus(message);
        RefreshButtons();
    }

    private void SetStatus(string text) => status.Text = text;

    private static string FormatBytes(long bytes) =>
        bytes >= 1024L * 1024 * 1024 ? $"{bytes / 1024d / 1024 / 1024:0.0} GB" :
        bytes >= 1024L * 1024 ? $"{bytes / 1024d / 1024:0.0} MB" : $"{bytes / 1024d:0} KB";

    private static void CopyDirectory(string source, string destination)
    {
        Directory.CreateDirectory(destination);
        foreach (var file in Directory.GetFiles(source))
            File.Copy(file, Path.Combine(destination, Path.GetFileName(file)), true);
        foreach (var dir in Directory.GetDirectories(source))
            CopyDirectory(dir, Path.Combine(destination, Path.GetFileName(dir)));
    }

    private sealed record GameRelease(string Tag, string DownloadUrl, string Notes);
    private sealed record InstalledGame(string Version, string ExecutableRelativePath);
}
