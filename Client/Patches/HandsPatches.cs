using System.Reflection;
using EFT;
using HarmonyLib;
using SPTushonka.Reflection.Patching;

namespace Defibrillator.Client.Patches
{
    internal sealed class VisualPassPatch : ModulePatch
    {
        protected override MethodBase GetTargetMethod() => AccessTools.Method(typeof(Player), nameof(Player.VisualPass));

        [PatchPostfix]
        private static void Postfix(Player __instance)
        {
            HeldDefib local = DefibManager.Local;
            if (local == null || __instance == null || !__instance.IsYourPlayer)
            {
                return;
            }

            if (__instance.FirstPersonPointOfView)
            {
                PaddleHands.PoseFirstPerson(local);
            }
            else
            {
                PaddleHands.PoseThirdPerson(__instance);
            }
        }
    }

    internal sealed class FovBatchPatch : ModulePatch
    {
        protected override MethodBase GetTargetMethod() => AccessTools.Method(typeof(Player), nameof(Player.ExecuteLocalSceneFovBatch));

        [PatchPrefix]
        private static void Prefix() => PaddleHands.BeforeFov();

        [PatchPostfix]
        private static void Postfix() => PaddleHands.AfterFov();
    }

    /// <summary>Covers frames without a FOV step.</summary>
    internal sealed class SceneIkEndPatch : ModulePatch
    {
        protected override MethodBase GetTargetMethod() => AccessTools.Method(typeof(Player), nameof(Player.EndLocalSceneIkLateUpdate));

        [PatchPostfix]
        private static void Postfix(Player player)
        {
            if (player != null && player.IsYourPlayer)
            {
                PaddleHands.BeforeFov();
                PaddleHands.AfterFov();
            }
        }
    }
}
