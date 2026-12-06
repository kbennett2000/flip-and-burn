using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using UnityEngine;

namespace FlipAndBurn.TestHarness
{
    // Kris's Jibar Deuterium Maker (GameData/JibarIndustries/Parts/Resources/JibarDeuteriumMaker, not part of Flip and Burn):
    // electric charge in, Liquid Deuterium out. On a copy of the test copy's Bebop Refueller with a Large Jibar Fusion
    // Reactor and the maker on its top docking port ("Jibar Deuterium Bebop", Ships/SPH): what it makes and draws, whether
    // the reactor keeps up, the tanks' cooling powered and unpowered (boil-off), a fill from empty under time warp, and the
    // maker at half size under TweakScale. Test copy only. Only when asked: "jibardeuterium".
    public partial class TestHarness
    {
        private const string DeutCraft = "Jibar Deuterium Bebop", DeutHalfCraft = "Jibar Deuterium Bebop Half";
        private const string Deut = "LqdDeuterium", DeutMaker = "Jibar.DeuteriumMaker", DeutReactor = "Jibar.FusionReactor.Large";
        private const double DeutOut = 7.54, DeutIn = 180_000, ReactorOut = 200_000, BebopHolds = 81_421.875;
        private const double TankTemp = 234.83; // K: the Bebop Refueller's tanks in the test copy's save
        private bool deutOk = true;

        private void DeutCheck(string what, bool ok, string detail)
        {
            Log($"jibar deuterium: {what}: {(ok ? "AS EXPECTED" : "NOT AS EXPECTED")}: {detail}");
            if (!ok) deutOk = false;
        }

