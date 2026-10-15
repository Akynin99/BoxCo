# T13 — The prototype scene layout

**Depends on:** T01 (cell sizes). **Runs alongside:** T02. **Size:** XL.

## Why

`Docs/GDD/prototype-scene.md` is the designer's approved floor plan of the starting location, with a final
scheme (`Docs/GDD/img/prototype-scene-final.png`) and the original sketch (`…-sketch.png`). **Open both
images** — the document asks that object placement follow the scheme. Today the depot
(`Gameplay/DepotGreyboxBuilder.cs`, numbers in `Data/DepotGreyboxConfig.cs`) is a hall with racks in two
rows, a customer room north with a service window in the wall, a truck bay west, a mail car docked east, the
base desk and tools spread around the hall.

## The plan in words (match the image)

- A **street with a road** along the top; two paths lead down from it: one to the **client zone**, one to the
  **garage gates** where the truck backs in.
- **Client zone** (a room off the warehouse, top-left in the scheme): entrance from the street; (12) one
  **fitting room**; (13) the **service counter with a cash register** — the main point with visitors; (14) an
  **active queue of up to 2**; (15) **waiting chairs** along the wall; (16) a **water cooler**; (17) a **small
  bin**; (18) the **door** between the client zone and the warehouse.
- **Warehouse** (centre): (8) **garage gates**, wider than the truck so a player can still get outside past a
  docked truck; (9) **one shelf** to start; (10) the **repair table** (today's packing bench); (11) the
  **jack**; (19) the **scanner**, by the door to the client zone; (20) **scales on a pallet**; (21) a
  **wall tool panel** (pegboard) holding the stamp, knife and rag, flat on the wall, no floor footprint.
- **Staff room** (below the warehouse): (1) a corner sofa, (2) a coffee table, (3) the **news board** on the
  wall, (4) **the player's desk** — the base management point: a **laptop** (purchases, expansion, letters,
  progression) and the stamp holder with the tablet for the stamp editor, (5) an office chair, (6) a floor
  plant, (7) a coffee corner (machine, mugs, fruit bowl), (22) the **mop in a bucket**.
- **Outdoors**, near the unloading area: a **large rubbish skip** (T08 makes it work).
- Wall objects (board, tool panel) must not take floor space.

## What to build

1. Rebuild the greybox to this plan. Keep the room sizes in metres close to today's where the image does not
   say otherwise (§06 room metrics are «не определены» — tech plan C36). All positions and sizes in
   `DepotGreyboxConfig` (rename or drop fields that no longer mean anything; keep the asset in parity).
2. **Starting equipment** (`EquipmentKeeper.StartingRecords`, config): one shelf, one fitting room; the
   default spots (`EquipmentSpots`) for bought shelves, the fridge and more cabins must be sensible in the new
   rooms.
3. **Move the existing systems** to their new homes: the service counter and the customers' stand/approach
   path (`DepotGreyboxBuilder.CustomerStand`, customer approach from the street path); the base desk
   (`ToolRackBuilder.BuildBaseDesk`) into the staff room with the ledger replaced by a **laptop** model
   (`ShopLedger` stays the interaction); stamp, knife and rag homes onto the wall panel
   (`ToolRackBuilder`); the mop's home into a bucket in the staff room; the news board onto the staff room
   wall (`NewsBoardBuilder`); the scanner by the door; the truck's route to the garage gates
   (`TruckBuilder`, the truck road); the open button and the dispatch button somewhere sensible (record where).
4. **Decor** that is pure look (`Scripts/Visual/`, a new `DecorKit` is fine): sofa, coffee table, office chair,
   plant, coffee corner, water cooler, waiting chairs (give them a seat point each — T14 sits customers on
   them), cash register, small bin. No colliders on decor except where a player should not walk through
   furniture (sofa, tables, cooler).
5. **The mail car goes (Q4, decided by the user on 15 October 2026).** Remove the docked car, its east door,
   its scenery and its sounds; the crew spawn in the staff room; the lobby before the shift (the `Waiting`
   phase and its buttons) happens in the staff room; the `TrainArriving` phase is removed or skipped (your
   call — record it). Delete code that only served the car rather than leaving it dead.
6. **The utiliser** (§04 «ящик утилизации») is not in the scene list; keep it in the warehouse near the repair
   table and record it.
7. Lighting, ceilings, skylight and floor paint follow the new rooms.

## Out of scope

Queue of two and sitting (T14); the scales and the bin on pallets (T10 — leave their spots in config);
jack driving (T09); skip behaviour (T08).

## Files you own

`Gameplay/DepotGreyboxBuilder.cs`, `Data/DepotGreyboxConfig.cs` + `.asset`, `Gameplay/Equipment.cs` (spots,
starting records), `FittingRoom.cs` (spot), `SharedTool.cs` (`ToolRackBuilder` homes only), `NewsBoard.cs`
(placement), `TruckBuilder.cs`, `ShopLedger.cs` (model only), `DispatchButton.cs` / `OpenButton.cs`
(placement), `WaitingRoomButtons.cs`, `GameSession.cs` (only the `TrainArriving` skip and spawn points),
`DaylightRig.cs` if it reads hall bounds, new `Visual/DecorKit.cs`.

## Tell the user to test

Play in `Depot` and `Boot`. Walk from the staff room through the warehouse into the client zone and out to the
street; the truck backs into the garage and you can still step outside past it; customers come in from the
street to the counter; the stamp, knife and rag hang on a pegboard, the mop stands in a bucket in the staff
room; the laptop on the desk opens the shop at night.
