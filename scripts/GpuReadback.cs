using System;
using Godot;

namespace Meadow;

/// <summary>
/// Receives a <see cref="RenderingDevice.BufferGetDataAsync"/> download and
/// stops receiving once freed. Free it on the render thread (where downloads
/// arrive) when the buffer goes.
///
/// A plain <c>Callable.From(lambda)</c> must not be the receiver: a download
/// asked for on the last frame arrives when the engine finalizes the
/// RenderingDevice, after .NET has shut down, and Godot 4.7 then calls the
/// lambda through freed memory (segfault or abort at exit, exit code 139/134).
/// A callable whose delegate targets a freed GodotObject is skipped instead,
/// in release builds too (<c>Callable::callp</c> checks <c>is_valid()</c>).
/// </summary>
public sealed partial class GpuReadback : GodotObject
{
    private readonly Action<byte[]>? _received;

    public GpuReadback() { }

    public GpuReadback(Action<byte[]> received)
    {
        _received = received;
        Callable = Callable.From<byte[]>(Receive);
    }

    /// <summary>What to pass to <see cref="RenderingDevice.BufferGetDataAsync"/>.</summary>
    public Callable Callable { get; }

    private void Receive(byte[] data) => _received?.Invoke(data);
}
