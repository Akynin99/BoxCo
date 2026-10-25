# BOXCO transport integration

Vendored from https://github.com/ooonush/FishyUnityTransport at
`08756d9733a556018041e52fcb9d2a6035346aeb` (package version `2.0.0-pre.2`).
The upstream MIT license and source GUIDs are preserved. `package.json` is omitted because
this copy is imported under Assets; Unity Transport is pinned in the project's manifest.

Local changes in `UnityTransport.cs`:

- `DisconnectLocalClient` releases the driver even when a connection is still pending, or its
  disconnect request reports that the connection is already gone. Otherwise a cancelled join leaves
  `m_Driver.IsCreated` true and the next client/server start refuses to run.
- `HandleTransportDisconnectEvent` handles `Starting` clients as well as `Started` clients, so a
  failed handshake emits the stopped state and releases resources.
- `ShutdownInternals` does not dispatch incoming events. An incoming disconnect could recursively
  shut down and dispose the driver while the outer shutdown still intended to flush it.

Keep these changes when updating upstream. Exercise pending cancel/retry, failed connect/retry,
remote disconnect, host exit, and repeated host/client starts before replacing this adapter.
