using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using UnityEngine;

namespace FlipAndBurn.TestHarness
{
    // Kris's Jibar fusion parts and Tightbeam Antenna under TweakScale (his patch GameData/JibarIndustries/jibar_TweakScale.cfg,
    // not part of Flip and Burn): each shows one Scale row in the VAB; at 0.5x and 2x its numbers follow TweakScale's stock
    // rules; a 2x Large reactor makes and burns the scaled amounts in orbit and a 2x pellet tank holds the scaled amount.
    // The Jibar Electric RCS Block (its own patch) checked alongside. Test copy only. Only when asked: "jibartweak".
    public partial class TestHarness
    {
        private const string TweakFlightCraft = "Jibar Scale Flight Test";
        private bool tweakOk = true;

        // part, the test craft it's on, exponents: converter, stored resources, mass (NaN: not checked), antenna, RCS thrust
        private static readonly (string Part, string Craft, double Conv, double Res, double Mass, double Antenna, double Thrust)[] TweakParts =
        {
            ("Jibar.FusionReactor.Small", "Jibar Power Test", 3, 3, 3, 2, 2.5),
            ("Jibar.FusionReactor.Medium", "Jibar Power Test", 3, 3, 3, 2, 2.5),
            ("Jibar.FusionReactor.Large", "Jibar Power Test", 3, 3, 3, 2, 2.5),
            ("Jibar.PelletMaker", "Jibar Power Test", 3, 3, 3, 2, 2.5),
            ("Jibar.PelletTank", "Jibar Power Test", 3, 3, 3, 2, 2.5),
            ("Jibar.TightbeamAntenna", "Jibar Tightbeam Test", 3, 3, 2, 2, 2.5),
            ("Jibar.ElectricRCS", "Jibar RCS Test", 2.5, 3, double.NaN, 2, 2.5),
        };

        private void TweakCheck(string what, bool ok, string detail)
        {
            Log($"jibar tweak: {what}: {(ok ? "AS EXPECTED" : "NOT AS EXPECTED")}: {detail}");
            if (!ok) tweakOk = false;
        }

