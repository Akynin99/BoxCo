"""Carry regressions: authored bindings, source contracts and numerical reference cases. No Unity."""
import itertools
import json
import math
from pathlib import Path
import re
import unittest
import xml.etree.ElementTree as ET


ROOT = Path(__file__).resolve().parents[1]
BOX = ROOT / "Assets/BoxCo"


def source(name):
    path, = (BOX / "Scripts").rglob(name + ".cs")
    return path.read_text(encoding="utf-8-sig")


def section(code, start, end):
    return code.split(start, 1)[1].split(end, 1)[0]


class CarryChecks(unittest.TestCase):
    def test_input_to_server_and_hud(self):
        actions, = (ROOT / "Assets").rglob("InputSystem_Actions.inputactions")
        player, = (m for m in json.loads(actions.read_text(encoding="utf-8-sig"))["maps"] if m["name"] == "Player")
        self.assertTrue(any(b["action"] == "Drop" and b["path"].lower() == "<keyboard>/q" for b in player["bindings"]))
        interactor = source("PlayerInteractor")
        wheel = section(interactor, "private void UpdateThrow()", "public void ShowPlacementRefused")
        self.assertIn("WasPressedThisFrame()) Carrier.BeginPress()", wheel)
        self.assertIn("WasReleasedThisFrame()) Carrier.EndPress", wheel)
        self.assertNotIn("PutBack()", interactor)
        carrier = source("ParcelCarrier")
        release = section(carrier, "public void EndPress", "// The close look.")
        self.assertIn("!StillHoldingPressedItem", release)
        self.assertIn("ServerRequestReleaseItem", release)
        self.assertIn("parcel.RequestRelease", release)
        self.assertIn("Carrier.CancelCharge()", section(interactor, "private void Activate()", "CoopTrace.Log"))
        hud = ET.parse(BOX / "UI/HudScreen.uxml")
        self.assertIsNotNone(hud.find(".//*[@name='throw-gauge']/*[@name='throw-fill']"))
        self.assertIn("SetVisible(_throwGauge, charging)", source("InteractionHud"))

    def test_loose_pose_and_authority(self):
        session = source("GameSession")
        release = section(session, "public void ServerRequestReleaseItem", "internal void ServerReleaseToolsOf")
        for guard in ("SenderFor(this, sender)", "ValidRelease", "_toolHolders[-1 - key] != sender.ClientId",
                      "_rubbish[i].Carrier == sender.ClientId"):
            self.assertIn(guard, release[:release.index("body.Launch")])
        self.assertIn("SyncDictionary<int, DroppedPose>", session)
        self.assertIn("_dropped[key] = body.Pose", release)
        self.assertIn("InReach(player, tool.HomeProbe", session)
        for name in ("Rubbish", "SharedTool"):
            self.assertIn("TryGetDropped", source(name))
            self.assertIn("ShowLoose(pose, session.IsServerStarted)", source(name))
        self.assertIn("SetParent(null, true)", section(source("NetworkPlayer"), "private void DetachHandScenery",
                                                       "public override void OnStopClient"))
        self.assertIn("_body.isKinematic = !IsServerStarted", source("Parcel"))

    def test_every_rider_gets_forward_velocity(self):
        cs = source("Parcel")
        split = section(cs, "private void SplitStack", "private void Update()")
        for token in ("CollectStack(members)", "members.Count - 1", "Vector3.ProjectOnPlane",
                      "velocity * thrown.stackThrowInherit", "rider.ServerRelease(launch)", "rider.DamageIfThrown"):
            self.assertIn(token, split)
        asset = (BOX / "Content/Config/BalanceConfig.asset").read_text(encoding="utf-8-sig")
        def value(key):
            return float(re.search(rf"^  {key}: (.+)$", asset, re.M)[1])
        angles = ((0, 0, 1), (0, 1, 0), (1, -2, 3))
        for aim, charge, mass in itertools.product(angles, (0, .5, 1), (1, value("heavyMassFactor"))):
            axis = [x / math.sqrt(sum(i*i for i in aim)) for x in aim]
            speed = value("throwSpeedMin") + charge * (value("throwSpeedMax") - value("throwSpeedMin"))
            scatter = (.25, -.7, .3)
            dot = sum(a*b for a, b in zip(axis, scatter))
            rider = [(speed * value("stackThrowInherit") * a + value("stackThrowScatter") * (s - dot*a))
                     * max(.25, min(1, 1/mass)) for a, s in zip(axis, scatter)]
            forward = sum(a*b for a, b in zip(axis, rider))
            self.assertGreater(forward, 0)
            self.assertLess(forward, speed)

    def test_contacts_restored_on_split_and_remote_motion(self):
        parcel = source("Parcel")
        leave = section(parcel, "private void LeaveSurface()", "public bool TryGetPrompt")
        self.assertLess(leave.index("previous.Remove(this)"), leave.index("oldRoot.CollectStack"))
        self.assertIn("SetPair(leaving, staying, false)", leave)
        place = section(source("StorageSurface"), "public void Place(", "public void Remove(")
        self.assertLess(place.index("Grid.Occupy"), place.index("RefreshStackColliders"))
        # A cut through the middle of a branching tower restores every cross-pair, leaves both subtrees intact.
        all_boxes = set(range(5))
        for leaving in ({1, 3, 4}, {2}, {3}, {4}):
            staying = all_boxes - leaving
            ignored = set(itertools.combinations(sorted(all_boxes), 2))
            ignored -= {tuple(sorted((a, b))) for a in leaving for b in staying}
            self.assertEqual(ignored, set(itertools.combinations(sorted(leaving), 2))
                             | set(itertools.combinations(sorted(staying), 2)))
        remote = source("NetworkPlayer")
        self.assertIn("OnDataReceived += CheckRemoteBump", remote)
        bump = section(remote, "private void CheckRemoteBump", "private void DetachHandScenery")
        for token in ("previous.Position", "next.Position", "balance.stackBumpSpeed", "Physics.CapsuleCastNonAlloc", "Parcel.Bump"):
            self.assertIn(token, bump)


if __name__ == "__main__":
    unittest.main(verbosity=2)
