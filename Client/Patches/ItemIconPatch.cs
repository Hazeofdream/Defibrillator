using System;
using System.Collections.Generic;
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
        private static readonly Dictionary<int, ItemIcon> Icons = new Dictionary<int, ItemIcon>();
        private static Texture2D _texture;

        protected override MethodBase GetTargetMethod() => AccessTools.Method(typeof(ItemIconCreator), nameof(ItemIconCreator.GetItemIcon));

        [PatchPrefix]
        private static bool Prefix(Item item, ref IntVec2 size, ref ItemIcon __result)
        {
            if (!item.IsDefib())
            {
                return true;
            }

            try
            {
                if (!Icons.TryGetValue(size.X, out ItemIcon icon) || icon.Sprite == null)
                {
                    icon = new ItemIcon(IconsHash.GetItemHash(item)) { Sprite = CreateSprite(size.X) };
                    Icons[size.X] = icon;
                }

                __result = icon;
                return false;
            }
            catch (Exception ex)
            {
                Plugin.Log.LogError($"Could not load the icon, using a rendered one: {ex.Message}");
                return true;
            }
        }

        // Item views use the sprite's native size, so it has to match the requested pixels.
        private static Sprite CreateSprite(int width)
        {
            if (_texture == null)
            {
                _texture = LoadTexture();
            }

            return Sprite.Create(_texture, new Rect(0, 0, _texture.width, _texture.height), Vector2.zero, 100f * _texture.width / width);
        }

        private static Texture2D LoadTexture()
        {
            using Stream stream = typeof(ItemIconPatch).Assembly.GetManifestResourceStream("icon.png");
            using var memory = new MemoryStream();
            stream.CopyTo(memory);
            var texture = new Texture2D(2, 2, TextureFormat.RGBA32, true);
            texture.LoadImage(memory.ToArray());
            texture.wrapMode = TextureWrapMode.Clamp;
            texture.hideFlags = HideFlags.DontUnloadUnusedAsset;
            return texture;
        }
    }
}
