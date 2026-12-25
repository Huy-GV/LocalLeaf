using System.Diagnostics;
using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace LocalLeaf.Core;

public sealed class BuildException(string title, string log) : Exception(title)
{
    public string Log { get; } = log;
}

public sealed record Preview(byte[] Pdf, string Log, int Pages, int Page, byte[] Png, double Width);

public interface ICompiler
{
    bool Ready
    {
        get;
    }

    Task<string> CheckAsync(string extras, IProgress<string> progress, CancellationToken token);
    Task<Preview> CompileAsync(string text, string? project, int page, CancellationToken token);
    Task<Preview> ChangePageAsync(Preview current, int page, CancellationToken token);
}

public sealed class Compiler : ICompiler
{
    private readonly ProcessRunner runner;
    private readonly PdfRenderer renderer;
    private readonly string home;

    public Compiler(string home, DeskSettings settings)
    {
        this.home = home;
        runner = new ProcessRunner(settings);
        renderer = new PdfRenderer(home, settings, runner);
    }

    private string Engine => Path.Combine(home, "tectonic.exe");
    private string Cache => Path.Combine(home, "packages");
    private string Bundle => Path.Combine(home, "bundle");
    public bool Ready => File.Exists(Path.Combine(Bundle, "SHA256SUM")) && File.Exists(Path.Combine(Bundle, "article.cls"));

    public static string Sample(string extras, int size = 12)
    {
        if (size is not (10 or 11 or 12))
        {
            throw new ArgumentOutOfRangeException(nameof(size));
        }

        var names = extras.Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries)
            .Distinct(StringComparer.Ordinal).ToArray();
        if (names.Any(n => !Regex.IsMatch(n, @"\A[A-Za-z0-9][A-Za-z0-9._-]*\z")))
        {
            throw new ArgumentException(Messages.BadPackages);
        }

        using var reader = new StreamReader(typeof(Compiler).Assembly.GetManifestResourceStream("PackageCheck.tex")!);
        var packages = string.Join("\n", names.Select(name => "\\usepackage{" + name + "}"));
        return reader.ReadToEnd()
            .Replace("@@SIZE@@", size.ToString(CultureInfo.InvariantCulture))
            .Replace("@@PACKAGES@@", packages);
    }

    public async Task<string> CheckAsync(string extras, IProgress<string> progress, CancellationToken token)
    {
        var log = new StringBuilder();
        foreach (var size in new[] { 11, 10, 12 })
        {
            // Exercise the small math fonts used by tabular layouts and custom bullets.
            var sample = Sample(extras, size);
            using var verify = new Scratch();
            progress.Report(string.Format(Messages.CheckSize, size));
            log.AppendLine(await TypesetAsync(sample, verify.Dir, verify.Dir, token));
            await ReadPdfAsync(verify.Dir, log.ToString(), token);
        }

        return log.ToString();
    }

    public async Task<Preview> CompileAsync(string text, string? project, int page, CancellationToken token)
    {
        if (!Ready)
        {
            throw new InvalidOperationException(Messages.NeedBundle);
        }

        if (string.IsNullOrWhiteSpace(text))
        {
            throw new ArgumentException(Messages.Empty);
        }

        using var temp = new Scratch();
        var log = await TypesetAsync(text, project ?? temp.Dir, temp.Dir, token);
        var pdf = await ReadPdfAsync(temp.Dir, log, token);
        return await renderer.RasterizeAsync(pdf, log, page, temp.Dir, token);
    }

    public async Task<Preview> ChangePageAsync(Preview current, int page, CancellationToken token)
    {
        using var temp = new Scratch();
        await File.WriteAllBytesAsync(Path.Combine(temp.Dir, "texput.pdf"), current.Pdf, token);
        return await renderer.RasterizeAsync(current.Pdf, current.Log, page, temp.Dir, token);
    }

    private static async Task<byte[]> ReadPdfAsync(string dir, string log, CancellationToken token)
    {
        var path = Path.Combine(dir, "texput.pdf");
        if (File.Exists(path))
        {
            var data = await File.ReadAllBytesAsync(path, token);
            if (data.AsSpan().StartsWith("%PDF-"u8))
            {
                return data;
            }
        }

        throw new BuildException(Messages.NoPdf, log);
    }

    private Task<string> TypesetAsync(string text, string project, string dir, CancellationToken token)
    {
        if (!Ready)
        {
            throw new InvalidOperationException(Messages.NeedBundle);
        }

        if (!File.Exists(Engine))
        {
            throw new FileNotFoundException(Messages.MissingEngine);
        }

        Directory.CreateDirectory(Cache);
        var info = new ProcessStartInfo(Engine)
        {
            WorkingDirectory = project
        };
        info.Environment["TECTONIC_CACHE_DIR"] = Cache;
        info.Environment["TECTONIC_UNTRUSTED_MODE"] = "1";
        var args = info.ArgumentList;
        args.Add("--untrusted");
        args.Add("--color");
        args.Add("never");
        args.Add("--only-cached");
        args.Add("--bundle");
        args.Add(new Uri(Bundle + Path.DirectorySeparatorChar).AbsoluteUri);
        args.Add("--outdir");
        args.Add(dir);
        args.Add("--");
        args.Add("-");
        return runner.RunAsync(info, text, token);
    }

    private sealed class Scratch : IDisposable
    {
        public string Dir { get; } = Directory.CreateTempSubdirectory("LocalLeaf-").FullName;

        public void Dispose()
        {
            try
            {
                Directory.Delete(Dir, true);
            }
            catch (IOException)
            {
            }
            catch (UnauthorizedAccessException)
            {
            }
        }
    }
}
