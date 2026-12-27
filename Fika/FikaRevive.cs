using System.Reflection;
using EFT;
using Fika.Core.Main.Players;
using HarmonyLib;
using UnityEngine;

namespace Defibrillator.Fika
{
    /// <summary>
    /// Finishes Fika's own revive on a downed player, so ragdolls, health, revive limits and headless hosts all behave
    /// as they do for a normal one. Its ReviveInteractable is internal, hence the reflection.
    /// </summary>
    internal static class FikaRevive
    {
        private static readonly FieldInfo Interactable = AccessTools.Field(typeof(ObservedPlayer), "_reviveInteractable");
        private static readonly PropertyInfo BeingRevived = AccessTools.Property(Interactable?.FieldType, "BeingRevived");
        private static readonly MethodInfo GetActions = AccessTools.Method(Interactable?.FieldType, "GetActions");
        private static readonly MethodInfo RevivePlayer = AccessTools.Method(Interactable?.FieldType, "RevivePlayer");

        public static bool IsSupported => BeingRevived != null && GetActions != null && RevivePlayer != null;

        public static bool CanRevive(ObservedPlayer player)
        {
            return IsSupported && player.Downed && Interactable.GetValue(player) is MonoBehaviour interactable &&
                   interactable != null && !(bool)BeingRevived.GetValue(interactable);
        }

        public static void Revive(ObservedPlayer player, GamePlayerOwner owner)
        {
            object interactable = Interactable.GetValue(player);
            GetActions.Invoke(interactable, new object[] { owner }); // tells it who is reviving
            RevivePlayer.Invoke(interactable, new object[] { true });
        }
    }
}
