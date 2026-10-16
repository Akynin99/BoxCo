# T04 — The recipient's name replaces the code and the zones

**Depends on:** T02. **Runs alone.** **Size:** L.

## Why

The v2.4 chapters remove every system marking from the box and give it a different identity:

- §02.2: boxes arrive with **a QR code on the top face**; no logos, labels, codes, arrows or property marks;
  the recipient's name is **absent until the scanner prints it** on a side face.
- §02.1: the scanner reads the QR and shows the recipient's name — «в этот момент игрок впервые его узнаёт».
- §02 «Признаки поиска» is still «не брать в разработку», and «Код — необходимость ещё проверяется».
- The prototype scene starts with **one shelf**, not a rack per zone.

Today the whole search loop is codes and zones (tech plan B4, C8): `Parcel.Code` («АД-0123»), a zone tab and
a waybill on the box, zone signs on racks, zone floor paint, a zone chip in the HUD card and in the client's
speech bubble, cargo addressed only to zones that have a rack.

Read: `Docs/GDD/02.1-parcel-properties-marking.md` («Что видно без приборов», «Рентгеновский сканер»),
`Docs/GDD/02.2-parcel-visuals.md` («QR-код и имя получателя»), `Docs/GDD/02-parcel.md`
(«Признаки поиска — черновик»), `Docs/GDD/prototype-scene.md`.

## Decision (Q1, confirmed by the user on 15 October 2026)

The client at the window says **their name**; the box they want shows that name only after it has been
through the scanner. Codes and zones are removed. Record this as your first C-number, citing the answer.

## What to build

1. **Names are data.** A list of recipient names (Russian first name + surname initial or short surname,
   ~60 entries, varied) in `CustomerLinesConfig` (new field `recipientNames`) — designers add names without
   code. The network sends an index; the text is resolved on each machine.
2. **Parcel.** Replace the zone/number pair with `Recipient` (index, replicated) and `NamePrinted` (bool,
   replicated) plus the face it was printed on (byte, for T11/T12 — default the face that faces the scanner
   screen). Add host API `ServerPrintName(byte face)`. The host picks names so that no two parcels alive in
   the depot share one.
3. **Clients.** The plan stores the recipient index instead of zone/number; `Customer` replicates it;
   `SpokenLine` replaces `{code}` with `{name}` (update the default lines in `CustomerLinesConfig.cs` and the
   `.asset`); `SpokenZone` and the zone chip in `UI/SpeechBubbles.cs` go. Messages that quote the code
   («Не моя — я за …») quote the name.
4. **The scanner, minimally.** Until T11 rebuilds it, the existing `Scanner` asks the host to print the name
   when its sweep completes (the scanner is local presentation today — route the print through a session
   RPC or run it on the host instance only; the parcel's flag is what replicates).
5. **HUD card.** No zone chip, no code. Title is the printed name, or «Имя неизвестно — через сканер» before
   printing. Shape text from T01 stays.
6. **Remove zones.** `rackZones`, `zoneColors`, `ZoneLabel`, `ZoneColor`; the zone sign on racks
   (`RackBuilder`); zone floor paint is already gone (T13, C167);
   `GameSession.ZonesInUse` and the zone roll; the rack line in the shop is capped by `maxOwned` only;
   racks already stand at `DepotGreyboxConfig.rackSpots` by index (T13) — check nothing there still reads a zone. Rack equipment `Index` stays as a plain index.
7. **Remove the waybill and zone tab** from the box (`Visual/ParcelVisualKit.cs`). Do not add the QR or the
   printed name visually — that is T12; a simple placeholder decal for the printed name is acceptable if it is
   isolated in one method T12 will replace.

## Out of scope

The scanner rebuild (T11), the box's final look (T12), any search by sender, shape or appearance.

## Files you own

`Data/CustomerLinesConfig.cs` + `.asset`, `Data/DepotGreyboxConfig.cs` + `.asset` (zone fields only),
`Gameplay/Parcel.cs`, `ParcelFactory.cs`, `Customer.cs`, `GameSession.cs` (plan, spawn, messages, zone roll),
`IntakeStations.cs` (scanner print hook only), `RackBuilder.cs`, `Equipment.cs` (rack spots/limits),
`DepotGreyboxBuilder.cs` (floor paint only), `DepotBootstrap.cs`, `ShowcaseBootstrap.cs`,
`Visual/ParcelVisualKit.cs` (remove tab/waybill), `UI/SpeechBubbles.cs`, `UI/InteractionHud.cs` (card only).

## Tell the user to test

A client says «Здравствуйте, мне на имя Ольга К.»; boxes off the pallet show no name; through the scanner one
gets «Ольга К.» on its side; that box on the counter serves her. No zone letters anywhere.
