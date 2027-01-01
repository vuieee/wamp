using System.IO;
using System.IO.Pipes;
using System.Security.Principal;
using System.Text;

namespace Wamp.Services;

/// <summary>
/// Ensures a single running wamp instance per user session and forwards
/// file/folder arguments opened from Windows Explorer via a named pipe.
/// </summary>
public sealed class SingleInstanceService : IDisposable
{
    private readonly string _pipeName;
    private readonly Mutex _mutex;
    private readonly bool _isPrimary;
    private CancellationTokenSource? _cts;

    public event Action<string[]>? ArgsReceived;

    public bool IsPrimary => _isPrimary;

    public SingleInstanceService()
    {
        string sid = WindowsIdentity.GetCurrent().User?.Value ?? Environment.UserName;
        string safeId = sid.Replace('\\', '_').Replace(':', '_');
        _pipeName = $"wamp-ipc-{safeId}";
        _mutex = new Mutex(initiallyOwned: true, name: $@"Local\wamp-single-{safeId}", out _isPrimary);
    }

    public bool TryForwardArgsToPrimary(string[] args)
    {
        try
        {
            using var client = new NamedPipeClientStream(".", _pipeName, PipeDirection.Out);
            client.Connect(timeout: 1200);
            using var writer = new StreamWriter(client, Encoding.UTF8, leaveOpen: false);
            writer.WriteLine(args.Length.ToString());
            foreach (string arg in args)
            {
                writer.WriteLine(arg);
            }
            writer.Flush();
            return true;
        }
        catch
        {
            return false;
        }
    }

    public void StartListening()
    {
        if (!_isPrimary || _cts is not null) return;
        _cts = new CancellationTokenSource();
        var token = _cts.Token;

        _ = Task.Run(async () =>
        {
            while (!token.IsCancellationRequested)
            {
                try
                {
                    await using var server = new NamedPipeServerStream(
                        _pipeName,
                        PipeDirection.In,
                        maxNumberOfServerInstances: 1,
                        PipeTransmissionMode.Byte,
                        PipeOptions.Asynchronous);

                    await server.WaitForConnectionAsync(token);

                    using var reader = new StreamReader(server, Encoding.UTF8, leaveOpen: true);
                    string? countLine = await reader.ReadLineAsync(token);
                    if (int.TryParse(countLine, out int count) && count >= 0 && count <= 512)
                    {
                        var received = new List<string>(count);
                        for (int i = 0; i < count; i++)
                        {
                            string? line = await reader.ReadLineAsync(token);
                            if (!string.IsNullOrEmpty(line))
                            {
                                received.Add(line);
                            }
                        }
                        ArgsReceived?.Invoke([.. received]);
                    }
                }
                catch (OperationCanceledException)
                {
                    break;
                }
                catch
                {
                    try { await Task.Delay(100, token); } catch { break; }
                }
            }
        }, token);
    }

    public void Dispose()
    {
        if (_cts is not null)
        {
            _cts.Cancel();
            _cts.Dispose();
            _cts = null;
        }

        if (_isPrimary)
        {
            try { _mutex.ReleaseMutex(); } catch { }
        }
        _mutex.Dispose();
    }
}
