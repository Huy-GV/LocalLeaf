using System.ComponentModel;
using System.Text;

namespace LocalLeaf.Core;

public sealed partial class EditorViewModel : INotifyPropertyChanged
{
    private readonly ICompiler compiler;
    private readonly ISessionStore drafts;
    private readonly IEditorDialogs dialogs;
    private readonly TimeSpan delay;
    private readonly List<EditorCommand> commands = [];
    private CancellationTokenSource? idle;
    private string? source;
    private string? original = "";
    private bool sessionActive;
    private bool closing;
    private bool autoRender;

    public EditorViewModel(ICompiler compiler, ISessionStore drafts, IEditorDialogs dialogs, DeskSettings settings)
    {
        this.compiler = compiler;
        this.drafts = drafts;
        this.dialogs = dialogs;
        delay = TimeSpan.FromMilliseconds(settings.IdleDelayMs);
        autoRender = settings.AutoRender;
        ShowSetup = !compiler.Ready;
        Status = ShowSetup ? Messages.NeedBundle : Messages.Opening;
        Open = Command(() => Choose(null));
        OpenDraft = Command(() => Choose(drafts.Folder));
        SaveSource = Command(() => WriteSource(), () => !IsEmpty);
        Export = Command(SavePdf, () => HasPreview && !Stale);
        ToggleSetup = Command(() =>
        {
            ShowSetup = !ShowSetup;
            Notify();
        });
        Prepare = Command(() => _ = ExecuteAsync(check: true));
        Render = Command(RenderOrCancel, allowBusy: true);
        Previous = Command(() => _ = ExecuteAsync(page: Preview!.Page - 1), () => Preview?.Page > 1);
        Next = Command(() => _ = ExecuteAsync(page: Preview!.Page + 1), () => Preview?.Page < Preview?.Pages);
        ShowLog = Command(() => dialogs.ShowLog(log), () => HasLog, allowBusy: true);
    }

    public event PropertyChangedEventHandler? PropertyChanged;
    public event Action? DocumentLoaded;
    public event Action? CloseReady;

    public EditorCommand Open
    {
        get;
    }
    public EditorCommand OpenDraft
    {
        get;
    }
    public EditorCommand SaveSource
    {
        get;
    }
    public EditorCommand Export
    {
        get;
    }
    public EditorCommand ToggleSetup
    {
        get;
    }
    public EditorCommand Prepare
    {
        get;
    }
    public EditorCommand Render
    {
        get;
    }
    public EditorCommand Previous
    {
        get;
    }
    public EditorCommand Next
    {
        get;
    }
    public EditorCommand ShowLog
    {
        get;
    }
    public string Text { get; private set; } = "";
    public int Caret
    {
        get; set;
    }
    public bool IsEmpty => Text.Length == 0;
    public string FileHint => source ?? Messages.Unsaved;
    public string FileLabel => Text == original ? FileName : string.Format(Messages.Modified, FileName);
    private string FileName => Path.GetFileName(source) ?? Messages.Untitled;
    public string Status
    {
        get; private set;
    }
    public bool HasError
    {
        get; private set;
    }
    public string DraftStatus { get; private set; } = "";
    public string? DraftError
    {
        get; private set;
    }
    public string DraftHint => DraftError ?? drafts.FileName;
    public bool DraftFailed => DraftError != null;
    public string DraftHelp => string.Format(Messages.DraftHelp, drafts.Folder);
    public string RenderHint => string.Format(Messages.RenderHint, delay.TotalSeconds);
    private Session Snapshot => new(Text, source, Text != original, AutoRender, Caret);

    public bool AutoRender
    {
        get => autoRender;
        set
        {
            if (value == autoRender || closing)
            {
                return;
            }

            autoRender = value;
            Schedule();
        }
    }

    private EditorCommand Command(Action action, Func<bool>? canExecute = null, bool allowBusy = false)
    {
        var command = new EditorCommand(action, () => !closing && (allowBusy || IsIdle) && (canExecute?.Invoke() ?? true));
        commands.Add(command);
        return command;
    }

