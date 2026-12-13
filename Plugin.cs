// Silksong 4:3: native (Vert+) support for aspect ratios below 16:10.
//
// The game already supports 1.6 (16:10) to 2.39 (21:9) without bars: below 16:9 it keeps the 16:9 width and shows
// more of the level vertically (ForceCameraAspect.AutoScaleViewportShared, heightMult). Anything narrower than 1.6 is
// clamped to 1.6 and letterboxed. This plugin:
//   1. lowers that clamp (default 4:3), so the game's own Vert+ path fills a 4:3 screen;
//   2. makes the camera's vertical scene bounds follow the taller view (they are hard-coded to the 16:9 half-height
//      8.3), so the camera never shows past a room's top or bottom; rooms shorter than the view are centred;
//   3. fixes the "what is on screen" checks that assume an 8.3 half-height (on-screen clamps, Needolin performance
//      regions, memory orbs, an AI edge-distance action).
using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
using BepInEx;
using BepInEx.Configuration;
using BepInEx.Logging;
using HarmonyLib;
using UnityEngine;

namespace Silksong4x3
{
    [BepInPlugin(Guid, "Silksong 4:3", "1.0.0")]
    public class Plugin : BaseUnityPlugin
    {
        public const string Guid = "local.silksong.4x3";

        internal static ManualLogSource Log;
        internal static ConfigEntry<float> MinAspect;
        internal static ConfigEntry<bool> CameraBounds;

        private const float VanillaMinAspect = 1.6f;
        internal const float RefHalfHeight = 8.3f; // Constants.CAM_BOUND_Y: half the view height at 16:9

        private void Awake()
        {
            Log = Logger;
            MinAspect = Config.Bind("General", "MinAspect", 4f / 3f,
                "Narrowest aspect ratio shown without bars (game default 1.6). 4:3 = 1.3333, 5:4 = 1.25.");
            CameraBounds = Config.Bind("General", "CameraBounds", true,
                "Keep the taller view inside each room's top and bottom (and centre it in short rooms).");

            var harmony = new Harmony(Guid);

            harmony.Patch(AccessTools.Method(typeof(ForceCameraAspect), nameof(ForceCameraAspect.AutoScaleViewportShared)),
                transpiler: new HarmonyMethod(typeof(Plugin), nameof(MinAspectTranspiler)));

            // Camera bounds: the 8.3 limit becomes the scene-aware half-height.
            int bounds = PatchConstant(harmony, nameof(BoundsTranspiler),
                typeof(CameraController), typeof(CameraTarget), typeof(CameraLockArea));
            // Visibility checks: the 8.3 becomes the true visible half-height.
            int view = PatchConstant(harmony, nameof(ViewTranspiler),
                typeof(ClampPositionToCamera), typeof(MemoryOrbGroup), typeof(MemoryOrbSource),
                typeof(HutongGames.PlayMaker.Actions.CheckHeroPerformanceRegionBase),
                typeof(HutongGames.PlayMaker.Actions.GetCameraXEdgeDistanceForwardMin));

            Log.LogInfo($"min aspect {MinAspect.Value:0.####}, camera bounds {(CameraBounds.Value ? "on" : "off")}; " +
                        $"patched {bounds} bound and {view} view methods");
            if (bounds == 0) Log.LogError("no camera bound constant found; game updated? the view may pass room edges");

            // Scene bounds are computed on scene load; recompute them when the view height changes mid-scene
            // (resolution change in the options menu).
            ForceCameraAspect.MainCamHeightMultChanged += RefreshBounds;

            MenuOptions.Install(harmony);
        }

        private static readonly MethodInfo GetTilemapInfo = AccessTools.Method(typeof(CameraController), "GetTilemapInfo");
        private static readonly FieldInfo AspectLastX = AccessTools.Field(typeof(ForceCameraAspect), "lastX");
        private static float lastHeightMult = -1f;

        private static void RefreshBounds(float heightMult)
        {
            if (Mathf.Approximately(heightMult, lastHeightMult)) return;
            bool first = lastHeightMult < 0f;
            lastHeightMult = heightMult;
            if (!first) ApplyBounds();
        }

        // Recomputes the current room's camera bounds (after a view height or Camera Room Lock change).
        internal static void ApplyBounds()
        {
            if (GetTilemapInfo == null) return;
            var gc = GameCameras.SilentInstance;
            if (gc == null || gc.cameraController == null) return;
            try { GetTilemapInfo.Invoke(gc.cameraController, null); }
            catch (Exception e) { Log.LogDebug($"bounds refresh skipped: {e.InnerException?.Message ?? e.Message}"); }
        }

