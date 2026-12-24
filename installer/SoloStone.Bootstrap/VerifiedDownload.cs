using System;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;

namespace SoloStone.ClientSetup;

// The release and digest come from the installer, never from the server's response.
internal sealed class VerifiedDownload
{
    internal const string ProgramName = "SoloStone-Play.exe";
    internal string Version { get; }
    internal long Length { get; }
    internal string Digest { get; }
    internal Uri Source { get; }

    internal VerifiedDownload(string text)
    {
        var fields = text.TrimEnd('\r', '\n').Split('|');
        if (fields.Length != 4 || !Regex.IsMatch(fields[1], @"\Aplatform-v[0-9]+\.[0-9]+\.[0-9]+(?:-[0-9A-Za-z]+(?:[.-][A-Za-z0-9]+)*)?\z") ||
            fields[1].Length > 80 || !long.TryParse(fields[2], out long count) || count <= 0 || count > 536870912 ||
            !Regex.IsMatch(fields[3], @"\A[a-f0-9]{64}\z"))
            throw new InvalidDataException("下载清单损坏。请从平台重新获取启动器。");
        var endpoint = QuickProfile.Parse(fields[0]);
        Version = fields[1];
        Source = new Uri("http://" + endpoint + "/versions/" + Version + "/" + ProgramName);
        Length = count;
        Digest = fields[3];
    }

    internal static string Mode(string file)
    {
        // A dedicated link on the LAN page is the same verified EXE. Never interpret an arbitrary filename as an argument.
        string name = Regex.Replace(Path.GetFileNameWithoutExtension(file), @" \([0-9]+\)\z", "");
        return name switch
        {
            "SoloStone-Join" => "--connect",
            "SoloStone-Create" => "--create",
            "SoloStone-Practice" => "--practice",
            _ => ""
        };
    }

    internal static HttpClient Network() => new HttpClient(new HttpClientHandler
    {
        AllowAutoRedirect = false, UseProxy = false, UseCookies = false, UseDefaultCredentials = false,
        AutomaticDecompression = DecompressionMethods.None
    }) { Timeout = TimeSpan.FromSeconds(30) };

    internal async Task<string> Fetch(HttpClient client, string root, Action<long> progress, CancellationToken token)
    {
        string folder = Path.Combine(root, Version, Digest.Substring(0, 24));
        string final = Path.Combine(folder, ProgramName);
        string part = final + ".part";
        string lease = Path.Combine(folder, ".download.lock");
        foreach (string path in new[] { folder, final, part, lease })
        {
            BundleInstall.RequireOrdinaryPath(path);
            if (File.Exists(path) && (File.GetAttributes(path) & FileAttributes.ReparsePoint) != 0)
                throw new InvalidDataException("下载路径包含文件链接。");
        }
        Directory.CreateDirectory(folder);
        using var gate = new FileStream(lease, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None);
        if (File.Exists(final))
        {
            using var existing = File.OpenRead(final);
            if (existing.Length == Length && BundleInstall.Hash(existing) == Digest)
            {
                progress(Length);
                return final;
            }
        }

        using (var output = new FileStream(part, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None, 131072, true))
        {
            if (output.Length > Length) output.SetLength(0);
            long offset = output.Length;
            if (offset < Length)
            {
                using var request = new HttpRequestMessage(HttpMethod.Get, Source);
                if (offset > 0) request.Headers.Range = new RangeHeaderValue(offset, null);
                using var response = await client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, token).ConfigureAwait(false);
                if (response.StatusCode == HttpStatusCode.OK)
                {
                    offset = 0;
                    output.SetLength(0);
                }
                else if (response.StatusCode == HttpStatusCode.PartialContent)
                {
                    var range = response.Content.Headers.ContentRange;
                    if (range == null || range.Unit != "bytes" || range.From != offset || range.To != Length - 1 || range.Length != Length)
                        throw new InvalidDataException("续传位置或长度不匹配。请重试。");
                }
                else throw new IOException("版本库暂不可用，请连接平台局域网后再试。");
                if (response.Content.Headers.ContentLength != Length - offset)
                    throw new InvalidDataException("文件长度不符合此版启动器的记录。");
                output.Position = offset;
                progress(offset);
                using var source = await response.Content.ReadAsStreamAsync().ConfigureAwait(false);
                var buffer = new byte[131072];
                while (output.Position < Length)
                {
                    using var deadline = CancellationTokenSource.CreateLinkedTokenSource(token);
                    deadline.CancelAfter(TimeSpan.FromSeconds(40));
                    int read = await source.ReadAsync(buffer, 0, (int)Math.Min(buffer.Length, Length - output.Position),
                        deadline.Token).ConfigureAwait(false);
                    if (read == 0) throw new EndOfStreamException("下载中断。重试将继续下载。");
                    await output.WriteAsync(buffer, 0, read, token).ConfigureAwait(false);
                    progress(output.Position);
                }
                output.Flush(true);
            }
            token.ThrowIfCancellationRequested();
            output.Position = 0;
            if (BundleInstall.Hash(output) != Digest)
            {
                output.SetLength(0);
                throw new InvalidDataException("文件校验失败，已阻止启动。请重新下载。");
            }
        }
        token.ThrowIfCancellationRequested();
        string? old = null;
        if (File.Exists(final))
        {
            old = final + ".old-" + Guid.NewGuid().ToString("N");
            File.Move(final, old);
        }
        try { File.Move(part, final); }
        catch
        {
            if (old != null && !File.Exists(final)) File.Move(old, final);
            throw;
        }
        return final;
    }
}
