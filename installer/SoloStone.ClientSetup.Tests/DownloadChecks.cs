using System.Net;
using System.Net.Http.Headers;
using SoloStone.ClientSetup;

internal static class DownloadChecks
{
    private static void Check(bool result, string detail)
    {
        if (!result) throw new InvalidDataException(detail);
    }

    private sealed class Handler(Func<HttpRequestMessage, HttpResponseMessage> reply) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            ct.ThrowIfCancellationRequested();
            return Task.FromResult(reply(request));
        }
    }

    internal static async Task Run(string temp)
    {
        var bytes = Enumerable.Range(0, 1024).Select(x => (byte)(x % 237)).ToArray();
        string hash = BundleInstall.Hash(new MemoryStream(bytes));
        string stamp = $"|platform-v1.2.3-test.4|{bytes.Length}|{hash}";
        var valid = new VerifiedDownload("127.0.0.1:17891" + stamp);
        Check(valid.Source.AbsolutePath == "/versions/platform-v1.2.3-test.4/SoloStone-Play.exe", "immutable download route");
        Check(VerifiedDownload.Mode("SoloStone-Join (1).exe") == "--connect" &&
              VerifiedDownload.Mode("SoloStone-Practice.exe") == "--practice" &&
              VerifiedDownload.Mode("test --anything.exe") == "", "unexpected mode mapping");
        foreach (var text in new[] { "8.8.8.8:80" + stamp, "127.0.0.1:123" + stamp.Replace("test.4", "../v"),
                    "127.0.0.1:2222" + stamp + "|more" })
        {
            try { _ = new VerifiedDownload(text); throw new Exception("malformed URL accepted"); }
            catch (InvalidDataException) { }
        }

        var cache = Path.Combine(temp, "downloads");
        var folder = Directory.CreateDirectory(Path.Combine(cache, valid.Version, hash[..24]));
        string final = Path.Combine(folder.FullName, VerifiedDownload.ProgramName);
        string part = final + ".part";
        void Partial() => File.WriteAllBytes(part, bytes[..187]);
        static HttpResponseMessage Body(byte[] body, long? start = null)
        {
            var message = new HttpResponseMessage(start == null ? HttpStatusCode.OK : HttpStatusCode.PartialContent)
                { Content = new ByteArrayContent(body) };
            if (start.HasValue) message.Content.Headers.ContentRange = new ContentRangeHeaderValue(
                start.Value, start.Value + body.Length - 1, start.Value + body.Length);
            return message;
        }
        async Task Attempt(Func<HttpRequestMessage, HttpResponseMessage> handler, bool pass)
        {
            using var client = new HttpClient(new Handler(handler));
            try
            {
                string result = await valid.Fetch(client, cache, _ => { }, default);
                if (!pass) throw new Exception("disallowed candidate published");
                Check(result == final && File.ReadAllBytes(result).SequenceEqual(bytes), "unexpected completion");
            }
            catch (Exception e) when (!pass && e is InvalidDataException or IOException) { return; }
            if (!pass) throw new Exception("disallowed candidate published");
        }
        Partial();
        await Attempt(_ => Body(bytes[187..], 186), false);
        Check(!File.Exists(final) && File.ReadAllBytes(part).Length == 187, "bad response altered progress");
        await Attempt(req =>
        {
            Check(req.Headers.Range?.Ranges.Single().From == 187 && req.RequestUri == valid.Source, "resume offset");
            return Body(bytes[187..], 187);
        }, true);
        await Attempt(_ => throw new Exception("offline cache contacted the server"), true);
        File.WriteAllText(final, "damaged");
        await Attempt(_ => Body(new byte[bytes.Length]), false);
        Check(File.ReadAllText(final) == "damaged" && new FileInfo(part).Length == 0, "corrupt replacement used");
        Partial();
        await Attempt(_ => Body(bytes), true);
        Check(!File.Exists(part), "incomplete promotion");
        Console.WriteLine("PASS resumable downloads, incorrect ranges, offline reuse, corrupt payload and full restart");
    }
}
