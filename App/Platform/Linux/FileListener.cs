using System.IO;
using System.Net.Sockets;
using System.Text;
using System.Threading;
using ValveResourceFormat.UI.Base;

namespace ValveResourceFormat.App.Platform;

/// <summary>Unix socket of a running app, which takes the files of each <see cref="LinuxSecondStart"/>.</summary>
internal sealed class FileListener : IDisposable
{
    /// <summary>File name of each socket, with a random text for the star, because several apps can run.</summary>
    public const string NamePattern = "files-*.socket";

    private readonly Socket Listener = new(AddressFamily.Unix, SocketType.Stream, ProtocolType.Unspecified);

    private readonly Func<bool> CanTake;
    private readonly Action<string, string[]> Open;

    /// <summary>Whether <see cref="Dispose"/> was called. A connection that was already open then gets a no.</summary>
    private volatile bool HasStopped;

    /// <summary>Longest wait for the arguments of a second start, in milliseconds.</summary>
    private readonly int Timeout;

    /// <param name="folder">Folder for the file of the socket, created when missing.</param>
    /// <param name="canTake">Callback that returns whether the app takes files, called on the thread of the listener.</param>
    /// <param name="open">Callback with the activation token and the arguments of a later start, called on the thread of the listener.</param>
    /// <param name="timeout">Longest wait for the arguments, in milliseconds.</param>
    /// <exception cref="ArgumentOutOfRangeException">The path is too long for a socket.</exception>
    /// <exception cref="SocketException">The folder takes no socket.</exception>
    public FileListener(string folder, Func<bool> canTake, Action<string, string[]> open, int timeout = LinuxSecondStart.AnswerTimeout)
    {
        CanTake = canTake;
        Open = open;
        Timeout = timeout;
        Directory.CreateDirectory(folder);
        var name = NamePattern.Replace("*", Path.GetRandomFileName(), StringComparison.Ordinal);

        // Dispose deletes the file
        Listener.Bind(new UnixDomainSocketEndPoint(Path.Join(folder, name)));
        Listener.Listen();

        // Loads can fill the thread pool for longer than a second start waits
        new Thread(Accept) { Name = nameof(FileListener), IsBackground = true }.Start();
    }

    private void Accept()
    {
        try
        {
            while (true)
            {
                using var connection = Listener.Accept();
                Answer(connection);
            }
        }
        catch (Exception e) when (e is ObjectDisposedException or SocketException)
        {
            // Dispose ends the wait
        }
    }

    /// <summary>Reads the arguments of a second start, which any program of the user can send. Answers with one byte, which is 1 when the app takes them.</summary>
    private void Answer(Socket connection)
    {
        // A program that sends nothing would block all later starts
        connection.ReceiveTimeout = Timeout;

        try
        {
            using var stream = new NetworkStream(connection);
            using var reader = new StreamReader(stream, Encoding.UTF8);

            // Activation token, then the arguments
            var parts = reader.ReadToEnd().Split('\0', 2);
            var files = StartArguments.Split(parts[1]);
            var hasTaken = CanTake() && !HasStopped;

            // Fails when the second start has given up. That one opens the files then, so answer before Open.
            stream.WriteByte(Convert.ToByte(hasTaken));

            if (hasTaken)
            {
                Open(parts[0], files);
            }
        }
        catch (Exception e)
        {
            Log.Error(nameof(FileListener), $"Failed to handle forwarded arguments: {e}");
        }
    }

    public void Dispose()
    {
        HasStopped = true;
        Listener.Dispose();
    }
}
