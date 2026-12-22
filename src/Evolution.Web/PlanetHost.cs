using System.Collections.Concurrent;
using System.Diagnostics;
using Evolution.Core;

namespace Evolution.Web;

/// <summary>
/// Runs the one living planet on its own thread. Only that thread touches the world:
/// pages send commands into a queue and get finished messages back, so no locking is needed.
/// Time stands still while nobody is watching.
/// </summary>
public sealed class PlanetHost(IConfiguration config, ILogger<PlanetHost> log) : BackgroundService
{
    /// <summary>Ticks per second for each speed button. The last one means as fast as possible.</summary>
    public static readonly int[] Speeds = [1, 4, 40, 400, int.MaxValue];

    private readonly ConcurrentQueue<Action> _commands = new();
    private readonly ConcurrentDictionary<Viewer, bool> _viewers = new();
    private World _world = null!;
    private SpeciesNames _names = null!;
    private const int StartSpeed = 0;
    private int _speed = StartSpeed;
    private bool _paused;

    protected override Task ExecuteAsync(CancellationToken stop) =>
        Task.Factory.StartNew(() => Run(stop), stop, TaskCreationOptions.LongRunning, TaskScheduler.Default);

    public void Join(Viewer v) => _commands.Enqueue(() =>
    {
        _viewers[v] = true;
        v.Post(Slot.Planet, Messages.PlanetInfo(_world));
        v.Post(Slot.State, Messages.State(_speed, Speeds[_speed], _paused));
        v.Post(Slot.Species, Messages.SpeciesList(_world, _names));
        v.Post(Slot.Ground, Messages.Ground(_world));
        v.Post(Slot.Frame, Messages.Frame(_world));
    });

    public void Leave(Viewer v) => _commands.Enqueue(() => _viewers.TryRemove(v, out _));

    public void SetPaused(bool paused) => _commands.Enqueue(() => { _paused = paused; ToAll(Slot.State, Messages.State(_speed, Speeds[_speed], _paused)); });

    public void SetSpeed(int speed)
    {
        if (speed < 0 || speed >= Speeds.Length) return;
        _commands.Enqueue(() => { _speed = speed; _paused = false; ToAll(Slot.State, Messages.State(_speed, Speeds[_speed], _paused)); });
    }

    public void Watch(Viewer v, int id)
    {
        v.Watching = id;
        if (id >= 0) _commands.Enqueue(() => v.Post(Slot.Creature, Messages.CreatureInfo(_world, id)));
    }

    public void StartPlanet(ulong seed) => _commands.Enqueue(() =>
    {
        Create(seed);
        foreach (var v in _viewers.Keys) { v.Watching = -1; Join(v); }
    });

    private void Create(ulong seed)
    {
        _world = new World(PlanetConfig.Random(seed));
        _names = new SpeciesNames(seed);
        (_speed, _paused) = (StartSpeed, false);
        log.LogInformation("Planet {Seed} begins", seed);
    }

    private void ToAll(Slot slot, byte[] message) { foreach (var v in _viewers.Keys) v.Post(slot, message); }

    private void Run(CancellationToken stop)
    {
        Create(config.GetValue<ulong>("Planet", 106));
        var clock = Stopwatch.StartNew();
        double last = 0, due = 0, nextFrame = 0, nextDetails = 0;
        int sentTick = 0;
        while (!stop.IsCancellationRequested)
        {
            while (_commands.TryDequeue(out var command)) command();
            double now = clock.Elapsed.TotalSeconds, passed = now - last;
            last = now;
            if (_viewers.IsEmpty || _paused || _world.Count == 0) { due = 0; Thread.Sleep(20); continue; }

            // Work in short bursts so that commands and frames are never kept waiting.
            int perSecond = Speeds[_speed];
            due = perSecond == int.MaxValue ? double.MaxValue : Math.Min(due + passed * perSecond, perSecond * 0.25 + 1);
            while (due >= 1 && _world.Count > 0 && clock.Elapsed.TotalSeconds - now < 0.05) { _world.Step(); due--; }

            now = clock.Elapsed.TotalSeconds;
            bool ended = _world.Count == 0;
            if (_world.Tick != sentTick && (now >= nextFrame || ended))
            {
                sentTick = _world.Tick;
                nextFrame = now + 0.1;
                ToAll(Slot.Frame, Messages.Frame(_world));
                if (now >= nextDetails || ended)
                {
                    nextDetails = now + 0.5;
                    ToAll(Slot.Species, Messages.SpeciesList(_world, _names));
                    ToAll(Slot.Ground, Messages.Ground(_world));
                    foreach (var v in _viewers.Keys)
                        if (v.Watching >= 0) v.Post(Slot.Creature, Messages.CreatureInfo(_world, v.Watching));
                }
            }
            if (due < 1) Thread.Sleep(5);
        }
    }
}
