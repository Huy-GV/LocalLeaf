namespace LocalLeaf.Core;

public interface IDocumentFiles
{
    string Read(string path);
    void Save(string path, byte[] content, string extension);
}

public sealed class DocumentFiles : IDocumentFiles
{
    public string Read(string path) => File.ReadAllText(path);

    public void Save(string path, byte[] content, string extension) => AtomicFile.Save(path, content, extension);
}
