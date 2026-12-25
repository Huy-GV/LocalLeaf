using System.Diagnostics;
using System.Text;
using System.Text.RegularExpressions;

namespace LocalLeaf.Core;

internal sealed class ProcessRunner(DeskSettings settings)
{
    public async Task<string> RunAsync(ProcessStartInfo info, string? input, CancellationToken token)
    {
        info.UseShellExecute = false;
        info.CreateNoWindow = true;
        info.RedirectStandardOutput = info.RedirectStandardError = true;
        info.StandardOutputEncoding = info.StandardErrorEncoding = Encoding.UTF8;
        if (input != null)
        {
            info.RedirectStandardInput = true;
            info.StandardInputEncoding = new UTF8Encoding(false);
        }

        token.ThrowIfCancellationRequested();
        using var proc = Process.Start(info)!;
        async Task<string> DrainAsync(StreamReader reader)
        {
            var buffer = new StringBuilder();
            // Drain both pipes even after killing a cancelled process.
            while (await reader.ReadLineAsync(CancellationToken.None) is string line)
            {
                if (buffer.Length < settings.LogCharacterLimit)
                {
                    buffer.AppendLine(line);
                }
            }

            return buffer.ToString();
        }

        var stdout = DrainAsync(proc.StandardOutput);
        var stderr = DrainAsync(proc.StandardError);
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(token);
        deadline.CancelAfter(TimeSpan.FromSeconds(settings.ProcessTimeoutSeconds));
        try
        {
            if (input != null)
            {
                try
                {
                    await proc.StandardInput.WriteAsync(input.AsMemory(), deadline.Token);
                    proc.StandardInput.Close();
                }
                catch (IOException)
                { /* An early compiler exit closes its end of stdin. */
                }
            }

            await proc.WaitForExitAsync(deadline.Token);
        }
        catch (OperationCanceledException)
        {
            try
            {
                proc.Kill(true);
            }
            catch (InvalidOperationException)
            {
            }

            await proc.WaitForExitAsync(CancellationToken.None);
            await Task.WhenAll(stdout, stderr);
            token.ThrowIfCancellationRequested();
            throw new TimeoutException(Messages.Timeout);
        }

        var log = (await stdout + "\n" + await stderr).Trim();
        if (proc.ExitCode != 0)
        {
            var error = log.Split('\n').FirstOrDefault(s => s.StartsWith("error:", StringComparison.OrdinalIgnoreCase));
            var missing = Regex.Match(log, @"File .(size1[012]\.clo). not found");
            if (missing.Success)
            {
                error = string.Format(Messages.MissingSize, missing.Groups[1].Value);
            }
            else if (log.Contains("Metric (TFM) file or installed font not found"))
            {
                error = Messages.MissingFont;
            }

            throw new BuildException(error ?? Messages.BuildFailed, log);
        }

        return log;
    }
}
