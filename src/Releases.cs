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

    internal const string ReleaseKey="UlNBMQAMAAADAAAAgAEAAAAAAAAAAAAAAQAB2GIBFv3oqVBoRyZfD2A4cG65nrzUjtTz9Yl11TioGInNX3frBk4gUrBWsF3cFRjRHlryOu3bOBjUh3FVh6gLjitI+S15AHsVrW5orFRD1l9fyhxak/cJYnreZoowgrshV/J5LMi0iqJaAmd4PuvtHv88EAANCdU2xNNSeieCUXj82LoKR961kp6+YouJYAGSdkoLk++6V4DKzkZfS8kVIhnBbAjJxBZocGZ38Tpck6FnPq4qsJq5BF+UnUvGPp19sfnHpl9155V6K71+UdKyR8oWYT6h9F/boiyGleAiug/65+js5FZ7rw3iWRLrUB9VmJetBHk6jYd19fXSPOM3VHdlnFpk3WOj+LlSPpVDJfwjbMmd/oK3m+YDReXusSQ94Z4/15tLk7Tgw55sn2eHXwPdfMiHQ+q5Xuo2/tJOsLZl2cg849RXjUk8CEifXXqkFA8pyqhhPYY1bE2GXjlsXMWGX2k1A+iBVZ7YzlIe7jqBZbmy2jt8hKKLfh/gmsQF";
    internal static void VerifySignature(Version version, byte[] sums, byte[] signature)
    {
        var prefix=Encoding.ASCII.GetBytes("Luma v"+version.ToString(3)+"\n");
        var bytes=new byte[prefix.Length+sums.Length];
        prefix.CopyTo(bytes,0); sums.CopyTo(bytes,prefix.Length);
        using (var key=CngKey.Import(Convert.FromBase64String(ReleaseKey),CngKeyBlobFormat.GenericPublicBlob))
        using (var rsa=new RSACng(key))
            if (!rsa.VerifyData(bytes,signature,HashAlgorithmName.SHA256,RSASignaturePadding.Pkcs1))
                throw new InvalidDataException("Подпись выпуска Luma не прошла проверку.");
    }

    internal static Version Candidate(Version stable,string json)
    {
        var serializer=new System.Web.Script.Serialization.JavaScriptSerializer {MaxJsonLength=2097152,RecursionLimit=20};
        var rows=serializer.DeserializeObject(json) as object[];
        if(rows==null) return stable;
        foreach(var entry in rows)
        {
            var row=entry as System.Collections.Generic.Dictionary<string,object>;
            object tag,draft,beta;
            if(row==null || !row.TryGetValue("draft",out draft) || !false.Equals(draft) ||
                !row.TryGetValue("prerelease",out beta) || !true.Equals(beta) || !row.TryGetValue("tag_name",out tag)) continue;
            try
            {
                var version=ParseTag(Root+"tag/"+tag);
                if (version>stable) stable=version;
            }
            catch(InvalidDataException) {}
        }
        return stable;
    }

    public static async Task<Version> Latest(bool beta=false)
    {
        if(beta)
        {
            var stable=await Latest(false).ConfigureAwait(false);
            using(var client=Client(2097152))
                return Candidate(stable,await client.GetStringAsync("https://api.github.com/repos/matthew-mal/luma/releases?per_page=20").ConfigureAwait(false));
        }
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

    internal static string ParseNotes(Version version, string json)
    {
        var parser = new System.Web.Script.Serialization.JavaScriptSerializer { MaxJsonLength = 256 * 1024, RecursionLimit = 12 };
        var data = parser.DeserializeObject(json) as System.Collections.Generic.Dictionary<string, object>;
        object tag, body;
        if (data == null || !data.TryGetValue("tag_name", out tag) || tag as string != "v" + version.ToString(3) ||
            !data.TryGetValue("body", out body) || string.IsNullOrWhiteSpace(body as string))
            throw new InvalidDataException("Нет описания выпуска.");
        // Show plain text only. Never load markup, images or links from a release.
        string text = Regex.Replace(((string)body).Replace("**", "").Replace("\r", ""), @"(?m)^#{1,6} +", "");
        text = Regex.Replace(text, @"(?m)^[-*] ", "• ").Trim();
        return text.Length <= 5000 ? text : text.Substring(0, 5000) + "…";
    }

    public static async Task<string> Notes(Version version)
    {
        if (version == Installed)
        {
            using (var stream = Assembly.GetExecutingAssembly().GetManifestResourceStream("CHANGELOG.txt"))
            using (var reader = new StreamReader(stream, Encoding.UTF8)) return reader.ReadToEnd();
        }

        string asset = Root + "download/v" + version.ToString(3) + "/CHANGELOG.txt";
        try
        {
            string text = Encoding.UTF8.GetString(await Asset(asset, 65536).ConfigureAwait(false)).Trim();
            if (text.Length != 0) return text.Length <= 5000 ? text : text.Substring(0, 5000) + "…";
        }
        catch (HttpRequestException) { }
        // Older releases may only have a description in the public GitHub API.
        using (var client = Client(256 * 1024))
        {
            string url = "https://api.github.com/repos/matthew-mal/luma/releases/tags/v" + version.ToString(3);
            return ParseNotes(version, await client.GetStringAsync(url).ConfigureAwait(false));
        }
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
        var signature=await Asset(url+"SHA256SUMS.sig",1024).ConfigureAwait(false);
        VerifySignature(version,sums,signature);
        var data = await Asset(url + "Luma.exe", 16 * 1024 * 1024).ConfigureAwait(false);
        Verify(data, Encoding.ASCII.GetString(sums));
        return data;
    }
}
