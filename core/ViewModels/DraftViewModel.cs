namespace LocalLeaf.Core;

public sealed class DraftViewModel(ISessionStore drafts, DeskSettings settings) : ViewModelBase
{
    private readonly Debouncer autosave = new();
    private readonly TimeSpan autosaveDelay = TimeSpan.FromMilliseconds(settings.AutosaveDelayMs);

    internal string Folder => drafts.Folder;
    internal Session? Read() => drafts.Read();
    internal void Cancel() => autosave.Cancel();

    public string DraftStatus { get; private set; } = "";
    public string? DraftError
    {
        get; private set;
    }
    public string DraftHint => DraftError ?? drafts.FileName;
    public bool DraftFailed => DraftError != null;
    public string DraftHelp => string.Format(Messages.DraftHelp, drafts.Folder);

    private void Notify()
    {
        Changed(nameof(DraftStatus));
        Changed(nameof(DraftError));
        Changed(nameof(DraftHint));
        Changed(nameof(DraftFailed));
    }

    internal void Schedule(Func<Session> snapshot)
    {
        autosave.Cancel();
        DraftError = null;
        if (drafts.Matches(snapshot()))
        {
            DraftStatus = Messages.SavedSession;
        }
        else
        {
            DraftStatus = Messages.Soon;
            autosave.Schedule(autosaveDelay, () => Save(snapshot()));
        }

        Notify();
    }

    internal bool Save(Session snapshot)
    {
        try
        {
            autosave.Cancel();
            drafts.Save(snapshot);
            DraftStatus = string.Format(Messages.SavedAt, DateTime.Now);
            DraftError = null;
            return true;
        }
        catch (Exception ex)
        {
            DraftStatus = Messages.SessionError;
            DraftError = ex.Message;
            return false;
        }
        finally
        {
            Notify();
        }
    }
}
