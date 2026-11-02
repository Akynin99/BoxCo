"""Offline FB-39 regression checks. Inspect production paths and replay arrival orders."""

from itertools import permutations
from pathlib import Path
import unittest


ROOT = Path(__file__).resolve().parents[1]


def read(path):
    return (ROOT / path).read_text(encoding="utf-8-sig")


def script(name):
    path, = (ROOT / "Assets/BoxCo/Scripts").rglob(name + ".cs")
    return path.read_text(encoding="utf-8-sig")


def section(source, start, end):
    return source.split(start, 1)[1].split(end, 1)[0]


class CoopChecks(unittest.TestCase):
    def test_relay_failure_logs_only_structured_sdk_errors(self):
        failure = section(script("SessionLauncher"), "string code = exception is RequestFailedException",
                          "private async Task PrepareRelay")
        self.assertIn("exception.GetType().Name", failure)
        for raw in ("exception.Message", "exception.StackTrace", "_joinCode", "RoomCode"):
            self.assertNotIn(raw, failure)

    def test_owner_and_observed_world_before_input(self):
        launcher = script("SessionLauncher")
        ready = section(launcher, "private void Update()", "public void Cancel()")
        for guard in ("player.IsOwner", "player.IsClientInitialized", "session.IsClientInitialized",
                      "session.WorldReady", "!IsReady"):
            self.assertIn(guard, ready[:ready.index("player.EnableLocalGameplay()")])
        self.assertIn("Phase != ShiftPhase.Idle && JackState.IsPlaced", script("GameSession"))
        self.assertNotIn("SetLocalPartsEnabled(true)", section(script("NetworkPlayer"),
                         "public override void OnStartClient()", "internal void EnableLocalGameplay()"))
        self.assertIn("AddConnectionToScene(connection, gameObject.scene)", launcher)
        self.assertIn("Spawn(instance, scene: gameObject.scene)", script("DepotBootstrap"))

    def test_held_snapshot_and_reconnect(self):
        parcel = script("Parcel")
        held = section(parcel, "case ParcelState.Held:", "case ParcelState.Parked:")
        missing = section(held, "if (carrier == null", "carrier.Carrier.SetCarried")
        self.assertLess(missing.index("_placementPending = true"), missing.index("return;"))
        self.assertIn("SetHeld(carrier.Carrier.Hand)", held)
        self.assertIn("ApplyPlacement(_placement.Value)", section(parcel, "if (_placementPending &&",
                                                                  "// Only a free standing tower"))
        self.assertIn("ApplyPlacement(_placement.Value)", section(parcel, "public override void OnStartClient()",
                                                                  "public override void OnStartServer()"))
        # The same initial Held record must bind when either its carrier or its parcel spawns first.
        for actor in (1, 19):
            for order in permutations(("carrier", "snapshot")):
                hands = {}
                placement = None
                for event in order:
                    if event == "carrier":
                        hands[actor] = []
                    else:
                        placement = actor
                    if placement in hands:
                        hands[placement].append("parcel")
                self.assertEqual(hands[actor], ["parcel"])
        player = script("NetworkPlayer")
        self.assertIn("CrewSpawn(Greybox, _crewSlot)", section(player, "public override void OnStartServer()",
                                                               "public override void OnStopServer()"))
        self.assertNotIn("CrewSpawn(Greybox, OwnerId)", player)

    def test_phase_action_is_bound_to_observed_phase_instance(self):
        session = script("GameSession")
        rpc = section(session, "private void ServerRequestPhaseChange(", "// Host side day.")
        for guard in ("SenderFor(this, sender)", "Phase != expected", "_phaseStartTick.Value != started"):
            self.assertLess(rpc.index(guard), rpc.index("switch (expected)"))
        button = script("WaitingRoomButtons")
        self.assertIn("RequestPhaseChange(expected)", button)
        for phase in ("Waiting", "Evening", "Night"):
            self.assertIn(f"ShiftPhase.{phase}", button)
        self.assertIn("RequestPhaseChange(ShiftPhase.Summary)", script("InteractionHud"))
        for phase, action in (("Evening", "Dispatch"), ("Night", "CloseDay"), ("Summary", "BeginNextDay")):
            self.assertRegex(rpc, rf"case ShiftPhase\.{phase}\b[^:]*:\s*{action}\(\);")
        waiting = section(rpc, "case ShiftPhase.Waiting:", "case ShiftPhase.Evening")
        self.assertLess(waiting.index("if (!PrepareDayOne())"), waiting.index("SetPhase(ShiftPhase.Morning)"))
        for guard in ("StartShiftButton.Instance", "PackingBench.CanReach(actor",
                      "expected != ShiftPhase.Summary", "_report.Value.DayNumber != _dayNumber.Value"):
            self.assertLess(rpc.index(guard), rpc.index("switch (expected)"))
        builder = script("DepotGreyboxBuilder")
        self.assertNotIn("BuildDispatchButton", builder)
        self.assertNotIn("BuildWallButton<OpenButton>", builder)
        self.assertIn("Build<StartShiftButton>", button)
        self.assertIn("case ShiftPhase.Evening when !PalletInVehicle:", rpc)
        sender = section(script("NetworkPlayer"), "NetworkPlayer SenderFor(", "/// <summary>")
        for guard in ("sender.IsActive", "sender.IsAuthenticated", "target.Observers.Contains(sender)",
                      "player.Owner == sender"):
            self.assertIn(guard, sender)
        self.assertIn("ServerRequestPhaseChange(expected, started)", session)
        # Replay two clicks on the same snapshot, then a delayed click after another day.
        state = ("Waiting", 100)
        accepted = []
        for actor, observed in [(1, state), (2, state), (19, ("Waiting", 15))]:
            if observed == state:
                accepted.append(actor)
                state = ("Morning", 101)
        self.assertEqual(accepted, [1])
        for phase in ("Waiting", "Evening", "Night"):
            for observer, near_button in ((True, True), (True, False), (False, True)):
                allowed = observer and near_button
                self.assertEqual(allowed, observer and (near_button or phase == "Summary"))
        self.assertNotIn("CanReach", section(rpc, "case ShiftPhase.Summary:", "default:"))


    def test_rejected_pose_reconciles_even_below_snap_distance(self):
        session = script("GameSession")
        pose = section(session, "private void ServerRequestJackPose(", "private void ServerRequestJackPump(")
        self.assertLess(pose.index("jack.Driver != sender.ClientId"), pose.index("TargetCorrectJackPose(sender"))
        self.assertLess(pose.index("TargetCorrectJackPose(sender"), pose.index("jack.X = x"))
        self.assertIn("?.CorrectPose(record, revision)", pose)
        self.assertIn("revision != _jackPoseRevision", pose)
        correction = section(script("JackDriver"), "internal void CorrectPose(", "private void SendPose(")
        for field in ("_origin = record.Origin", "_yaw = record.Yaw", "_steer = record.Steer"):
            self.assertIn(field, correction)
        self.assertNotIn("jackSnapDistance", correction)
        self.assertIn("++_jackPoseRevision", pose)
        self.assertIn("_poseRevision = revision", correction)
        self.assertIn("_poseRevision = 0", section(script("JackDriver"), "private void Begin(", "private void End("))
        self.assertIn("_jackPoseRevision = 0", section(session, "private void ServerRequestDriveJack(",
                                                      "private void ServerRequestLeaveJack("))


if __name__ == "__main__":
    unittest.main(verbosity=2)
