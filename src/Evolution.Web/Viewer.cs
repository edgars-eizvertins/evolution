using System.Net.WebSockets;

namespace Evolution.Web;

/// <summary>Order matters: a new planet is always sent before anything that lives on it.</summary>
public enum Slot { Planet, State, Species, Ground, Creature, Frame }

/// <summary>
/// One open browser page. Only the newest message of each kind is kept,
/// so a slow connection skips frames instead of falling behind.
/// </summary>
public sealed class Viewer
{
    private readonly byte[]?[] _waiting = new byte[Enum.GetValues<Slot>().Length][];
    private readonly SemaphoreSlim _signal = new(0, 1);

    /// <summary>The creature this page is looking at, or -1.</summary>
    public volatile int Watching = -1;

    public void Post(Slot slot, byte[] message)
    {
        lock (_waiting)
        {
            if (slot == Slot.Planet) Array.Clear(_waiting);         // leftovers belong to the old planet
            _waiting[(int)slot] = message;
            if (_signal.CurrentCount == 0) _signal.Release();
        }
    }

    private bool TryTake(out Slot slot, out byte[] message)
    {
        lock (_waiting)
        {
            for (int i = 0; i < _waiting.Length; i++)
            {
                if (_waiting[i] is not { } found) continue;
                _waiting[i] = null; slot = (Slot)i; message = found;
                return true;
            }
        }
        slot = default; message = [];
        return false;
    }

    public async Task SendLoop(WebSocket socket, CancellationToken stop)
    {
        while (!stop.IsCancellationRequested)
        {
            await _signal.WaitAsync(stop);
            while (TryTake(out var slot, out var message))
                await socket.SendAsync(message, slot is Slot.Frame or Slot.Ground ? WebSocketMessageType.Binary : WebSocketMessageType.Text, true, stop);
        }
    }
}
