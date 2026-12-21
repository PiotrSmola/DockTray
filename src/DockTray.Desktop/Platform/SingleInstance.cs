using System.Net.Sockets;
using DockTray.Core.Settings;

namespace DockTray.Desktop.Platform;

/// <summary>Gniazdo w folderze danych: pilnuje jednej kopii i pozwala drugiej poprosić pierwszą o pokazanie flyoutu.</summary>
internal sealed class SingleInstance : IDisposable
{
    private static readonly string s_path = Path.Combine(AppPaths.DataDirectory, "instance.sock");

    private readonly Socket _listener;

    private SingleInstance(Socket listener) => _listener = listener;

    public event Action? Activated;

    /// <summary><c>null</c>, gdy inna kopia już działa (i została poproszona o pokazanie okna).</summary>
    public static SingleInstance? TryAcquire()
    {
        Directory.CreateDirectory(AppPaths.DataDirectory);
        var address = new UnixDomainSocketEndPoint(s_path);

        using (var probe = Create())
        {
            try
            {
                probe.Connect(address);
                return null;
            }
            catch (SocketException)
            {
                // Nikt nie słucha: pierwsze uruchomienie albo plik został po awarii.
                File.Delete(s_path);
            }
        }

        var listener = Create();
        listener.Bind(address);
        listener.Listen(4);
        return new SingleInstance(listener);
    }

    public async void Listen()
    {
        try
        {
            while (true)
            {
                using var client = await _listener.AcceptAsync().ConfigureAwait(false);
                Activated?.Invoke();
            }
        }
        catch (Exception ex) when (ex is SocketException or ObjectDisposedException)
        {
            // Zamykamy aplikację.
        }
    }

    public void Dispose()
    {
        _listener.Dispose();
        File.Delete(s_path);
    }

    private static Socket Create() => new(AddressFamily.Unix, SocketType.Stream, ProtocolType.Unspecified);
}
