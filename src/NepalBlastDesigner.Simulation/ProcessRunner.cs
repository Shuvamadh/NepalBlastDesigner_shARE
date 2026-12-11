using System.Diagnostics;
using System.Text;

namespace NepalBlastDesigner.Simulation;

/// <summary>Result of one external process run.</summary>
public sealed record ProcessResult(int ExitCode, string Output, bool Cancelled);

/// <summary>Runs an external tool as a separate process, streaming lines and killing the whole tree on cancel.</summary>
public static class ProcessRunner
{
    public static async Task<ProcessResult> RunAsync(
        string fileName,
        IEnumerable<string> arguments,
        string workingDirectory,
        IDictionary<string, string>? environment,
        Action<string>? onLine,
        CancellationToken cancellationToken,
        string? stdoutFile = null)
    {
        ProcessStartInfo psi = new(fileName)
        {
            WorkingDirectory = workingDirectory,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
            CreateNoWindow = true,
        };
        foreach (string a in arguments) psi.ArgumentList.Add(a);
        if (environment is not null)
            foreach (KeyValuePair<string, string> kv in environment) psi.Environment[kv.Key] = kv.Value;

        StringBuilder all = new();
        object gate = new();
        StreamWriter? file = stdoutFile is null ? null : new StreamWriter(stdoutFile, false, new UTF8Encoding(false));
        using Process p = new() { StartInfo = psi, EnableRaisingEvents = true };
        void Handle(string? line, bool isStdout)
        {
            if (line is null) return;
            lock (gate)
            {
                if (isStdout && file is not null) file.WriteLine(line);
                else
                {
                    if (all.Length < 4_000_000) all.AppendLine(line);
                }
                if (!(isStdout && file is not null)) onLine?.Invoke(line);
            }
        }
        p.OutputDataReceived += (_, e) => Handle(e.Data, true);
        p.ErrorDataReceived += (_, e) => Handle(e.Data, false);
        p.Start();
        p.BeginOutputReadLine();
        p.BeginErrorReadLine();

        bool cancelled = false;
        using (cancellationToken.Register(() =>
        {
            cancelled = true;
            try { if (!p.HasExited) p.Kill(entireProcessTree: true); } catch (InvalidOperationException) { }
        }))
        {
            await p.WaitForExitAsync(CancellationToken.None).ConfigureAwait(false);
        }
        p.WaitForExit();   // flush async readers
        file?.Dispose();
        return new ProcessResult(p.ExitCode, all.ToString(), cancelled);
    }
}
