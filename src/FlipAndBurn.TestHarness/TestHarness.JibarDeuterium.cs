using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using UnityEngine;

namespace FlipAndBurn.TestHarness
{
    // Kris's Jibar Deuterium Maker (GameData/JibarIndustries/Parts/Resources/JibarDeuteriumMaker, not part of Flip and Burn):
    // electric charge in, Liquid Deuterium out. A light check: the part loads; TweakScale offers half size in the SPH; on a copy
    // of the test copy's Bebop Refueller with a Large Jibar Fusion Reactor and the maker on its top docking port ("Jibar
    // Deuterium Bebop", Ships/SPH) its menu shows it running and the tanks fill at about the planned rate at 1x and over a
    // short warp. Test copy only. Only when asked: "jibardeuterium".
    public partial class TestHarness
    {
        private const string DeutCraft = "Jibar Deuterium Bebop";
        private const string Deut = "LqdDeuterium", DeutMaker = "Jibar.DeuteriumMaker", DeutReactor = "Jibar.FusionReactor.Large";
        private const double DeutOut = 7.54, DeutIn = 180_000;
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
            // KSP Interstellar's fuel-switch tanks set their contents for a while after the craft loads: wait, drain, and check it stays
            yield return new WaitForSecondsRealtime(15f);
            Part maker = v.parts.First(x => x.partInfo.name == DeutMaker), reactor = v.parts.First(x => x.partInfo.name == DeutReactor);
            ModuleResourceConverter mc = maker.FindModuleImplementing<ModuleResourceConverter>(), rc = reactor.FindModuleImplementing<ModuleResourceConverter>();
            double holds = Capacity(v, Deut);
            StopAll(v);
            SetAll(v, Deut, 0);
            yield return new WaitForSecondsRealtime(3f);
            double drained = Amount(v, Deut);
            Log($"jibar deuterium: in orbit: {holds:F3} capacity in {v.parts.Count(p => p.Resources.Get(Deut) != null)} parts; drained to {drained:F1} (3 s later)");

            // the maker running at 1x, its menu
            rc.StartResourceConverter();
            mc.StartResourceConverter();
            yield return new WaitForSecondsRealtime(2f);
            double d0 = Amount(v, Deut), u0 = Planetarium.GetUniversalTime();
            yield return new WaitForSecondsRealtime(3f);
            double rate1 = (Amount(v, Deut) - d0) / (Planetarium.GetUniversalTime() - u0);
            DeutCheck("at 1x the tanks fill at about 7.54 a second", Math.Abs(rate1 - DeutOut) / DeutOut < 0.03,
                $"{rate1:F4} a second over {Planetarium.GetUniversalTime() - u0:F1} game s; maker '{mc.status}', reactor '{rc.status}'");
            Frame(v, 0.15f, 0.8f, 0.6f);
            OpenMenu(maker);
            yield return new WaitForSecondsRealtime(2f);
            yield return Shot("jibar-deuterium-running.png", null);
            CloseMenus();

            // a short warp (1,000x, about 2 real seconds)
            d0 = Amount(v, Deut);
            u0 = Planetarium.GetUniversalTime();
            TimeWarp.SetRate(5, true);
            yield return new WaitForSecondsRealtime(3f);
            TimeWarp.SetRate(0, true);
            until = Time.realtimeSinceStartup + 30;
            while (v.packed && Time.realtimeSinceStartup < until) yield return new WaitForSecondsRealtime(0.5f);
            double warpDt = Planetarium.GetUniversalTime() - u0, warpRate = (Amount(v, Deut) - d0) / warpDt;
            DeutCheck("over a short warp the tanks fill at about 7.54 a second", Math.Abs(warpRate - DeutOut) / DeutOut < 0.03,
                $"{d0:F0} -> {Amount(v, Deut):F0} over {warpDt:F0} game s: {warpRate:F4} a second; full in {holds / warpRate / 3600:F2} game hours from empty");
            StopAll(v);

            Log($"jibar deuterium: {(deutOk ? "ALL AS EXPECTED" : "SOME NOT AS EXPECTED (see above)")}");
            if (!deutOk) { Fail("jibardeuterium", "some checks didn't come out as expected"); failed = true; }
        }
    }
}