        private IEnumerator ProofJibarDeuterium()
        {
            // ---- 1. loaded
            PartResourceDefinition def = PartResourceLibrary.Instance.GetDefinition(Deut);
            AvailablePart ap = PartLoader.getPartInfoByName(DeutMaker);
            if (def == null || ap == null) { Fail("jibardeuterium", def == null ? "no LqdDeuterium resource" : DeutMaker + " didn't load"); failed = true; yield break; }
            Log($"jibar deuterium: resource {def.name} '{def.displayName}', density {def.density}, flow {def.resourceFlowMode}");
            Dictionary<string, double> pr = TweakRead(ap.partPrefab);
            PartModule[] ts = ap.partPrefab.Modules.Cast<PartModule>().Where(m => m.moduleName == "TweakScale").ToArray();
            DeutCheck("the part loaded", ap.title == "Jibar Deuterium Maker" && Near(pr["converter in ElectricCharge"], DeutIn) && Near(pr["converter out " + Deut], DeutOut) && ts.Length == 1,
                $"'{ap.title}' by {ap.manufacturer}, {ap.category}; {TweakText(pr)}; {ts.Length} TweakScale modules" +
                (ts.Length > 0 ? $" (type {ts[0].GetType().GetProperty("ScaleType")?.GetValue(ts[0])}, defaultScale {Get(ts[0], "defaultScale")})" : ""));
            if (CheatOptions.InfiniteElectricity) Log("jibar deuterium: WARNING: infinite electricity is on; the tanks' cooling would never lack power");

            // ---- 2. the SPH: the craft, the maker's menu, the maker at half size
            ConfigNode node = GamePersistence.LoadSFSFile(SaveFile, SaveFolder);
            Game game = GamePersistence.LoadGameCfg(node, SaveFolder, true, false);
            HighLogic.CurrentGame = game;
            GamePersistence.UpdateScenarioModules(game);
            GameEvents.onGameStatePostLoad.Fire(node);
            HighLogic.SaveFolder = SaveFolder;
            EditorDriver.StartupBehaviour = EditorDriver.StartupBehaviours.START_CLEAN;
            EditorDriver.editorFacility = EditorFacility.SPH;
            HighLogic.LoadScene(GameScenes.EDITOR);
            float until = Time.realtimeSinceStartup + 180;
            while (!(HighLogic.LoadedSceneIsEditor && EditorLogic.fetch != null))
            {
                if (Time.realtimeSinceStartup > until) { Fail("jibardeuterium", "the editor didn't open"); failed = true; yield break; }
                yield return new WaitForSecondsRealtime(0.5f);
            }

            yield return new WaitForSecondsRealtime(5f);
            string ships = KSPUtil.ApplicationRootPath + "saves/" + SaveFolder + "/Ships/SPH/";
            EditorLogic.LoadShipFromFile(ships + DeutCraft + ".craft");
            yield return new WaitForSecondsRealtime(4f);
            Part ep = EditorLogic.fetch.ship?.parts.FirstOrDefault(x => x.partInfo.name == DeutMaker);
            if (ep == null) { Fail("jibardeuterium", "the maker isn't on the test craft in the SPH"); failed = true; yield break; }
            Log($"jibar deuterium: SPH: '{EditorLogic.fetch.ship.shipName}', {EditorLogic.fetch.ship.parts.Count} parts, " +
                $"{Deut} {EditorLogic.fetch.ship.parts.Sum(p => p.Resources.Get(Deut)?.maxAmount ?? 0):F3} capacity");
            UIPartActionController.Instance.SpawnPartActionWindow(ep);
            yield return new WaitForSecondsRealtime(2f);
            yield return Shot("jibar-deuterium-sph.png", null);
            UIPartActionController.Instance.Deselect(true);

            PartModule scaler = ep.Modules.Cast<PartModule>().FirstOrDefault(m => m.moduleName == "TweakScale");
            if (scaler == null) DeutCheck("TweakScale in the SPH", false, "no TweakScale module on the maker");
            else
            {
                FieldInfo tweak = scaler.GetType().GetField("tweakScale");
                float baseScale = Convert.ToSingle(Get(scaler, "defaultScale"));
                Dictionary<string, double> b = TweakRead(ep);
                tweak.SetValue(scaler, baseScale * 0.5f);
                yield return new WaitForSecondsRealtime(2f);
                Dictionary<string, double> h = TweakRead(ep);
                double f3 = 0.125;
                DeutCheck("the maker at half size (1.25 m) in the SPH", Near(h["converter in ElectricCharge"], b["converter in ElectricCharge"] * f3) &&
                                                                         Near(h["converter out " + Deut], b["converter out " + Deut] * f3) && Near(h["mass t"], b["mass t"] * f3),
                    $"as built {baseScale} m: {TweakText(b)} | at {baseScale * 0.5f} m: {TweakText(h)} (TweakScale's stock rules: x0.125 for all three)");
                UIPartActionController.Instance.SpawnPartActionWindow(ep);
                yield return new WaitForSecondsRealtime(2f);
                yield return Shot("jibar-deuterium-sph-half.png", null);
                UIPartActionController.Instance.Deselect(true);
                EditorLogic.fetch.ship.shipName = DeutHalfCraft;
                EditorLogic.fetch.ship.SaveShip().Save(ships + DeutHalfCraft + ".craft");
                yield return new WaitForSecondsRealtime(1f);
            }

            // ---- 3. in orbit
            var host = new Flown();
            yield return FlyFromSave(SaveFile, ElectricShip, host, false);
            if (!host.Ok) yield break;
            yield return new WaitForSecondsRealtime(3f);
            CelestialBody kerbin = FlightGlobals.Bodies.First(x => x.bodyName == "Kerbin");
            ProtoVessel spawned;
            try { spawned = SpawnInOrbit(ships + DeutCraft + ".craft", DeutCraft, kerbin, 700_000); }
            catch (Exception e) { Fail("jibardeuterium", "couldn't put the test craft in orbit: " + e); failed = true; yield break; }
            yield return SwitchTo(spawned, "jibardeuterium");
            if (failed) yield break;
            Vessel v = FlightGlobals.ActiveVessel;
            yield return new WaitForSecondsRealtime(5f);
            Part maker = v.parts.First(x => x.partInfo.name == DeutMaker), reactor = v.parts.First(x => x.partInfo.name == DeutReactor);
            ModuleResourceConverter mc = maker.FindModuleImplementing<ModuleResourceConverter>(), rc = reactor.FindModuleImplementing<ModuleResourceConverter>();
            double holds = Capacity(v, Deut);
            DeutCheck("the Bebop copy holds the Bebop Refueller's Liquid Deuterium", Math.Abs(holds - BebopHolds) < 0.01,
                $"{holds:F3} units in {v.parts.Count(p => p.Resources.Get(Deut) != null)} parts ({v.parts.Count} parts)");
            WarmTanks(v);
            yield return WaitPhysics(30);

            // a. what the maker makes and draws, and whether the reactor keeps up (charge emptied before each reading)
            SetAll(v, Deut, holds / 2);
            StopAll(v);
            yield return WaitPhysics(5);
            (double ecR, double dR, double tR) = default((double, double, double));
            yield return DeutRate(v, rc, null, r => (ecR, dR, tR) = r);
            (double ecB, double dB, double tB) = default((double, double, double));
            yield return DeutRate(v, rc, mc, r => (ecB, dB, tB) = r);
            double draw = ecR - ecB;
            Log($"jibar deuterium: reactor alone: charge {ecR:F0} a second, deuterium {dR:F4} a second over {tR:F2} game s");
            Log($"jibar deuterium: reactor and maker: charge {ecB:F0} a second, deuterium {dB:F4} a second over {tB:F2} game s; maker status '{mc.status}'");
            DeutCheck("the maker makes 7.54 Liquid Deuterium a second", Math.Abs(dB - DeutOut) / DeutOut < 0.02, $"{dB:F4} a second ({dB * 3600:F0} an hour)");
            DeutCheck("the maker draws 180,000 electric charge a second", Math.Abs(draw - DeutIn) / DeutIn < 0.02, $"{draw:F0} a second (reactor alone {ecR:F0}, with the maker {ecB:F0})");
            DeutCheck("the Large reactor keeps up with the maker", ecB > 0 && Math.Abs(ecR - ReactorOut) / ReactorOut < 0.02,
                $"{ecB:F0} a second left over for the rest of the ship with both running (reactor makes {ecR:F0})");
            Frame(v, 0.15f, 0.8f, 0.6f);
            OpenMenu(maker);
            yield return new WaitForSecondsRealtime(2f);
            yield return Shot("jibar-deuterium-running.png", null);
            CloseMenus();

            // b. the tanks' cooling with the reactor running and the maker off: power, boil-off, deuterium over 10 game s
            mc.StopResourceConverter();
            WarmTanks(v);
            yield return WaitPhysics(20);
            double d0 = Amount(v, Deut), u0 = Planetarium.GetUniversalTime();
            yield return WaitPhysics(500);
            double dP = (Amount(v, Deut) - d0) / (Planetarium.GetUniversalTime() - u0);
            string cooledText = CryoText(v, out double boilPowered, out double reqPowered, out double gotPowered);
            DeutCheck("powered tanks lose no deuterium", boilPowered <= 1e-9 && Math.Abs(dP) < 1e-6 && gotPowered >= reqPowered * 0.99,
                $"{dP:E3} a second change; cooling {cooledText}");

            // c. no power: reactor off, charge kept at zero every physics frame, 10 game s
            StopAll(v);
            WarmTanks(v);
            for (int i = 0; i < 20; i++) { SetAll(v, "ElectricCharge", 0); yield return new WaitForFixedUpdate(); }
            d0 = Amount(v, Deut);
            u0 = Planetarium.GetUniversalTime();
            for (int i = 0; i < 500; i++) { SetAll(v, "ElectricCharge", 0); yield return new WaitForFixedUpdate(); }
            double dU = (d0 - Amount(v, Deut)) / (Planetarium.GetUniversalTime() - u0);
            string warmText = CryoText(v, out double boilUnpowered, out _, out _);
            Log($"jibar deuterium: unpowered tanks: losing {dU:E4} a second ({dU * 3600:F2} an hour, {dU * 21600:F1} a Kerbin day); cooling {warmText}; " +
                $"the maker makes {DeutOut} a second, {DeutOut / Math.Max(dU, 1e-12):F0}x that");
            DeutCheck("unpowered tanks boil off, far slower than the maker makes it", dU > 0 && dU < DeutOut / 100, $"{dU:E4} a second against {DeutOut}");

            // d. from empty to full under time warp (1,000x), reactor and maker running
            SetAll(v, Deut, 0);
            SetAll(v, "ElectricCharge", Capacity(v, "ElectricCharge"));
            WarmTanks(v);
            rc.StartResourceConverter();
            mc.StartResourceConverter();
            yield return WaitPhysics(10);
            double ut0 = Planetarium.GetUniversalTime(), start = Amount(v, Deut);
            var samples = new List<(double ut, double amount)>();
            TimeWarp.SetRate(5, true);
            until = Time.realtimeSinceStartup + 120;
            double fullAt = double.NaN;
            string warpCooling = null;
            while (Time.realtimeSinceStartup < until)
            {
                yield return new WaitForSecondsRealtime(0.1f);
                double ut = Planetarium.GetUniversalTime(), a = Amount(v, Deut);
                samples.Add((ut, a));
                if (warpCooling == null && a > holds / 2) warpCooling = CryoText(v, out _, out _, out _);
                if (a >= holds - 0.01) { fullAt = ut; break; }
            }

            TimeWarp.SetRate(0, true);
            until = Time.realtimeSinceStartup + 30;
            while (v.packed && Time.realtimeSinceStartup < until) yield return new WaitForSecondsRealtime(0.5f);
            (double ut, double amount) lo = samples.FirstOrDefault(s => s.amount >= 0.1 * holds), hi = samples.LastOrDefault(s => s.amount <= 0.9 * holds);
            double warpRate = hi.ut > lo.ut ? (hi.amount - lo.amount) / (hi.ut - lo.ut) : double.NaN;
            double fillTime = fullAt - ut0, wantTime = BebopHolds / DeutOut;
            Log($"jibar deuterium: warp fill: started at {start:F1}, {samples.Count} samples; 10 % to 90 % at {warpRate:F4} a second; mid-fill cooling {warpCooling}; " +
                $"maker status '{mc.status}'; at the end {Amount(v, Deut):F1} of {holds:F1}");
            DeutCheck("empty to full under time warp in about 3 game hours", !double.IsNaN(fillTime) && Math.Abs(fillTime - wantTime) / wantTime < 0.03,
                $"{fillTime:F0} game s ({fillTime / 3600:F3} h; expected {wantTime:F0} s, {wantTime / 3600:F3} h); rate {warpRate:F4} a second");
            StopAll(v);

            // e. the half-size maker in orbit (made in the SPH above)
            if (System.IO.File.Exists(ships + DeutHalfCraft + ".craft"))
            {
                try { spawned = SpawnInOrbit(ships + DeutHalfCraft + ".craft", DeutHalfCraft, kerbin, 720_000); }
                catch (Exception e) { DeutCheck("half-size maker in orbit", false, "couldn't put it in orbit: " + e.Message); spawned = null; }
                if (spawned != null)
                {
                    yield return SwitchTo(spawned, "jibardeuterium");
                    if (failed) yield break;
                    Vessel hv = FlightGlobals.ActiveVessel;
                    yield return new WaitForSecondsRealtime(5f);
                    Part hm = hv.parts.First(x => x.partInfo.name == DeutMaker);
                    ModuleResourceConverter hmc = hm.FindModuleImplementing<ModuleResourceConverter>(),
                        hrc = hv.parts.First(x => x.partInfo.name == DeutReactor).FindModuleImplementing<ModuleResourceConverter>();
                    Dictionary<string, double> hr = TweakRead(hm);
                    SetAll(hv, Deut, Capacity(hv, Deut) / 2);
                    StopAll(hv);
                    WarmTanks(hv);
                    yield return WaitPhysics(20);
                    (double hecR, double hdR, double htR) = default((double, double, double));
                    yield return DeutRate(hv, hrc, null, r => (hecR, hdR, htR) = r);
                    (double hecB, double hdB, double htB) = default((double, double, double));
                    yield return DeutRate(hv, hrc, hmc, r => (hecB, hdB, htB) = r);
                    double hdraw = hecR - hecB;
                    DeutCheck("the half-size maker in orbit makes and draws an eighth", Math.Abs(hdB - DeutOut / 8) / (DeutOut / 8) < 0.02 && Math.Abs(hdraw - DeutIn / 8) / (DeutIn / 8) < 0.02,
                        $"{hdB:F4} deuterium a second (expected {DeutOut / 8:F4}), {hdraw:F0} charge a second (expected {DeutIn / 8:F0}); part reads {TweakText(hr)}");
                    Frame(hv, 0.15f, 0.8f, 0.6f);
                    OpenMenu(hm);
                    yield return new WaitForSecondsRealtime(2f);
                    yield return Shot("jibar-deuterium-half-running.png", null);
                    CloseMenus();
                    StopAll(hv);
                }

                try { System.IO.File.Delete(ships + DeutHalfCraft + ".craft"); }
                catch (Exception) { /* left in the test copy's SPH folder: harmless */ }
            }

            Log($"jibar deuterium: {(deutOk ? "ALL AS EXPECTED" : "SOME NOT AS EXPECTED (see above)")}");
            if (!deutOk) { Fail("jibardeuterium", "some checks didn't come out as expected"); failed = true; }
        }

