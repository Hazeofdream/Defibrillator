using System;
using System.IO;
using System.Reflection;
using EFT.InventoryLogic;
using HarmonyLib;
using SPTushonka.Reflection.Patching;
using UnityEngine;

namespace Defibrillator.Client.Patches
{
    internal sealed class ItemIconPatch : ModulePatch
    {
        private static ItemIcon _icon;

        protected override MethodBase GetTargetMethod() => AccessTools.Method(typeof(ItemIconCreator), nameof(ItemIconCreator.GetItemIcon));

        [PatchPrefix]
        private static bool Prefix(Item item, ref ItemIcon __result)
        {
            if (!item.IsDefib())
            {
                return true;
            }

            try
            {
                if (_icon == null || _icon.Sprite == null)
                {
                    _icon = new ItemIcon(IconsHash.GetItemHash(item)) { Sprite = LoadSprite() };
                }

                __result = _icon;
                return false;
            }
            catch (Exception ex)
            {
                Plugin.Log.LogError($"Could not load the icon, using a rendered one: {ex.Message}");
                return true;
            }
        }

        private static Sprite LoadSprite()
        {
            using Stream stream = typeof(ItemIconPatch).Assembly.GetManifestResourceStream("icon.png");
            using var memory = new MemoryStream();
            stream.CopyTo(memory);
            var texture = new Texture2D(2, 2, TextureFormat.RGBA32, false);
            texture.LoadImage(memory.ToArray());
            texture.wrapMode = TextureWrapMode.Clamp;
            texture.hideFlags = HideFlags.DontUnloadUnusedAsset;
            return Sprite.Create(texture, new Rect(0, 0, texture.width, texture.height), Vector2.zero, 100f);
        }
    }
}
