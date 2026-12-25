namespace LocalLeaf.Core;

public static class AtomicFile
{
    public static void Save(string output, byte[] data, string extension)
    {
        if (!output.EndsWith(extension, StringComparison.OrdinalIgnoreCase))
        {
            throw new ArgumentException(string.Format(Messages.FileExtension, extension));
        }

        var staging = Path.Combine(Path.GetDirectoryName(output)!, $".localleaf-{Guid.NewGuid():N}.tmp");
        try
        {
            File.WriteAllBytes(staging, data);
            File.Move(staging, output, true);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            throw new IOException(Messages.SaveFailed, ex);
        }
        finally
        {
            try
            {
                File.Delete(staging);
            }
            catch (IOException)
            {
            }
        }
    }
}
