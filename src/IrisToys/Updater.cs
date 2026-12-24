using System.Diagnostics;
using System.IO;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text.Json;

namespace IrisToys;

internal sealed record Update(Version Version, Uri Download, string Sha256);

/// <summary>Busca e instala a última versão publicada nos releases do GitHub.</summary>
internal static class Updater
{
    private const string LatestUrl = "https://api.github.com/repos/KaoreSactra/Iris-Toys/releases/latest";
    private const string InstallArg = "--instalar-atualizacao";

    /// <summary>O completo leva o .NET dentro (~70 MB); o leve não chega a 1 MB.</summary>
    private const long FullBuildMinSize = 20_000_000;

    private static readonly string TempFolder = Path.Combine(Path.GetTempPath(), "IrisToys-atualizacao");
    private static readonly HttpClient Http = CreateClient();

    public static Version Current { get; } = Normalize(typeof(Updater).Assembly.GetName().Version!);

    /// <summary>Falso no "dotnet run": ali o exe depende da dll ao lado e não pode ser trocado sozinho.</summary>
    public static bool CanInstall { get; } =
        Environment.ProcessPath is not null && !File.Exists(Path.Combine(AppContext.BaseDirectory, "IrisToys.dll"));

    /// <summary>Devolve a versão mais nova, ou null se esta já é a última.</summary>
    public static async Task<Update?> CheckAsync()
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(30));
        using var json = JsonDocument.Parse(await Http.GetStringAsync(LatestUrl, timeout.Token));
        var tag = json.RootElement.GetProperty("tag_name").GetString() ?? "";
        if (!Version.TryParse(tag.TrimStart('v', 'V'), out var parsed))
            throw new InvalidDataException($"Versão inesperada no release: {tag}");
        var version = Normalize(parsed);
        if (version <= Current) return null;

        var full = new FileInfo(Environment.ProcessPath!).Length > FullBuildMinSize;
        var file = full ? "IrisToys-completo.exe" : "IrisToys.exe";
        foreach (var asset in json.RootElement.GetProperty("assets").EnumerateArray())
        {
            if (asset.GetProperty("name").GetString() != file) continue;
            var digest = asset.GetProperty("digest").GetString();
            if (digest is null || !digest.StartsWith("sha256:", StringComparison.Ordinal))
                throw new InvalidDataException($"O release {tag} não informa o SHA-256 de {file}.");
            var url = new Uri(asset.GetProperty("browser_download_url").GetString()!);
            if (url.Scheme != Uri.UriSchemeHttps || url.Host != "github.com")
                throw new InvalidDataException("Endereço de download inesperado.");
            return new Update(version, url, digest["sha256:".Length..]);
        }
        throw new InvalidDataException($"O release {tag} não tem o arquivo {file}.");
    }

    /// <summary>Baixa para a pasta temporária e confere o SHA-256. Devolve o caminho do exe novo.</summary>
    public static async Task<string> DownloadAsync(Update update)
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromMinutes(15));
        Directory.CreateDirectory(TempFolder);
        var path = Path.Combine(TempFolder, $"IrisToys-{update.Version}.exe");

        await using (var source = await Http.GetStreamAsync(update.Download, timeout.Token))
        await using (var target = File.Create(path))
            await source.CopyToAsync(target, timeout.Token);

        string hash;
        await using (var file = File.OpenRead(path))
            hash = Convert.ToHexString(await SHA256.HashDataAsync(file, timeout.Token));
        if (hash.Equals(update.Sha256, StringComparison.OrdinalIgnoreCase)) return path;

        File.Delete(path);
        throw new InvalidDataException("O arquivo baixado não confere com o SHA-256 do release.");
    }

    /// <summary>Abre o exe novo, que espera este app fechar para tomar o lugar dele.</summary>
    public static void StartInstall(string newExe)
    {
        var start = new ProcessStartInfo(newExe) { UseShellExecute = false };
        start.ArgumentList.Add(InstallArg);
        start.ArgumentList.Add(Environment.ProcessPath!);
        start.ArgumentList.Add(Environment.ProcessId.ToString());
        using var process = Process.Start(start);
    }

    /// <summary>Roda no exe novo, ainda na pasta temporária: troca o antigo e o reabre.</summary>
    /// <returns>Falso quando o app foi aberto normalmente.</returns>
    public static bool TryInstall(string[] args, out string? error)
    {
        error = null;
        if (args.Length != 3 || args[0] != InstallArg || !int.TryParse(args[2], out var oldId)) return false;

        var target = args[1];
        var staged = target + ".novo";
        try
        {
            WaitForExit(oldId);
            // Copia ao lado e só então troca: uma falha no meio não estraga a versão instalada.
            File.Copy(Environment.ProcessPath!, staged, true);
            File.Move(staged, target, true);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            error = $"Não consegui atualizar o Iris Toys. A versão anterior continua instalada.\n{e.Message}";
            try { File.Delete(staged); }
            catch (Exception d) when (d is IOException or UnauthorizedAccessException) { }
        }

        using var process = Process.Start(new ProcessStartInfo(target) { UseShellExecute = false });
        return true;
    }

    /// <summary>Apaga o download da última atualização.</summary>
    public static void CleanUp()
    {
        try
        {
            if (Directory.Exists(TempFolder)) Directory.Delete(TempFolder, true);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            // Ainda em uso: sai na próxima abertura.
        }
    }

    private static void WaitForExit(int id)
    {
        try
        {
            using var old = Process.GetProcessById(id);
            old.WaitForExit(TimeSpan.FromSeconds(20));
        }
        catch (ArgumentException)
        {
            // Já fechou.
        }
    }

    private static Version Normalize(Version v) => new(v.Major, v.Minor, Math.Max(v.Build, 0));

    private static HttpClient CreateClient()
    {
        var client = new HttpClient { Timeout = Timeout.InfiniteTimeSpan }; // cada chamada tem o próprio limite
        client.DefaultRequestHeaders.UserAgent.ParseAdd("IrisToys");
        client.DefaultRequestHeaders.Accept.ParseAdd("application/vnd.github+json");
        return client;
    }
}
