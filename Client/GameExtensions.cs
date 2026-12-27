using System;
using EFT.InventoryLogic;
using Il2CppInterop.Runtime.InteropTypes;

namespace Defibrillator.Client
{
    internal static class GameExtensions
    {
        public const string DefibTemplate = "676e0c51d4f1a27b3c9e8d01";
        public const string BatteryTemplate = "590a358486f77429692b2790";

        /// <summary>Casts by the game's own type; C#'s "as" only sees the type an object was declared as.</summary>
        public static T As<T>(this Il2CppObjectBase value) where T : Il2CppObjectBase
        {
            return value != null && value.Pointer != IntPtr.Zero ? value.TryCast<T>() : null;
        }

        public static bool IsDefib(this Item item) => item != null && item.TemplateId.ToString() == DefibTemplate;
    }
}
