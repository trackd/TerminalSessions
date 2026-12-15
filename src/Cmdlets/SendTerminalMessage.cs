using System.ComponentModel;
using System.Management.Automation;
using TerminalSessions.Native;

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
    // Native WTS calls already in flight have to finish on their own.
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
            // Keep ownership of any native calls until their workers close the handles.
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

        IntPtr server = IntPtr.Zero;
        try
        {
            server = WtsNative.WTSOpenServerEx(session.ComputerName);
            stopping.ThrowIfCancellationRequested();
            result.Response = WtsNative.SendMessage(server, session.SessionId, title, body, style, timeout, wait);
            result.Success = true;
        }
        catch (Win32Exception error)
        {
            result.Error = error.Message;
            result.NativeErrorCode = error.NativeErrorCode;
        }
        finally
        {
            if (server != IntPtr.Zero)
                WtsNative.WTSCloseServer(server);
        }

        return result;
    }
}
