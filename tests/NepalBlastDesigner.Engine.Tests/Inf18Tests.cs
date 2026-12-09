using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;

/// <summary>
/// INF-18: shipped source under src/ must not name a client project, contractor or contractor drawing.
/// The forbidden list is stored only as SHA-256 hashes of lowercase words ("w" = whole word, "s" =
/// substring of a token, prefixed by length), so this file does not itself contain the names.
/// </summary>
internal static class Inf18Tests
{
    private static readonly string[] Forbidden =
    {
        "w3:49d2d18e99cf49548fcd6e1e3aec179c333827f1efa941e2ec4ff193eadb9613",
        "w4:d0aceb9115baefeb4b477ed4679685d35860e274eeaec3459a2a0851cd004c2e",
        "w4:a25daaa574cd56b18941f67101ba40047d18ecc3fb45942a37069747308ee4ae",
        "w3:56d1b04e6ab52a80c96dc930d5e1df2fa00e9200200cef6f1bcec975594e4a94",
        "s8:4aac122a3a2adef0fcdf2b99bdc20338ec0e3ac1077f6fa35cf3cbc2fffd598f",
        "s5:543d323bff2e2ff119f7321038b1ef7a354e5055c32b40bd7b4ee8d55a6ed6c9",
        "s6:e402bd0a5cb1442360cf3b629868213e9f6025b099970c8a91e891627dd988aa",
        "s6:bb7acca7d7b14ab5da9efd7a69ff1ca9ad25a9c92e1cdb34410395de40b42517",
        "s4:5e81238407c2c971a0a265bebf468d7d09b2ed8752292e3afa8675983a7b17a9",
        "s4:59f44b4e36ebd2a788b3a1156105db6433011e33e79d685376149bb77afefae3",
        "s14:b3d9b051f5ee76a2f92410bb72af5c7d1f15fc7b5d21f62b4d8acc42706151d9",
        "s5:94382cbfe2010c8664beb689ca85f35d64c94ea06cfe7be68841121d06eebaaf"
    };

    private static readonly Regex Token = new(@"[A-Za-z0-9]+", RegexOptions.Compiled);
    private static readonly Regex Part = new(@"[A-Z]+(?![a-z])\d*|[A-Z]?[a-z]+\d*|\d+", RegexOptions.Compiled);

    private static string Sha(string s) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(s))).ToLowerInvariant();

    internal static void ShippedSourceNamesNoClientProject()
    {
        var whole = new HashSet<string>(Forbidden.Where(f => f[0] == 'w').Select(f => f[(f.IndexOf(':') + 1)..]));
        var sub = Forbidden.Where(f => f[0] == 's')
            .Select(f => (Len: int.Parse(f[1..f.IndexOf(':')]), Hash: f[(f.IndexOf(':') + 1)..])).ToList();
        var subLens = sub.Select(s => s.Len).Distinct().ToArray();
        var subHashes = new HashSet<string>(sub.Select(s => s.Hash));
        string src = Path.Combine(VerifyMatrix.FindRepoRoot(), "src");
        var hits = new List<string>();
        var exts = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { ".cs", ".xaml", ".json", ".csv", ".txt", ".resx", ".md" };
        foreach (string file in Directory.EnumerateFiles(src, "*", SearchOption.AllDirectories))
        {
            string rel = file[src.Length..];
            if (!exts.Contains(Path.GetExtension(file)) || rel.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}")
                || rel.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}")) continue;
            int lineNo = 0;
            foreach (string line in File.ReadLines(file))
            {
                lineNo++;
                foreach (Match m in Token.Matches(line))
                {
                    string tok = m.Value;
                    bool bad = false;
                    foreach (Match p in Part.Matches(tok))
                        if (whole.Contains(Sha(p.Value.ToLowerInvariant()))) { bad = true; break; }
                    if (!bad)
                    {
                        string low = tok.ToLowerInvariant();
                        foreach (int len in subLens)
                        {
                            for (int i = 0; i + len <= low.Length && !bad; i++)
                                bad = subHashes.Contains(Sha(low.Substring(i, len)));
                            if (bad) break;
                        }
                    }
                    if (bad) hits.Add($"{rel}:{lineNo}");
                }
            }
        }
        if (hits.Count != 0) throw new InvalidOperationException("INF-18: client-identifying words in shipped source at " + string.Join(", ", hits.Distinct().Take(10)));
    }
}
