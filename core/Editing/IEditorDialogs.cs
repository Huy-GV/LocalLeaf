namespace LocalLeaf.Core;

public enum ReplaceChoice
{
    Save,
    Discard,
    Cancel
}

public interface IEditorDialogs
{
    string? Open(string? draftFolder);
    string? Destination(string? source, bool pdf);
    ReplaceChoice ConfirmReplace();
    bool ConfirmLoss(string error);
    void ShowLog(string log);
}
