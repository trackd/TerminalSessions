using System.Diagnostics;
using System.IO;
using System.Text;

namespace TerminalSessions.Cmdlets;

internal static class MessageSendWorker
{
    internal const string ExecutableName = "TerminalSessions.MessageWorker.exe";

    internal static void Send(SendMessageResult result, string title, string body, MessageBoxType style,
        int timeout, bool wait, CancellationToken stopping)
    {
        stopping.ThrowIfCancellationRequested();
        string workerPath = Path.Combine(Path.GetDirectoryName(typeof(MessageSendWorker).Assembly.Location)!, ExecutableName);
        var startInfo = new ProcessStartInfo(workerPath)
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardInput = true,
            RedirectStandardOutput = true
        };

        using var worker = Process.Start(startInfo)
            ?? throw new InvalidOperationException("The terminal message worker could not start.");
        using var cancellation = stopping.Register(() => StopProcess(worker));
        try
        {
            using var requestData = new MemoryStream();
            using (var request = new BinaryWriter(requestData, Encoding.UTF8, leaveOpen: true))
            {
                request.Write(result.ComputerName);
                request.Write(result.SessionId);
                request.Write(title);
                request.Write(body);
                request.Write((uint)style);
                request.Write(timeout);
                request.Write(wait);
            }

            worker.StandardInput.WriteLine(Convert.ToBase64String(requestData.ToArray()));
            worker.StandardInput.Flush();
            using var response = new BinaryReader(worker.StandardOutput.BaseStream);
            bool success = response.ReadBoolean();
            int status = response.ReadInt32();
            if (success)
                result.Response = (MessageBoxResult)status;
            else
            {
                result.NativeErrorCode = status;
                result.Error = response.ReadString();
            }

            worker.WaitForExit();
            stopping.ThrowIfCancellationRequested();
            result.Success = success;
        }
        catch (IOException error)
        {
            stopping.ThrowIfCancellationRequested();
            throw new IOException("The terminal message worker exited without returning a result.", error);
        }
        finally
        {
            StopProcess(worker);
            worker.WaitForExit();
        }
    }

    private static void StopProcess(Process worker)
    {
        try
        {
            if (!worker.HasExited)
                worker.Kill();
        }
        catch (InvalidOperationException) when (worker.HasExited)
        {
            // The worker exited between HasExited and Kill.
        }
        catch (System.ComponentModel.Win32Exception) when (worker.HasExited)
        {
        }
    }
}
