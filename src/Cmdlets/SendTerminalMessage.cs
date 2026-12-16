using System.Collections;
using System.Management.Automation;
using System.Management.Automation.Runspaces;
using System.Threading.Tasks;
using TerminalSessions.Remoting;

namespace TerminalSessions.Cmdlets;

[Cmdlet(VerbsCommunications.Send, "TerminalMessage", DefaultParameterSetName = "BySessionInfo")]
[Alias("Send-WTSMessage", "sdtm")]
[OutputType(typeof(SendMessageResult))]
public sealed class SendTerminalMessage : WtsCmdlet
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

    [Parameter(Position = 0, ValueFromPipelineByPropertyName = true, ParameterSetName = "ByManual")]
    [ValidateNotNullOrEmpty]
    public string ComputerName { get; set; } = string.Empty;

    [Parameter(Mandatory = true, Position = 1, ValueFromPipelineByPropertyName = true, ParameterSetName = "ByManual")]
    [ValidateRange(1, uint.MaxValue)]
    public uint SessionId { get; set; }

    /// <summary>Sends through a temporary PowerShell remoting session that uses this credential.</summary>
    [Parameter]
    [Credential]
    [ValidateNotNull]
    public PSCredential? Credential { get; set; }

    /// <summary>The remoting endpoint for the temporary session that Credential opens.</summary>
    [Parameter]
    [ValidateNotNullOrEmpty]
    public string? ConfigurationName { get; set; }

    /// <summary>Sends through an existing PowerShell session supplied by the caller.</summary>
    [Parameter]
    [ValidateNotNull]
    public PSSession? Session { get; set; }

    /// <inheritdoc/>
    protected override PSCredential? RemoteCredential => Credential;
    /// <inheritdoc/>
    protected override PSSession? RemoteSession => Session;
    /// <inheritdoc/>
    protected override string? RemoteConfigurationName => ConfigurationName;

    private readonly List<SessionInfo> _sessions = [];

    protected override void ProcessRecord()
    {
        _sessions.Add(SessionInfo ?? new SessionInfo
        {
            ComputerName = string.IsNullOrEmpty(ComputerName) ? DefaultComputerName : ComputerName,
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
        CancellationToken StopToken = StopToken;

        // Each job returns the results for its recipients. A direct send is one recipient on its
        // own thread. A remote send is one request per computer that sends in parallel on the target.
        var jobs = new Queue<Func<SendMessageResult[]>>();
        if (IsRemote)
        {
            int remoteTimeout = timeout + RemoteWtsTarget.DefaultTimeoutSeconds;
            foreach (var group in _sessions.GroupBy(session => session.ComputerName, StringComparer.OrdinalIgnoreCase))
            {
                SessionInfo[] recipients = [.. group];
                RemoteWtsTarget target;
                try
                {
                    // Open sessions on the pipeline thread before any send starts.
                    target = GetRemoteTarget(group.Key);
                }
                catch (Exception error) when (error is not PipelineStoppedException)
                {
                    foreach (var recipient in recipients)
                        WriteObject(Failure(recipient, error));
                    continue;
                }

                var arguments = new Hashtable
                {
                    ["SessionId"] = recipients.Select(recipient => recipient.SessionId).ToArray(),
                    ["Title"] = title,
                    ["Body"] = body,
                    ["Style"] = (uint)style,
                    ["Timeout"] = timeout,
                    ["Wait"] = wait
                };
                jobs.Enqueue(() =>
                {
                    try
                    {
                        var records = target.Invoke("Message", arguments, remoteTimeout, StopToken);
                        if (records.Count != recipients.Length)
                            throw new InvalidOperationException($"{group.Key} returned {records.Count} results for {recipients.Length} recipients.");
                        return [.. recipients.Select((recipient, index) =>
                            Describe(recipient, RemoteWtsTarget.Rehydrate<SendMessageResult>(records[index])))];
                    }
                    catch (Exception error) when (error is not OperationCanceledException)
                    {
                        return [.. recipients.Select(recipient => Failure(recipient, error))];
                    }
                });
            }
        }
        else
        {
            foreach (var recipient in _sessions)
            {
                jobs.Enqueue(() => [Describe(recipient,
                    WtsEndpoint.SendMessage(recipient.ComputerName, recipient.SessionId, title, body, style, timeout, wait))]);
            }
        }

        var pending = new List<Task<SendMessageResult[]>>();
        try
        {
            while (jobs.Count > 0 || pending.Count > 0)
            {
                while (jobs.Count > 0 && pending.Count < WtsEndpoint.MaxConcurrentSends)
                {
                    var job = jobs.Dequeue();
                    // A blocked WTSSendMessage call cannot be cancelled. Dedicated background
                    // threads let a stopped pipeline return while those calls finish on their own.
                    pending.Add(Task.Factory.StartNew(job, CancellationToken.None, TaskCreationOptions.LongRunning, TaskScheduler.Default));
                }

                int completed = Task.WaitAny([.. pending], StopToken);
                var send = pending[completed];
                pending.RemoveAt(completed);
                WriteObject(send.GetAwaiter().GetResult(), true);
            }
        }
        catch (OperationCanceledException) when (StopToken.IsCancellationRequested)
        {
            throw new PipelineStoppedException();
        }
    }

    private static SendMessageResult Describe(SessionInfo recipient, SendMessageResult result)
    {
        // Keep the computer name the caller used and the user details from the input.
        result.ComputerName = recipient.ComputerName;
        result.SessionId = recipient.SessionId;
        result.UserName = recipient.UserName;
        result.DomainName = recipient.DomainName;
        return result;
    }

    private static SendMessageResult Failure(SessionInfo recipient, Exception error) => Describe(recipient, new SendMessageResult
    {
        Error = error.Message,
        NativeErrorCode = error is System.ComponentModel.Win32Exception win32 ? win32.NativeErrorCode : null
    });
}
