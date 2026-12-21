using System;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading.Tasks;

// Keep the release and its checksum pinned to the same tag, even if latest changes.
static class Releases
{
    const string Root = "https://github.com/matthew-mal/luma/releases/";
    public static readonly Version Installed = Assembly.GetExecutingAssembly().GetName().Version;

    static HttpClient Client(int limit)
    {
        var client = new HttpClient(new HttpClientHandler { AllowAutoRedirect = false, UseCookies = false });
        client.Timeout = TimeSpan.FromSeconds(25);
        client.MaxResponseContentBufferSize = limit;
        client.DefaultRequestHeaders.UserAgent.ParseAdd("Luma/" + Installed.ToString(3));
        return client;
    }

    internal static Version ParseTag(string location)
    {
        const string prefix = Root + "tag/v";
        Version result;
        if (location == null || !location.StartsWith(prefix, StringComparison.Ordinal) ||
            !Regex.IsMatch(location.Substring(prefix.Length), @"\A[0-9]+\.[0-9]+\.[0-9]+\z") ||
            !Version.TryParse(location.Substring(prefix.Length), out result) ||
            location != prefix + result.ToString(3))
            throw new InvalidDataException("Неизвестный формат версии GitHub.");
        return new Version(result.Major, result.Minor, result.Build, 0);
    }

    public static async Task<Version> Latest()
    {
        using (var client = Client(65536))
        using (var response = await client.GetAsync(Root + "latest").ConfigureAwait(false))
        {
            if (response.StatusCode != HttpStatusCode.Found || response.Headers.Location == null)
                throw new HttpRequestException("GitHub не сообщил версию.");
            return ParseTag(response.Headers.Location.ToString());
        }
    }

    static async Task<byte[]> Asset(string url, int limit)
    {
        using (var client = Client(limit))
        {
            var next = new Uri(url);
            for (int i = 0; i < 4; i++)
            {
                using (var response = await client.GetAsync(next).ConfigureAwait(false))
                {
                    if (response.StatusCode == HttpStatusCode.OK)
                        return await response.Content.ReadAsByteArrayAsync().ConfigureAwait(false);
                    var redirect = response.Headers.Location;
                    if ((int)response.StatusCode < 300 || (int)response.StatusCode >= 400 ||
                        redirect == null || !redirect.IsAbsoluteUri || redirect.Scheme != "https" ||
                        !redirect.IsDefaultPort || redirect.UserInfo.Length != 0 ||
                        (redirect.Host != "release-assets.githubusercontent.com" &&
                         redirect.Host != "objects.githubusercontent.com"))
                        throw new HttpRequestException("Файл релиза недоступен.");
                    next = redirect;
                }
            }
        }
        throw new HttpRequestException("Слишком много перенаправлений.");
    }

    internal static void Verify(byte[] data, string sums)
    {
        var entries = Regex.Matches(sums, @"(?im)^([a-f0-9]{64})[ \t]+\*?Luma\.exe\r?$");
        using (var sha = SHA256.Create())
        {
            string actual = BitConverter.ToString(sha.ComputeHash(data)).Replace("-", "");
            if (entries.Count != 1 || !actual.Equals(entries[0].Groups[1].Value, StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException("Не совпадает SHA-256 файла Luma.exe.");
        }
    }

    public static async Task<byte[]> Download(Version version)
    {
        if (version <= Installed)
            throw new InvalidDataException("Нужна более новая версия Luma.");
        string url = Root + "download/v" + version.ToString(3) + "/";
        var sums = await Asset(url + "SHA256SUMS.txt", 16384).ConfigureAwait(false);
        var data = await Asset(url + "Luma.exe", 16 * 1024 * 1024).ConfigureAwait(false);
        Verify(data, Encoding.ASCII.GetString(sums));
        return data;
    }
}
