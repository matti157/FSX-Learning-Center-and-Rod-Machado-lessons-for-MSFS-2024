using System.Net.Http;

namespace RodMachado.Instructor;

/// <summary>
/// OpenStreetMap tiles for the flight analysis map, kept on disk (%LOCALAPPDATA%\FsxLearningCenter\tiles) as the OSM
/// tile usage policy asks: a User-Agent that names the application, tiles cached and reused (refreshed after 30 days),
/// no more than 2 downloads at a time. Without internet the cached tiles still show; the others stay plain.
/// </summary>
public sealed class TileCache(string folder)
{
    private static readonly HttpClient Http = CreateClient();
    private readonly SemaphoreSlim _downloads = new(2);
    private static readonly TimeSpan MaxAge = TimeSpan.FromDays(30);
    private DateTime _offlineUntil = DateTime.MinValue;

    private static HttpClient CreateClient()
    {
        var http = new HttpClient { Timeout = TimeSpan.FromSeconds(10) };
        http.DefaultRequestHeaders.UserAgent.ParseAdd("FsxLearningCenter/0.9 (+https://github.com/matti157/FSX-Learning-Center-and-Rod-Machado-lessons-for-MSFS-2024)");
        return http;
    }

    public async Task<byte[]?> GetAsync(int z, int x, int y)
    {
        var path = Path.Combine(folder, z.ToString(), x.ToString(), y + ".png");
        var cached = File.Exists(path) ? new FileInfo(path) : null;
        if (cached is not null && DateTime.UtcNow - cached.LastWriteTimeUtc < MaxAge) return await File.ReadAllBytesAsync(path);
        // offline: do not retry every tile, every time
        if (DateTime.UtcNow < _offlineUntil) return cached is null ? null : await File.ReadAllBytesAsync(path);
        await _downloads.WaitAsync();
        try
        {
            var bytes = await Http.GetByteArrayAsync($"https://tile.openstreetmap.org/{z}/{x}/{y}.png");
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            await File.WriteAllBytesAsync(path, bytes);
            return bytes;
        }
        catch (Exception e) when (e is HttpRequestException or TaskCanceledException or IOException)
        {
            if (e is TaskCanceledException || e is HttpRequestException { StatusCode: null }) _offlineUntil = DateTime.UtcNow.AddMinutes(1);
            return cached is null ? null : await File.ReadAllBytesAsync(path);
        }
        finally { _downloads.Release(); }
    }
}