        // Charge and deuterium a second over 5 physics frames: reactor running (charge emptied first), maker too if given.
        private static IEnumerator DeutRate(Vessel v, ModuleResourceConverter reactor, ModuleResourceConverter maker, Action<(double, double, double)> done)
        {
            SetAll(v, "ElectricCharge", 0);
            if (!reactor.IsActivated) reactor.StartResourceConverter();
            if (maker != null && !maker.IsActivated) maker.StartResourceConverter();
            yield return WaitPhysics(2);
            SetAll(v, "ElectricCharge", 0);
            yield return WaitPhysics(1);
            double ut0 = Planetarium.GetUniversalTime(), ec0 = Amount(v, "ElectricCharge"), d0 = Amount(v, Deut);
            yield return WaitPhysics(5);
            double dt = Planetarium.GetUniversalTime() - ut0;
            done(((Amount(v, "ElectricCharge") - ec0) / dt, (Amount(v, Deut) - d0) / dt, dt));
        }

        // The Bebop Refueller's tanks sit at about 235 K in the save; a craft put in orbit by the harness starts its parts at 1 K,
        // where KSP Interstellar's cooling needs no power and nothing boils off.
        private static void WarmTanks(Vessel v)
        {
            foreach (Part p in v.parts.Where(p => p.Resources.Get(Deut) != null))
            {
                p.temperature = TankTemp;
                p.skinTemperature = TankTemp;
            }
        }

