using System.ComponentModel;
using System.Management.Automation;


namespace TerminalSessions.Cmdlets;

[Cmdlet(VerbsCommunications.Send, "TerminalMessage", DefaultParameterSetName = "BySessionInfo")]
[Alias("Send-WTSMessage", "sdtm")]
[OutputType(typeof(SendMessageResult))]
public sealed class SendTerminalMessage : PSCmdlet
{
    [Parameter(Mandatory = true, Position = 2)]
    [ValidateNotNullOrEmpty]
    [Alias("t")]
    public string Title { get; set; } = null!;

    [Parameter(Mandatory = true, Position = 3)]
    [ValidateNotNullOrEmpty]
    public string Body { get; set; } = null!;

    [Parameter]
    public MessageBoxType? Type { get; set; }

    [Parameter]
    [ValidateRange(1, 300)]
    [Alias("to")]
    public int? TimeoutSeconds { get; set; }

    [Parameter(Mandatory = true, ValueFromPipeline = true, ParameterSetName = "BySessionInfo")]
    public SessionInfo? SessionInfo { get; set; }

    [Parameter(Mandatory = true, Position = 0, ValueFromPipelineByPropertyName = true, ParameterSetName = "ByManual")]
    [ValidateNotNullOrEmpty]
    public string ComputerName { get; set; } = null!;

    [Parameter(Mandatory = true, Position = 1, ValueFromPipelineByPropertyName = true, ParameterSetName = "ByManual")]
    [ValidateRange(1, uint.MaxValue)]
    public uint SessionId { get; set; }

    private const int MaxConcurrentSends = 16;
    private readonly List<SessionInfo> _sessions = [];
    // Bound the number of child processes across invocations in this host.
    private static readonly SemaphoreSlim SendSlots = new(MaxConcurrentSends);
    private readonly CancellationTokenSource _stop = new();

    protected override void ProcessRecord()
    {
        _sessions.Add(SessionInfo ?? new SessionInfo
        {
            ComputerName = ComputerName,
            SessionId = SessionId
        });
    }

    protected override void EndProcessing()
    {
        string title = Title;
        string body = Body;
        bool wait = Type.HasValue || TimeoutSeconds.HasValue;
        MessageBoxType style = Type ?? MessageBoxType.BUTTON_OK;
        int timeout = TimeoutSeconds ?? (wait ? 60 : 0);

        CancellationToken stopping = _stop.Token;
        var pending = new List<Task<SendMessageResult>>();
        int next = 0;
        try
        {
            while (next < _sessions.Count || pending.Count > 0)
            {
                stopping.ThrowIfCancellationRequested();
                while (next < _sessions.Count && pending.Count < MaxConcurrentSends)
                {
                    SessionInfo session = _sessions[next++];
                    pending.Add(Task.Run(async () =>
                    {
                        await SendSlots.WaitAsync(stopping).ConfigureAwait(false);
                        try
                        {
                            stopping.ThrowIfCancellationRequested();
                            return Send(session, title, body, style, timeout, wait, stopping);
                        }
                        finally
                        {
                            SendSlots.Release();
                        }
                    }, stopping));
                }

                int completed = Task.WaitAny(pending.ToArray(), stopping);
                var send = pending[completed];
                pending.RemoveAt(completed);
                stopping.ThrowIfCancellationRequested();
                WriteObject(send.GetAwaiter().GetResult());
            }
        }
        catch (OperationCanceledException) when (stopping.IsCancellationRequested)
        {
        }
        finally
        {
            _stop.Cancel();
            // Wait for stopped workers to exit and release their slots.
            try
            {
                Task.WaitAll(pending.ToArray());
            }
            catch (AggregateException)
            {
                // Pending results are discarded during shutdown. WaitAll observes their exceptions.
            }
        }
    }

    protected override void StopProcessing() => _stop.Cancel();

    private SendMessageResult Send(SessionInfo session, string title, string body, MessageBoxType style, int timeout, bool wait, CancellationToken stopping)
    {
        var result = new SendMessageResult
        {
            ComputerName = session.ComputerName,
            SessionId = session.SessionId,
            UserName = session.UserName,
            DomainName = session.DomainName
        };

        try
        {
            MessageSendWorker.Send(result, title, body, style, timeout, wait, stopping);
        }
        catch (Win32Exception error)
        {
            result.Error = error.Message;
            result.NativeErrorCode = error.NativeErrorCode;
        }
        catch (Exception error) when (error is IOException or InvalidOperationException or UnauthorizedAccessException)
        {
            result.Error = error.Message;
        }

        return result;
    }
}
