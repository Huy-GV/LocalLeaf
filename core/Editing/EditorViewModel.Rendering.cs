namespace LocalLeaf.Core;

public sealed partial class EditorViewModel
{
    // LaTeX whitespace and the directory used for relative inputs both affect the PDF.
    private sealed record RenderInput(string Text, string? Directory);

    private RenderInput Current => new(Text, Path.GetDirectoryName(source));
    private RenderInput? rendered;
    private CancellationTokenSource? running;
    private bool checking;
    private bool pending;
    private bool automaticRenderRunning;
    private string log = "";

    public Preview? Preview
    {
        get; private set;
    }
    public bool IsIdle => running == null;
    public bool HasPreview => Preview != null;
    public bool NoPreview => !HasPreview;
    public bool Stale => Current != rendered;
    public bool ShowStale => HasPreview && Stale;
    public string? ErrorLog
    {
        get; private set;
    }
    public bool HasLog => log.Length > 0;
    public bool ShowSetup
    {
        get; private set;
    }
    public string ExtraPackages { get; set; } = "";
    public string SetupNote => compiler.Ready ? Messages.CheckHelp : Messages.MissingBundleHelp;
    public string RenderLabel => IsIdle ? Messages.Render : Messages.Cancel;
    public string PageLabel => Preview == null ? Messages.Preview : string.Format(Messages.PageLabel, Preview.Page, Preview.Pages);
    private bool ShouldRender => AutoRender && Stale && compiler.Ready && !string.IsNullOrWhiteSpace(Text);

    private void CancelScheduledRender()
    {
        renderTimer.Cancel();
        pending = false;
    }

    private void OnRenderDue()
    {
        if (closing || !ShouldRender)
        {
            return;
        }

        if (IsIdle)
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
        if (running != null)
        {
            running.Cancel();
        }
        else if (!compiler.Ready)
        {
            ShowSetup = true;
            Message(Messages.BundleHelp);
        }
        else if (string.IsNullOrWhiteSpace(Text))
        {
            Message(Messages.Empty);
        }
        else
        {
            _ = ExecuteAsync();
        }
    }

    private async Task ExecuteAsync(bool check = false, int page = 0, bool automatic = false)
    {
        using var job = new CancellationTokenSource();
        running = job;
        checking = check;
        automaticRenderRunning = automatic;
        var input = Current;
        Message(check ? Messages.Checking : page == 0 ? Messages.Rendering : Messages.Loading);
        try
        {
            if (check)
            {
                var progress = new Progress<string>(text =>
                {
                    if (running == job)
                    {
                        Message(text);
                    }
                });
                var result = await compiler.CheckAsync(ExtraPackages, progress, job.Token);
                job.Token.ThrowIfCancellationRequested();
                log = result;
                ShowSetup = false;
                pending = !renderTimer.IsPending && ShouldRender;
                Message(Messages.CheckPassed);
            }
            else
            {
                var next = page == 0
                    ? await compiler.CompileAsync(input.Text, input.Directory, Preview?.Page ?? 1, job.Token)
                    : await compiler.ChangePageAsync(Preview!, page, job.Token);
                job.Token.ThrowIfCancellationRequested();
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
            if (!job.IsCancellationRequested)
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
            running = null;
            checking = false;
            automaticRenderRunning = false;
            Notify();
        }

        if (closing)
        {
            CloseReady?.Invoke();
        }
        else if (pending && ShouldRender)
        {
            StartAutomaticRender();
        }
    }
}
