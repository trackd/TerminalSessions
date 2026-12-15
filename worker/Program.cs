using System.ComponentModel;
using System.Text;
using TerminalSessions;

using var input = new StreamReader(Console.OpenStandardInput(), Encoding.UTF8);
string? encodedRequest = input.ReadLine();
if (encodedRequest is null)
    return;

using var request = new BinaryReader(new MemoryStream(Convert.FromBase64String(encodedRequest)));
using var response = new BinaryWriter(Console.OpenStandardOutput());

string computerName = request.ReadString();
uint sessionId = request.ReadUInt32();
string title = request.ReadString();
string body = request.ReadString();
var style = (MessageBoxType)request.ReadUInt32();
int timeout = request.ReadInt32();
bool wait = request.ReadBoolean();

try
{
    var reply = WtsNative.SendMessageOrThrow(computerName, sessionId, title, body, style, timeout, wait);
    response.Write(true);
    response.Write((int)reply);
}
catch (Win32Exception error)
{
    response.Write(false);
    response.Write(error.NativeErrorCode);
    response.Write(error.Message);
}