    private void Notify()
    {
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(null));
        foreach (var command in commands)
        {
            command.Refresh();
        }
    }

    private void Message(string text, bool error = false)
    {
        Status = text;
        HasError = error;
        Notify();
    }

    public void Initialize(string? startupFile)
    {
        if (startupFile != null)
        {
            LoadFile(startupFile);
            if (sessionActive)
            {
                return;
            }
        }

        try
        {
            if (drafts.Read() is not { } state)
            {
                return;
            }

            // Keep the recovered text even when the project has moved.
            var path = state.Source;
            if (path != null && (!Path.IsPathFullyQualified(path) || path.StartsWith(@"\\") ||
                !path.EndsWith(".tex", StringComparison.OrdinalIgnoreCase) || !Directory.Exists(Path.GetDirectoryName(path))))
            {
                path = null;
            }

            autoRender = state.AutoRender;
            SetDocument(state.Text, path, state.Modified || path != state.Source, state.Caret);
            Schedule();
            Message(Messages.SessionRestored);
        }
        catch (Exception ex)
        {
            Message(string.Format(Messages.RestoreFailed, ex.Message), true);
        }
    }

    private void SetDocument(string text, string? path, bool modified, int caret)
    {
        sessionActive = true;
        Text = text;
        source = path;
        original = modified ? null : text;
        Caret = Math.Clamp(caret, 0, text.Length);
        Preview = null;
        rendered = null;
        log = "";
        ErrorLog = null;
        DocumentLoaded?.Invoke();
    }

    public void Edit(string text)
    {
        if (closing || Text == text)
        {
            return;
        }

        sessionActive = true;
        Text = text;
        ErrorLog = null;
        if (!checking)
        {
            running?.Cancel();
        }

        if (!Stale && Preview != null)
        {
            log = Preview.Log;
        }

        Schedule();
    }

    private void Schedule()
    {
        StopDelay();
        skipAutomatic = false;
        var save = sessionActive && !drafts.Matches(Snapshot);
        if (sessionActive)
        {
            DraftStatus = save ? Messages.Soon : Messages.SavedSession;
            DraftError = null;
        }

        if (save || ShouldRender)
        {
            idle = new CancellationTokenSource();
            _ = OnIdleAsync(idle.Token);
        }

        Message(CurrentStatus());
    }

    private string CurrentStatus()
    {
        if (!Stale)
        {
            return Messages.Current;
        }

        if (!compiler.Ready)
        {
            return Messages.NeedBundle;
        }

        if (string.IsNullOrWhiteSpace(Text))
        {
            return Messages.Ready;
        }

        return AutoRender ? Messages.Waiting : Messages.Manual;
    }

    private void StopDelay()
    {
        pending = false;
        idle?.Cancel();
        idle?.Dispose();
        idle = null;
    }

    private async Task OnIdleAsync(CancellationToken token)
    {
        try
        {
            await Task.Delay(delay, token);
        }
        catch (OperationCanceledException)
        {
            return;
        }

        if (token.IsCancellationRequested || closing)
        {
            return;
        }

        StopDelay();
        if (sessionActive)
        {
            SaveDraft();
            Notify();
        }

        if (ShouldRender && !skipAutomatic)
        {
            if (IsIdle)
            {
                RenderOrCancel();
            }
            else
            {
                pending = true;
            }
        }
    }

    private bool SaveDraft()
    {
        try
        {
            drafts.Save(Snapshot);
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
    }

    public bool IsClosing => closing;

    public bool TryClose()
    {
        if (!closing)
        {
            StopDelay();
            if (sessionActive && !SaveDraft() && !dialogs.ConfirmLoss(DraftError!))
            {
                Notify();
                return false;
            }

            closing = true;
            running?.Cancel();
        }

        return IsIdle;
    }

    private void Choose(string? folder)
    {
        try
        {
            if (dialogs.Open(folder) is { } path)
            {
                LoadFile(path);
            }
        }
        catch (Exception ex)
        {
            Message(ex.Message, true);
        }
    }

    public void LoadFile(string path)
    {
        if (!IsIdle || closing)
        {
            return;
        }

        try
        {
            if (!path.EndsWith(".tex", StringComparison.OrdinalIgnoreCase))
            {
                throw new ArgumentException(Messages.ChooseTex);
            }

            var text = File.ReadAllText(path);
            if (Text != original)
            {
                var choice = dialogs.ConfirmReplace();
                if (choice == ReplaceChoice.Cancel || (choice == ReplaceChoice.Save && !WriteSource()))
                {
                    return;
                }
            }

            StopDelay();
            SetDocument(text, Path.GetFullPath(path), false, 0);
            SaveDraft();
            Message(compiler.Ready ? Messages.Ready : Messages.NeedBundle);
            if (ShouldRender)
            {
                RenderOrCancel();
            }
        }
        catch (Exception ex)
        {
            Message(ex.Message, true);
        }
    }

    private bool WriteSource()
    {
        try
        {
            if (dialogs.Destination(source, false) is not { } path)
            {
                return false;
            }

            AtomicFile.Save(path, Encoding.UTF8.GetBytes(Text), ".tex");
            source = path;
            original = Text;
            SaveDraft();
            Schedule();
            Message(string.Format(Messages.SourceSaved, source));
            return true;
        }
        catch (Exception ex)
        {
            Message(ex.Message, true);
            return false;
        }
    }

    private void SavePdf()
    {
        try
        {
            var pdf = Preview!.Pdf;
            if (dialogs.Destination(source, true) is { } path)
            {
                AtomicFile.Save(path, pdf, ".pdf");
                Message(string.Format(Messages.PdfSaved, path));
            }
        }
        catch (Exception ex)
        {
            Message(ex.Message, true);
        }
    }
}
