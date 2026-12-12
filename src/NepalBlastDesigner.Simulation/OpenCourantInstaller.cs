using System.IO.Compression;
using System.Security.Cryptography;

namespace NepalBlastDesigner.Simulation;

/// <summary>
/// INF-42: one-click download of the official OpenCourant Windows build into %LOCALAPPDATA%\OpenCourant, where
/// <see cref="SimulationPipeline.DetectOpenCourantRoot"/> already looks. TUNDRA does not redistribute OpenCourant: its
/// Windows package carries Siemens' closed hm_reader library, whose licence grants use but not redistribution, so the
/// user fetches the package from the project's own GitHub release. The build is pinned (URL + SHA-256) so the solver
/// matches the deck format TUNDRA writes and a corrupted or replaced file is refused.
/// </summary>
public static class OpenCourantInstaller
{
    public const string ReleaseTag = "latest-20261011";
    public const string DownloadUrl = "https://github.com/OpenCourant/OpenCourant/releases/download/" + ReleaseTag + "/OpenCourant_win64.zip";
    public const string Sha256 = "6d0ea8b43b68aa12f0a2787b339384a554978cbb65a5d3dbaf1e40598f02e7e6";
    public const long ApproximateBytes = 350_476_183;
    public const string ReleasePage = "https://github.com/OpenCourant/OpenCourant/releases/tag/" + ReleaseTag;

    public static string InstallRoot => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "OpenCourant");

    /// <summary>Downloads, checks and unpacks the pinned build. Returns the OpenCourant root folder (contains exec\).</summary>
    public static async Task<string> InstallAsync(IProgress<(long Done, long Total)>? progress, CancellationToken ct,
        HttpClient? client = null, string? installRoot = null, string url = DownloadUrl, string? expectedSha256 = Sha256)
    {
        string root = installRoot ?? InstallRoot;
        string temp = Path.Combine(Path.GetTempPath(), $"tundra_opencourant_{Guid.NewGuid():N}.zip");
        bool ownClient = client is null;
        client ??= new HttpClient { Timeout = TimeSpan.FromMinutes(30) };
        try
        {
            using (HttpResponseMessage response = await client.GetAsync(url, HttpCompletionOption.ResponseHeadersRead, ct).ConfigureAwait(false))
            {
                response.EnsureSuccessStatusCode();
                long total = response.Content.Headers.ContentLength ?? ApproximateBytes;
                await using Stream source = await response.Content.ReadAsStreamAsync(ct).ConfigureAwait(false);
                await using FileStream target = new(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None, 1 << 16, useAsync: true);
                byte[] buffer = new byte[1 << 16];
                long done = 0;
                int read;
                while ((read = await source.ReadAsync(buffer, ct).ConfigureAwait(false)) > 0)
                {
                    await target.WriteAsync(buffer.AsMemory(0, read), ct).ConfigureAwait(false);
                    done += read;
                    progress?.Report((done, total));
                }
            }

            if (expectedSha256 is not null)
            {
                string actual;
                await using (FileStream check = File.OpenRead(temp))
                    actual = Convert.ToHexString(await SHA256.HashDataAsync(check, ct).ConfigureAwait(false));
                if (!actual.Equals(expectedSha256, StringComparison.OrdinalIgnoreCase))
                    throw new InvalidDataException($"The downloaded OpenCourant package does not match the expected checksum (got {actual}). Nothing was installed.");
            }

            // Unpack beside the final folder, then swap, so a failed unpack never leaves half a solver behind.
            string staging = root + ".partial";
            if (Directory.Exists(staging)) Directory.Delete(staging, recursive: true);
            ZipFile.ExtractToDirectory(temp, staging);
            string unpacked = Directory.Exists(Path.Combine(staging, "exec")) ? staging
                : Directory.EnumerateDirectories(staging).FirstOrDefault(d => Directory.Exists(Path.Combine(d, "exec")))
                  ?? throw new InvalidDataException("The OpenCourant package has no exec folder.");
            OpenCourantRunner.Locate(unpacked);   // throws when the solver executables are missing
            // Keep the old copy aside until the new one is in place, so a failed move never leaves the user with none.
            string old = root + ".old";
            if (Directory.Exists(old)) Directory.Delete(old, recursive: true);
            bool hadOld = Directory.Exists(root);
            if (hadOld) Directory.Move(root, old);
            try { Directory.Move(unpacked, root); }
            catch (IOException) { if (hadOld && !Directory.Exists(root)) Directory.Move(old, root); throw; }
            catch (UnauthorizedAccessException) { if (hadOld && !Directory.Exists(root)) Directory.Move(old, root); throw; }
            TryDelete(old);
            TryDelete(staging);
            return root;
        }
        finally
        {
            try { if (File.Exists(temp)) File.Delete(temp); } catch (IOException) { }
            if (ownClient) client.Dispose();
        }
    }

    private static void TryDelete(string dir)
    {
        try { if (Directory.Exists(dir)) Directory.Delete(dir, recursive: true); }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
    }
}
