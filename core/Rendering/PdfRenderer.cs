using System.Diagnostics;
using System.Globalization;
using System.Text.RegularExpressions;

namespace LocalLeaf.Core;

internal sealed class PdfRenderer(string home, DeskSettings settings, ProcessRunner runner)
{
    public async Task<Preview> RasterizeAsync(byte[] pdf, string log, int page, string dir, CancellationToken token)
    {
        async Task<string> RunPopplerAsync(string name, params string[] args)
        {
            var path = Path.Combine(home, "poppler", name + ".exe");
            if (!File.Exists(path))
            {
                throw new FileNotFoundException(string.Format(Messages.MissingPoppler, name));
            }

            var info = new ProcessStartInfo(path)
            {
                WorkingDirectory = dir
            };
            foreach (var arg in args)
            {
                info.ArgumentList.Add(arg);
            }

            info.Environment["LC_ALL"] = "C";
            return await runner.RunAsync(info, null, token);
        }

        var metadata = await RunPopplerAsync("pdfinfo", "texput.pdf");
        if (!int.TryParse(Regex.Match(metadata, @"(?m)^Pages:\s+(\d+)").Groups[1].Value, out var count) || count < 1)
        {
            throw new BuildException(Messages.BadPages, metadata);
        }

        page = Math.Clamp(page, 1, count);
        var n = page.ToString(CultureInfo.InvariantCulture);
        if (page > 1)
        {
            metadata = await RunPopplerAsync("pdfinfo", "-f", n, "-l", n, "texput.pdf");
        }

        var dimensions = Regex.Match(metadata, @"(?m)^Page\s*(?:\d+\s+)?size:\s+([\d.]+) x ([\d.]+)");
        var rotated = Regex.IsMatch(metadata, @"(?m)^Page\s*(?:\d+\s+)?rot:\s+(90|270)\b");
        var points = dimensions.Groups[rotated ? 2 : 1].Value;
        var width = double.TryParse(points, CultureInfo.InvariantCulture, out var w) && w > 0 ? w * 96 / 72 : 794;
        await RunPopplerAsync("pdftoppm", "-f", n, "-l", n, "-singlefile", "-scale-to",
            settings.PreviewPixels.ToString(CultureInfo.InvariantCulture), "-png", "texput.pdf", "view");
        var png = await File.ReadAllBytesAsync(Path.Combine(dir, "view.png"), token);
        return new Preview(pdf, log, count, page, png, width);
    }
}
