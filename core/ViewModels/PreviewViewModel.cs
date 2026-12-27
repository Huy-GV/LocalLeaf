namespace LocalLeaf.Core;

public sealed class PreviewViewModel : ViewModelBase
{
    private readonly DocumentState document;
    private readonly ICompiler compiler;
    private readonly OperationsViewModel operationsViewModel;
    private readonly Debouncer renderTimer = new();

    // LaTeX whitespace and the directory used for relative inputs both affect the PDF.
    private sealed record RenderInput(string Text, string? Directory);

    private RenderInput Current => new(document.Text, Path.GetDirectoryName(document.Source));
    private RenderInput? rendered;
    private bool checking;
    private CancellationToken activeCheck;
    private bool pending;
    private bool automaticRenderRunning;
    private string log = "";

    public Preview? Preview
    {
        get;
        private set
        {
            if (SetProperty(ref field, value))
            {
                Changed(nameof(HasPreview));
                Changed(nameof(NoPreview));
                Changed(nameof(PageLabel));
            }
        }
    }
    public bool HasPreview => Preview != null;
    public bool NoPreview => !HasPreview;
    public bool Stale => Current != rendered;
    public bool ShowStale => HasPreview && Stale;
    public string? ErrorLog
    {
        get;
        private set => SetProperty(ref field, value);
    }
    public bool HasLog => log.Length > 0;
    public bool ShowSetup
    {
        get;
        private set => SetProperty(ref field, value);
    }
    public string ExtraPackages { get; set; } = "";
    public string SetupNote => compiler.Ready ? Messages.CheckHelp : Messages.MissingBundleHelp;
    public string RenderLabel => operationsViewModel.IsIdle ? Messages.Render : Messages.Cancel;
    public string PageLabel => Preview == null ? Messages.Preview : string.Format(Messages.PageLabel, Preview.Page, Preview.Pages);
    private bool ShouldRender => document.AutoRender && Stale && compiler.Ready && !string.IsNullOrWhiteSpace(document.Text);

    public PreviewViewModel(DocumentState document, OperationsViewModel operationsViewModel, ICompiler compiler, IEditorDialogs dialogs)
    {
        this.document = document;
        this.compiler = compiler;
        this.operationsViewModel = operationsViewModel;
        operationsViewModel.Completed += ResumePending;
        operationsViewModel.PropertyChanged += (_, _) => Changed(nameof(RenderLabel));
        ShowSetup = !compiler.Ready;
        ToggleSetup = operationsViewModel.Command(() => ShowSetup = !ShowSetup);
        Prepare = operationsViewModel.Command(() => _ = ExecuteAsync(check: true));
        Render = operationsViewModel.Command(RenderOrCancel, allowBusy: true);
        Previous = operationsViewModel.Command(() => _ = ExecuteAsync(page: Preview!.Page - 1), () => Preview?.Page > 1);
        Next = operationsViewModel.Command(() => _ = ExecuteAsync(page: Preview!.Page + 1), () => Preview?.Page < Preview?.Pages);
        ShowLog = operationsViewModel.Command(() => dialogs.ShowLog(log), () => HasLog, allowBusy: true);
    }

    public event Action<string, bool>? StatusChanged;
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

    internal void HideSetup()
    {
        ShowSetup = false;
    }

    private void Message(string text, bool error = false)
    {
        Refresh();
        StatusChanged?.Invoke(text, error);
    }

    private void Refresh()
    {
        Changed(nameof(ShowStale));
        Changed(nameof(Stale));
        Changed(nameof(HasLog));
        operationsViewModel.RefreshCommands();
    }

    internal void Reset()
    {
        CancelScheduledRender();
        Preview = null;
        rendered = null;
        log = "";
        ErrorLog = null;
        Refresh();
    }

    internal void DelayChanged()
    {
        if (!document.AutoRender && automaticRenderRunning)
        {
            operationsViewModel.Cancel();
        }

        ScheduleRender();
    }

    internal void Edited()
    {
        ErrorLog = null;
        if (!checking)
        {
            operationsViewModel.Cancel();
        }

        if (!Stale && Preview != null)
        {
            log = Preview.Log;
        }
    }

