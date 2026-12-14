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
    [ValidateRange(0, int.MaxValue)]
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
    private readonly TaskCompletionSource<bool> _stopped = new();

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

        var pending = new List<Task> { _stopped.Task };
        int next = 0;
        try
        {
            while (!_stopped.Task.IsCompleted)
            {
                while (next < _sessions.Count && pending.Count <= MaxConcurrentSends && !_stopped.Task.IsCompleted)
                {
                    SessionInfo session = _sessions[next++];
                    pending.Add(Task.Run(() => Send(session, title, body, style, timeout, wait)));
                }

                if (pending.Count == 1)
                    break;

                int completed = Task.WaitAny(pending.ToArray());
                if (_stopped.Task.IsCompleted)
                    break;

                var send = (Task<SendMessageResult>)pending[completed];
                pending.RemoveAt(completed);
                SendMessageResult result = send.GetAwaiter().GetResult();
                WriteObject(result);
            }
        }
        finally
        {
            _stopped.TrySetResult(true);
        }
    }

    protected override void StopProcessing()
    {
        _stopped.TrySetResult(true);
    }

    private SendMessageResult Send(SessionInfo session, string title, string body, MessageBoxType style, int timeout, bool wait)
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
            if (!_stopped.Task.IsCompleted)
            {
                result.Response = WtsNative.SendMessage(server, session.SessionId, title, body, style, timeout, wait);
                result.Success = true;
            }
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
