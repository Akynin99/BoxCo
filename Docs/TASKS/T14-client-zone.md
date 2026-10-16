# T14 — Client zone: a queue of two and the waiting chairs

**Depends on:** T13 (counter, chairs, door positions), T03 (both edit `GameSession.cs`). **Runs alongside:**
T07. **Size:** M.

## Why

`Docs/GDD/prototype-scene.md` §5.2: (14) **the active queue holds up to 2 people**; (15) **when it is full,
the next visitors wait on the chairs** along the wall. Today the queue is a line of standing slots up to
`BalanceConfig.customerQueueMax` (`GameSession.UpdateCustomers`, `Customer.StandPoint`,
`DepotGreyboxBuilder.CustomerStand`), and new clients simply are not sent while it is full.

## What T13 left for you

- `DepotGreyboxBuilder.WaitingSeat(config, i)` returns a `Pose` per chair (four chairs, config-driven).
- The counter runs north–south and clients stand west of it, but `Customer` still turns them to face south,
  so they stand **side-on** (tech plan C165). Turn the one at the counter to face it, and seated clients to
  face the way their chair faces.
- The street door is aligned with the queue column so clients come in on a straight line (C161). If the queue
  line changes, keep the walk from the door clear of walls.

## What to build

1. The active queue is two places: the one being served at the counter and one standing behind. Config
   `activeQueueSize` = 2 (rename `customerQueueMax` or reuse it; keep the asset in parity).
2. Visitors beyond that walk in and **sit on a free waiting chair** (seat points from T13). When a queue place
   frees, the one who has waited longest gets up and joins it. If every chair is taken, the next client is not
   sent yet (as today).
3. Sitting and standing are replicated cheaply: a "chair index" on the customer next to the queue slot;
   positions derived from config on every machine, as today.
4. The client's speech (M7.2/7.3) only plays for the one at the counter; seated clients are silent.
5. A sitting pose for the customer body, applied in `CustomerBodyBuilder` on top of what `CharacterKit`
   builds (rotate the leg parts; simple is fine). Do not edit `CharacterKit.cs` — T07 owns it in this wave.

## Files you own

`Gameplay/Customer.cs`, `GameSession.cs` (queue/spawn only), `Data/BalanceConfig.cs` + `.asset` (queue size),
`Gameplay/CustomerBodyBuilder.cs`.

## Tell the user to test

A busy day: two clients stand at the counter line, the rest sit along the wall and stand up in order as the
line moves.
