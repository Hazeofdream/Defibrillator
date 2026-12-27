using System;
using BepInEx;
using BepInEx.Configuration;
using BepInEx.Logging;
using BepInEx.Unity.IL2CPP;
using Defibrillator.Client.Patches;
using SPTushonka.Reflection.Il2Cpp;
using SPTushonka.Reflection.Patching;
using UnityEngine;

namespace Defibrillator.Client
{
    [BepInPlugin("com.hazeofdream.defibrillator", "Defibrillator", "1.0.0")]
    [BepInDependency(FikaHeadless, BepInDependency.DependencyFlags.SoftDependency)]
    public sealed class Plugin : BasePlugin
    {
        /// <summary>Loads first when present, so both plugins know they are on a headless host.</summary>
        public const string FikaHeadless = "com.fika.headless";

        internal static new ManualLogSource Log;
        internal static ConfigEntry<Vector3> HandsOffset;
        internal static ConfigEntry<Vector3> WristOffset;
        internal static ConfigEntry<float> ViewBob;
        internal static ConfigEntry<float> Volume;

        public override void Load()
        {
            Log = base.Log;

            // A Fika headless host shows and plays nothing; the Fika add-on only needs the plugin to be there.
            if (IL2CPPChainloader.Instance.Plugins.ContainsKey(FikaHeadless))
            {
                return;
            }

            HandsOffset = Config.Bind("First person", "Position", Vector3.zero,
                "Moves the paddles in view, in metres: x right, y up, z forward.");
            WristOffset = Config.Bind("First person", "Wrist offset", Vector3.zero,
                "Moves the hands on the paddles, in metres: x along the grip, y out of the palm, z along the fingers.");
            ViewBob = Config.Bind("First person", "View bob", 1f,
                new ConfigDescription("Strength of the walking bob.", new AcceptableValueRange<float>(0f, 2f)));
            Volume = Config.Bind("Sound", "Volume", 0.8f,
                new ConfigDescription("Volume of the defibrillator.", new AcceptableValueRange<float>(0f, 1f)));

            DefibSettings.Load();

            Il2CppInjection.RegisterAll(typeof(Plugin).Assembly, Log);
            AddComponent<DefibRunner>();

            Enable(new FireInputPatch());
            Enable(new VisualPassPatch());
            Enable(new FovBatchPatch());
            Enable(new SceneIkEndPatch());
            Enable(new ItemIconPatch());
        }

        private static void Enable(ModulePatch patch)
        {
            try
            {
                patch.Enable();
            }
            catch (Exception ex)
            {
                Log.LogError($"{patch.GetType().Name} could not be applied: {ex}");
            }
        }
    }

    public sealed class DefibRunner : MonoBehaviour
    {
        public DefibRunner(IntPtr pointer) : base(pointer)
        {
        }

        private void Update() => DefibManager.Update();
    }
}
