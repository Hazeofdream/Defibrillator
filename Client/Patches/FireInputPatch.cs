using System.Reflection;
using EFT;
using EFT.InputSystem;
using HarmonyLib;
using SPTushonka.Reflection.Patching;

namespace Defibrillator.Client.Patches
{
    /// <summary>The rangefinder ignores fire and looks through its lens on alt-fire; the defibrillator does the opposite.</summary>
    internal sealed class FireInputPatch : ModulePatch
    {
        protected override MethodBase GetTargetMethod()
        {
            return AccessTools.Method(typeof(UsableItemInputTranslator), nameof(UsableItemInputTranslator.TranslateCommand));
        }

        [PatchPrefix]
        private static bool Prefix(ECommand command, ref InputNode.ETranslateResult __result)
        {
            if (DefibManager.Local == null)
            {
                return true;
            }

            switch (command)
            {
                case ECommand.ToggleShooting:
                    DefibManager.OnFire();
                    break;
                case ECommand.EndShooting:
                    DefibManager.OnFireReleased();
                    break;
                case ECommand.ToggleAlternativeShooting:
                case ECommand.PressAlternativeShooting:
                case ECommand.EndAlternativeShooting:
                    break;
                default:
                    return true;
            }

            __result = InputNode.ETranslateResult.Ignore;
            return false;
        }
    }
}