        private IEnumerator ProofJibarTweak()
        {
            // ---- 1. loaded, with TweakScale
            foreach (var t in TweakParts)
            {
                AvailablePart ap = PartLoader.getPartInfoByName(t.Part);
                if (ap == null) { Fail("jibartweak", t.Part + " didn't load"); failed = true; yield break; }
                PartModule[] ts = ap.partPrefab.Modules.Cast<PartModule>().Where(m => m.moduleName == "TweakScale").ToArray();
                TweakCheck($"{t.Part} has TweakScale", ts.Length == 1,
                    $"'{ap.title}': {ts.Length} TweakScale modules" + (ts.Length > 0 ? $", defaultScale {Get(ts[0], "defaultScale")}, free {Get(ts[0], "isFreeScale")}, " +
                                                                            $"type {ts[0].GetType().GetProperty("ScaleType")?.GetValue(ts[0])}" : ""));
            }

            // ---- 2. the VAB: each part at 100 %, 0.5x and 2x
            ConfigNode node = GamePersistence.LoadSFSFile(SaveFile, SaveFolder);
            Game game = GamePersistence.LoadGameCfg(node, SaveFolder, true, false);
            HighLogic.CurrentGame = game;
            GamePersistence.UpdateScenarioModules(game);
            GameEvents.onGameStatePostLoad.Fire(node);
            HighLogic.SaveFolder = SaveFolder;
            EditorDriver.StartupBehaviour = EditorDriver.StartupBehaviours.START_CLEAN;
            EditorDriver.editorFacility = EditorFacility.VAB;
            HighLogic.LoadScene(GameScenes.EDITOR);
            float until = Time.realtimeSinceStartup + 180;
            while (!(HighLogic.LoadedSceneIsEditor && EditorLogic.fetch != null))
            {
                if (Time.realtimeSinceStartup > until) { Fail("jibartweak", "the editor didn't open"); failed = true; yield break; }
                yield return new WaitForSecondsRealtime(0.5f);
            }

            yield return new WaitForSecondsRealtime(5f);
            string ships = KSPUtil.ApplicationRootPath + "saves/" + SaveFolder + "/Ships/VAB/";
            string loadedCraft = null;
            var at2x = new Dictionary<string, Dictionary<string, double>>();
            foreach (var t in TweakParts)
            {
                if (loadedCraft != t.Craft)
                {
                    EditorLogic.LoadShipFromFile(ships + t.Craft + ".craft");
                    loadedCraft = t.Craft;
                    yield return new WaitForSecondsRealtime(3f);
                }

                Part p = EditorLogic.fetch.ship?.parts.FirstOrDefault(x => x.partInfo.name == t.Part);
                PartModule scaler = p?.Modules.Cast<PartModule>().FirstOrDefault(m => m.moduleName == "TweakScale");
                if (scaler == null) { TweakCheck($"{t.Part} in the VAB", false, p == null ? "not on its test craft" : "no TweakScale module"); continue; }
                bool slider = scaler.Fields["tweakScale"].guiActiveEditor, chooser = scaler.Fields["tweakName"].guiActiveEditor;
                FieldInfo tweakScale = scaler.GetType().GetField("tweakScale");
                float baseScale = Convert.ToSingle(Get(scaler, "defaultScale"));
                TweakCheck($"{t.Part}: one Scale row in the VAB", slider ^ chooser,
                    $"slider {slider}, chooser {chooser}; as built {baseScale}{(Convert.ToBoolean(Get(scaler, "isFreeScale")) && baseScale == 100 ? " %" : " m")}");

                Dictionary<string, double> baseline = null;
                foreach (double f in new[] { 1.0, 0.5, 2.0 })
                {
                    tweakScale.SetValue(scaler, (float)(baseScale * f));
                    yield return new WaitForSecondsRealtime(2f);
                    Dictionary<string, double> r = TweakRead(p);
                    if (f == 1.0) { baseline = r; Log($"jibar tweak: {t.Part} as built: {TweakText(r)}"); continue; }
                    var wrong = new List<string>();
                    foreach (KeyValuePair<string, double> kv in r)
                    {
                        double exp = kv.Key.StartsWith("converter") ? t.Conv : kv.Key.StartsWith("holds") ? t.Res : kv.Key == "mass t" ? t.Mass
                            : kv.Key == "antenna power" ? t.Antenna : kv.Key == "thrust kN" ? t.Thrust : double.NaN;
                        if (double.IsNaN(exp) || !baseline.ContainsKey(kv.Key)) continue;
                        double want = baseline[kv.Key] * Math.Pow(f, exp);
                        if (!Near(kv.Value, want)) wrong.Add($"{kv.Key} {kv.Value:G6} (expected {want:G6})");
                    }

                    TweakCheck($"{t.Part} at {f}x", wrong.Count == 0, TweakText(r) + (wrong.Count > 0 ? " | WRONG: " + string.Join("; ", wrong) : ""));
                    if (f == 2.0)
                    {
                        at2x[t.Part] = r;
                        UIPartActionController.Instance.SpawnPartActionWindow(p);
                        yield return new WaitForSecondsRealtime(2f);
                        yield return Shot($"jibar-tweak-{t.Part.Split('.').Last().ToLowerInvariant()}-2x.png", null);
                        UIPartActionController.Instance.Deselect(true);
                    }
                }

                tweakScale.SetValue(scaler, baseScale);
                yield return new WaitForSecondsRealtime(1.5f);
            }

            // ---- 3. a craft with a 2x Large reactor and a 2x pellet tank, saved in the test copy
            EditorLogic.LoadShipFromFile(ships + "Jibar Power Test.craft");
            yield return new WaitForSecondsRealtime(3f);
            foreach ((string part, float scale) in new[] { ("Jibar.FusionReactor.Large", 200f), ("Jibar.PelletTank", 2.5f) })
            {
                PartModule s = EditorLogic.fetch.ship.parts.First(x => x.partInfo.name == part).Modules.Cast<PartModule>().First(m => m.moduleName == "TweakScale");
                s.GetType().GetField("tweakScale").SetValue(s, scale);
                yield return new WaitForSecondsRealtime(2f);
            }

            EditorLogic.fetch.ship.shipName = TweakFlightCraft;
            EditorLogic.fetch.ship.SaveShip().Save(ships + TweakFlightCraft + ".craft");
            yield return new WaitForSecondsRealtime(1f);
            yield return Shot("jibar-tweak-flight-craft-vab.png", null);

            // ---- 4. in orbit: the 2x Large reactor alone, from empty batteries; the 2x tank's contents
            var host = new Flown();
            yield return FlyFromSave(SaveFile, ElectricShip, host, false);
            if (!host.Ok) yield break;
            yield return new WaitForSecondsRealtime(3f);
            CelestialBody kerbin = FlightGlobals.Bodies.First(b => b.bodyName == "Kerbin");
            ProtoVessel spawned;
            try { spawned = SpawnInOrbit(ships + TweakFlightCraft + ".craft", TweakFlightCraft, kerbin, 700_000); }
            catch (Exception e) { Fail("jibartweak", "couldn't put the scaled craft in orbit: " + e); failed = true; yield break; }
            yield return SwitchTo(spawned, "jibartweak");
            if (failed) yield break;
            Vessel v = FlightGlobals.ActiveVessel;
            yield return new WaitForSecondsRealtime(5f);
            Part large = v.parts.First(x => x.partInfo.name == "Jibar.FusionReactor.Large"), tank = v.parts.First(x => x.partInfo.name == "Jibar.PelletTank");
            Dictionary<string, double> lr = TweakRead(large), tr = TweakRead(tank);
            Log($"jibar tweak: in orbit: 2x Large reactor {TweakText(lr)} | 2x tank {TweakText(tr)}");
            double tankHolds = tank.Resources.Get(Pellets)?.maxAmount ?? 0, tankHas = tank.Resources.Get(Pellets)?.amount ?? 0;
            double tankWant = at2x.TryGetValue("Jibar.PelletTank", out var t2) ? t2["holds JibarFuelPellets"] : 16000;
            TweakCheck("2x pellet tank in orbit holds the scaled amount", Near(tankHolds, tankWant) && Near(tankHas, tankWant),
                $"{tankHas:F1} of {tankHolds:F1} pellets (VAB at 2x: {tankWant:F1}; as built 2,000)");

            double outWant = lr.TryGetValue("converter out ElectricCharge", out double o) ? o : 0, burnWant = lr.TryGetValue("converter in JibarFuelPellets", out double bw) ? bw : 0;
            ModuleResourceConverter c = large.FindModuleImplementing<ModuleResourceConverter>();
            StopAll(v);
            yield return WaitPhysics(5);
            OpenMenu(large);
            SetAll(v, "ElectricCharge", 0);
            c.StartResourceConverter();
            yield return WaitPhysics(1);
            double ut0 = Planetarium.GetUniversalTime(), ec0 = Amount(v, "ElectricCharge"), pl0 = Amount(v, Pellets);
            yield return WaitPhysics(4);
            double dt = Planetarium.GetUniversalTime() - ut0, ec = (Amount(v, "ElectricCharge") - ec0) / dt, pl = (pl0 - Amount(v, Pellets)) / dt;
            double load = large.Resources.Get(Pellets)?.maxAmount ?? 0;
            TweakCheck("2x Large reactor makes the scaled charge", Math.Abs(ec - outWant) / outWant < 0.02,
                $"{ec:F0} electric charge a second over {dt:F2} game s (scaled rate {outWant:F0}; as built 200,000); charge {Amount(v, "ElectricCharge"):F0} of {Capacity(v, "ElectricCharge"):F0}; status '{c.status}'");
            TweakCheck("2x Large reactor burns the scaled pellets", Math.Abs(pl - burnWant) / burnWant < 0.02,
                $"{pl:E4} pellets a second (scaled rate {burnWant:E4}; as built 2.1735E-004); its own load {load:F0} lasts {load / pl / 21600:F1} Kerbin days " +
                $"(a Kerbin year is 426 days)");
            SetAll(v, "ElectricCharge", 0);
            yield return WaitPhysics(2);
            yield return Shot("jibar-tweak-large-2x-running.png", null);
            CloseMenus();
            StopAll(v);

            try { System.IO.File.Delete(ships + TweakFlightCraft + ".craft"); }
            catch (Exception) { /* left in the test copy's VAB folder: harmless */ }

            Log($"jibar tweak: {(tweakOk ? "ALL AS EXPECTED" : "SOME NOT AS EXPECTED (see above)")}");
            if (!tweakOk) { Fail("jibartweak", "some checks didn't come out as expected"); failed = true; }
        }