    internal void RenderOnOpen()
    {
        Message(compiler.Ready ? Messages.Ready : Messages.NeedBundle);
        if (ShouldRender)
        {
            StartAutomaticRender();
        }
    }

    private void ResumePending()
    {
        if (pending && ShouldRender)
        {
            StartAutomaticRender();
        }
    }

    internal void ScheduleRender()
    {
        CancelScheduledRender();
        var canSchedule = operationsViewModel.IsIdle || operationsViewModel.Cancelling;
        if (ShouldRender && (checking || canSchedule))
        {
            renderTimer.Schedule(TimeSpan.FromSeconds(document.RenderDelaySeconds), OnRenderDue);
        }

        if (canSchedule)
        {
            Message(CurrentStatus());
        }
        else
        {
            Refresh();
        }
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

        if (string.IsNullOrWhiteSpace(document.Text))
        {
            return Messages.Ready;
        }

        return document.AutoRender ? Messages.Waiting : Messages.Manual;
    }

    internal void CancelScheduledRender()
    {
        renderTimer.Cancel();
        pending = false;
    }

    private void OnRenderDue()
    {
        if (operationsViewModel.IsClosing || !ShouldRender)
        {
            return;
        }

        if (operationsViewModel.IsIdle)
        {
            StartAutomaticRender();
        }
        else
        {
            pending = true;
        }
    }

    private void StartAutomaticRender()
    {
        pending = false;
        _ = ExecuteAsync(automatic: true);
    }

    private void RenderOrCancel()
    {
        // A manual render consumes the queued render, but leaves the draft timer running.
        CancelScheduledRender();
        if (!operationsViewModel.IsIdle)
        {
            operationsViewModel.Cancel();
        }
        else if (!compiler.Ready)
        {
            ShowSetup = true;
            Message(Messages.BundleHelp);
        }
        else if (string.IsNullOrWhiteSpace(document.Text))
        {
            Message(Messages.Empty);
        }
        else
        {
            _ = ExecuteAsync();
        }
    }

    private Task ExecuteAsync(bool check = false, int page = 0, bool automatic = false)
        => operationsViewModel.RunAsync(token => RenderAsync(check, page, automatic, token));

    private async Task RenderAsync(bool check, int page, bool automatic, CancellationToken token)
    {
        checking = check;
        activeCheck = token;
        automaticRenderRunning = automatic;
        var input = Current;
        Message(check ? Messages.Checking : page == 0 ? Messages.Rendering : Messages.Loading);
        try
        {
            if (check)
            {
                var progress = new Progress<string>(text =>
                {
                    if (checking && !token.IsCancellationRequested && activeCheck == token)
                    {
                        Message(text);
                    }
                });
                var result = await compiler.CheckAsync(ExtraPackages, progress, token);
                token.ThrowIfCancellationRequested();
                log = result;
                ShowSetup = false;
                pending = !renderTimer.IsPending && ShouldRender;
                Message(Messages.CheckPassed);
            }
            else
            {
                var next = page == 0
                    ? await compiler.CompileAsync(input.Text, input.Directory, Preview?.Page ?? 1, token)
                    : await compiler.ChangePageAsync(Preview!, page, token);
                token.ThrowIfCancellationRequested();
                if (page == 0)
                {
                    ErrorLog = null;
                    rendered = input;
                }

                Preview = next;
                log = next.Log;
                Message(Stale ? Messages.OldPreview : next.Pages == 1 ? Messages.OnePage :
                    string.Format(Messages.MultiplePages, next.Pages));
            }
        }
        catch (OperationCanceledException)
        {
            if (input == Current && (Stale || check || page != 0))
            {
                Message(Messages.Cancelled);
            }
        }
        catch (Exception ex)
        {
            if (!token.IsCancellationRequested)
            {
                log = ex is BuildException build ? build.Log : ex.Message;
                if (!check && page == 0)
                {
                    if (input == rendered)
                    {
                        rendered = null;
                    }

                    ErrorLog = log;
                }

                Message(ex.Message, true);
            }
        }
        finally
        {
            checking = false;
            automaticRenderRunning = false;
            Refresh();
        }
    }
}