        // Makes the game recompute its viewport now (it normally does only when the window size changes); the view
        // height change then refreshes the bounds through MainCamHeightMultChanged.
        internal static void ApplyAspect()
        {
            var gc = GameCameras.SilentInstance;
            if (gc != null && gc.forceCameraAspect != null && AspectLastX != null)
                AspectLastX.SetValue(gc.forceCameraAspect, -1);
        }

        private static bool IsConst(CodeInstruction ci, float value) =>
            ci.opcode == OpCodes.Ldc_R4 && ci.operand is float f && f == value;

        // Patches every method (nested/compiler-generated types included) of the given types that loads 8.3f.
        private static int PatchConstant(Harmony harmony, string transpiler, params Type[] types)
        {
            int count = 0;
            var tr = new HarmonyMethod(typeof(Plugin), transpiler);
            foreach (var type in types.SelectMany(t => new[] { t }.Concat(AllNested(t))))
            {
                foreach (var m in type.GetMethods(AccessTools.all).Cast<MethodBase>()
                             .Concat(type.GetConstructors(AccessTools.all)))
                {
                    if (m.DeclaringType != type || m.IsAbstract || m.ContainsGenericParameters) continue;
                    List<CodeInstruction> body;
                    try { body = PatchProcessor.GetOriginalInstructions(m); }
                    catch { continue; }
                    if (!body.Any(ci => IsConst(ci, RefHalfHeight))) continue;
                    harmony.Patch(m, transpiler: tr);
                    count++;
                }
            }
            return count;
        }

        private static IEnumerable<Type> AllNested(Type t) =>
            t.GetNestedTypes(AccessTools.all).SelectMany(n => new[] { n }.Concat(AllNested(n)));

        private static IEnumerable<CodeInstruction> MinAspectTranspiler(IEnumerable<CodeInstruction> instructions)
        {
            bool done = false;
            foreach (var ci in instructions)
            {
                if (!done && IsConst(ci, VanillaMinAspect))
                {
                    done = true;
                    yield return new CodeInstruction(OpCodes.Call, AccessTools.Method(typeof(Fix), nameof(Fix.MinAspect))).MoveLabelsFrom(ci);
                    continue;
                }
                yield return ci;
            }
            if (!done) Log.LogError("AutoScaleViewportShared: 1.6 clamp not found; game updated? aspect unchanged");
        }

        private static IEnumerable<CodeInstruction> BoundsTranspiler(IEnumerable<CodeInstruction> instructions, MethodBase original)
        {
            // Inside CameraController's own instance methods, pass `this` (its sceneHeight is current even while
            // GameCameras is still being set up); elsewhere look the controller up.
            bool self = original.DeclaringType == typeof(CameraController) && !original.IsStatic;
            var withCtrl = AccessTools.Method(typeof(Fix), nameof(Fix.BoundHalfHeightFor));
            var global = AccessTools.Method(typeof(Fix), nameof(Fix.BoundHalfHeight));
            foreach (var ci in instructions)
            {
                if (IsConst(ci, RefHalfHeight))
                {
                    if (self)
                    {
                        yield return new CodeInstruction(OpCodes.Ldarg_0).MoveLabelsFrom(ci);
                        yield return new CodeInstruction(OpCodes.Call, withCtrl);
                    }
                    else
                    {
                        yield return new CodeInstruction(OpCodes.Call, global).MoveLabelsFrom(ci);
                    }
                    continue;
                }
                yield return ci;
            }
        }

        private static IEnumerable<CodeInstruction> ViewTranspiler(IEnumerable<CodeInstruction> instructions)
        {
            var view = AccessTools.Method(typeof(Fix), nameof(Fix.ViewHalfHeight));
            foreach (var ci in instructions)
            {
                if (IsConst(ci, RefHalfHeight))
                {
                    yield return new CodeInstruction(OpCodes.Call, view).MoveLabelsFrom(ci);
                    continue;
                }
                yield return ci;
            }
        }
    }

    public static class Fix
    {
        public static float MinAspect() => Mathf.Clamp(Plugin.MinAspect.Value, 1f, 1.6f);

        private static float HeightMult()
        {
            float hm = ForceCameraAspect.CurrentMainCamHeightMult;
            return hm < 1f ? 1f : hm;
        }

        // Half the visible height in world units at the gameplay plane.
        public static float ViewHalfHeight() => Plugin.RefHalfHeight * HeightMult();

        public static float BoundHalfHeightFor(CameraController cc)
        {
            if (!Plugin.CameraBounds.Value) return Plugin.RefHalfHeight;
            float h = ViewHalfHeight();
            if (cc != null && cc.sceneHeight > 0f)
                h = Mathf.Min(h, Mathf.Max(Plugin.RefHalfHeight, cc.sceneHeight / 2f)); // short room: centre it
            return h;
        }

        public static float BoundHalfHeight()
        {
            var gc = GameCameras.SilentInstance;
            return BoundHalfHeightFor(gc != null ? gc.cameraController : null);
        }
    }
}
