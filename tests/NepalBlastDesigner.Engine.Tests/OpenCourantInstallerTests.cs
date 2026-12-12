using System.IO.Compression;
using System.Net;
using System.Security.Cryptography;
using NepalBlastDesigner.Simulation;

// INF-42: the one-click OpenCourant install - checksum, layout check and atomic swap - without touching the network.
internal static class OpenCourantInstallerTests
{
    private sealed class FixedHandler(byte[] body) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct) =>
            Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent(body) });
    }

    private static byte[] FakePackage(bool withExec)
    {
        using MemoryStream ms = new();
        using (ZipArchive zip = new(ms, ZipArchiveMode.Create, leaveOpen: true))
        {
            if (withExec)
                foreach (string exe in new[] { "starter_win64.exe", "engine_win64.exe", "starter_linux64_gf", "engine_linux64_gf" })
                    zip.CreateEntry($"OpenCourant/exec/{exe}").Open().Dispose();
            zip.CreateEntry("OpenCourant/licenses/hm_reader_license.txt").Open().Dispose();
        }
        return ms.ToArray();
    }

    private static string Root() => Path.Combine(Path.GetTempPath(), $"oc_test_{Guid.NewGuid():N}", "OpenCourant");

    public static void InstallsCheckedPackage()
    {
        byte[] body = FakePackage(withExec: true);
        string sha = Convert.ToHexString(SHA256.HashData(body));
        string root = Root();
        try
        {
            using HttpClient client = new(new FixedHandler(body));
            string result = OpenCourantInstaller.InstallAsync(null, CancellationToken.None, client, root, "https://example.invalid/oc.zip", sha).GetAwaiter().GetResult();
            Check.That(result == root && Directory.Exists(Path.Combine(root, "exec")), "the package is unpacked so that exec\\ sits directly under the install folder");
            Check.That(!Directory.Exists(root + ".partial"), "no staging folder is left behind");
        }
        finally { Directory.Delete(Path.GetDirectoryName(root)!, recursive: true); }
    }

    public static void RefusesWrongChecksumAndBadLayout()
    {
        string root = Root();
        try
        {
            using HttpClient client = new(new FixedHandler(FakePackage(withExec: true)));
            bool refused = false;
            try { OpenCourantInstaller.InstallAsync(null, CancellationToken.None, client, root, "https://example.invalid/oc.zip", new string('0', 64)).GetAwaiter().GetResult(); }
            catch (InvalidDataException) { refused = true; }
            Check.That(refused && !Directory.Exists(root), "a package with the wrong checksum is refused and nothing is installed");

            byte[] noExec = FakePackage(withExec: false);
            using HttpClient client2 = new(new FixedHandler(noExec));
            refused = false;
            try { OpenCourantInstaller.InstallAsync(null, CancellationToken.None, client2, root, "https://example.invalid/oc.zip", Convert.ToHexString(SHA256.HashData(noExec))).GetAwaiter().GetResult(); }
            catch (InvalidDataException) { refused = true; }
            Check.That(refused && !Directory.Exists(root), "a package without exec\\ is refused and nothing is installed");
        }
        finally { string parent = Path.GetDirectoryName(root)!; if (Directory.Exists(parent)) Directory.Delete(parent, recursive: true); }
    }
}