        // KSP Interstellar's cryostats for Liquid Deuterium: power wanted and got (kW, i.e. electric charge a second), boil-off now.
        private static string CryoText(Vessel v, out double boil, out double req, out double got)
        {
            boil = req = got = 0;
            int n = 0;
            double maxBoil = 0, temp = 0;
            foreach (PartModule m in v.parts.SelectMany(p => p.Modules.Cast<PartModule>()).Where(m => m.moduleName == "ModuleStorageCryostat" && (string)AnyField(m, "resourceName") == Deut))
            {
                n++;
                boil += Convert.ToDouble(AnyField(m, "currentBoiloff") ?? 0.0);
                maxBoil += Convert.ToDouble(AnyField(m, "maxBoiloff") ?? 0.0);
                req += Convert.ToDouble(AnyField(m, "currentPowerReq") ?? 0.0);
                got += Convert.ToDouble(AnyField(m, "receivedPowerKw") ?? 0.0);
                temp += m.part.temperature;
            }

            return $"{n} Liquid Deuterium cryostats at {(n > 0 ? temp / n : 0):F1} K: power wanted {req:F3} kW, got {got:F3} kW, boil-off {boil:E4} a second " +
                   $"(at no power {maxBoil:E4} a second)";
        }

        private static object AnyField(object o, string name)
        {
            for (Type t = o.GetType(); t != null; t = t.BaseType)
            {
                FieldInfo f = t.GetField(name, BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly);
                if (f != null) return f.GetValue(o);
            }

            return null;
        }
    }
}