        private static Dictionary<string, double> TweakRead(Part p)
        {
            var r = new Dictionary<string, double>
            {
                // TweakScale sets the part's mass to the scaled figure and reports its change from the prefab's: the prefab's mass
                // plus that change is what the VAB shows (part.mass plus it would count the change twice).
                ["mass t"] = p.partInfo.partPrefab.mass + p.GetModuleMass(p.partInfo.partPrefab.mass),
                ["cost"] = p.partInfo.cost + p.GetModuleCosts(p.partInfo.cost),
            };
            foreach (ModuleResourceConverter c in p.Modules.OfType<ModuleResourceConverter>())
            {
                foreach (ResourceRatio x in c.inputList) r["converter in " + x.ResourceName] = x.Ratio;
                foreach (ResourceRatio x in c.outputList) r["converter out " + x.ResourceName] = x.Ratio;
            }

            foreach (PartResource x in p.Resources) r["holds " + x.resourceName] = x.maxAmount;
            ModuleDataTransmitter tx = p.Modules.OfType<ModuleDataTransmitter>().FirstOrDefault(m => m.antennaType != AntennaType.INTERNAL);
            if (tx != null) r["antenna power"] = tx.antennaPower;
            ModuleRCS rcs = p.Modules.OfType<ModuleRCS>().FirstOrDefault();
            if (rcs != null) r["thrust kN"] = rcs.thrusterPower;
            return r;
        }

        private static string TweakText(Dictionary<string, double> r) => string.Join(", ", r.Select(kv => $"{kv.Key} {kv.Value:G6}"));
    }
}
