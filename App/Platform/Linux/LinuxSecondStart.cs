using System.IO;
using System.Linq;
using System.Net.Sockets;
using System.Text;

namespace ValveResourceFormat.App.Platform;

/// <summary>Start of the app with files that a running app can open. Only finds an app with the same settings folder.</summary>
internal static class LinuxSecondStart
{
    /// <summary>Environment variable with the token that lets a window come to the front on Wayland.</summary>
    public const string ActivationToken = "XDG_ACTIVATION_TOKEN";

    /// <summary>Longest wait of both apps for the other one, in milliseconds.</summary>
    public const int AnswerTimeout = 1000;

    /// <summary>Hands the arguments over to the running app that was started last. Deletes the sockets of crashed apps.</summary>
    /// <param name="folder">Folder with the sockets of each <see cref="FileListener"/>.</param>
    /// <param name="args">Paths and links to open.</param>
    /// <param name="timeout">Longest wait for the app, in milliseconds.</param>
    /// <returns>False when no app takes them.</returns>
    public static bool TryHandOver(string folder, string[] args, int timeout = AnswerTimeout)
    {
        FileInfo[] files;

        try
        {
            files = [.. new DirectoryInfo(folder).GetFiles(FileListener.NamePattern).OrderByDescending(static file => file.LastWriteTimeUtc)];
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            // There is no folder before the first start
            return false;
        }

        foreach (var file in files)
        {
            using var socket = new Socket(AddressFamily.Unix, SocketType.Stream, ProtocolType.Unspecified)
            {
                SendTimeout = timeout,
                ReceiveTimeout = timeout,
            };

            try
            {
                if (TryConnect(socket, file))
                {
                    return TrySend(socket, args);
                }
            }
            catch (Exception e) when (e is SocketException or ArgumentException or IOException or UnauthorizedAccessException)
            {
                // The app has just closed, the path is too long, or the folder is read-only
            }
        }

        return false;
    }

    /// <summary>Connects to a running app, or deletes the socket of a crashed one.</summary>
    private static bool TryConnect(Socket socket, FileInfo file)
    {
        try
        {
            socket.Connect(new UnixDomainSocketEndPoint(file.FullName));
            return true;
        }
        catch (SocketException e) when (e.SocketErrorCode == SocketError.ConnectionRefused)
        {
            file.Delete();
            return false;
        }
    }

    /// <summary>Sends the activation token and the arguments, and waits for the answer.</summary>
    private static bool TrySend(Socket socket, string[] args)
    {
        var token = Environment.GetEnvironmentVariable(ActivationToken);
        var answer = new byte[1];

        try
        {
            socket.Send(Encoding.UTF8.GetBytes($"{token}\0{StartArguments.Join(args)}"));
            socket.Shutdown(SocketShutdown.Send);

            return socket.Receive(answer) == 1 && answer[0] == 1;
        }
        catch (SocketException)
        {
            // The app hangs or closes
            return false;
        }
    }
}
