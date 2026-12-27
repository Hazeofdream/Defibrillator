using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using Comfort.Common;
using UnityEngine;

namespace Defibrillator.Client
{
    internal enum DefibSound
    {
        Deploy,
        Rub,
        Charged,
        Fire
    }

    internal static class DefibSounds
    {
        /// <summary>Length of rub.wav, in seconds.</summary>
        public const float RubLength = 1.056f;

        private static readonly Dictionary<DefibSound, AudioClip> Clips = new();
        private static readonly Dictionary<HeldDefib, (BetterSource Source, float Until)> Rubs = new();

        public static void Play(DefibSound sound, HeldDefib defib)
        {
            try
            {
                if (!Singleton<BetterAudio>.Instantiated)
                {
                    return;
                }

                AudioClip clip = GetClip(sound);
                float volume = Plugin.Volume.Value;
                int range = sound == DefibSound.Fire ? 50 : 25;
                PlayOptions options = PlayOptions.Default;
                options.volume = volume;
                BetterSource source = Singleton<BetterAudio>.Instance.PlayAtPoint(defib.Position, clip,
                    BetterAudio.AudioSourceGroupType.Character, range, ref options);
                if (source == null)
                {
                    return;
                }

                source.SetBaseVolume(volume);
                source.UpdateSourceVolume();
                if (sound == DefibSound.Rub)
                {
                    Rubs[defib] = (source, Time.time + clip.length);
                }
            }
            catch (Exception ex)
            {
                Plugin.Log.LogWarning($"Could not play {sound}: {ex.Message}");
            }
        }

        public static void StopRub(HeldDefib defib)
        {
            // Sources are pooled: once the clip has ended, this one may be playing something else.
            if (Rubs.Remove(defib, out var rub) && rub.Source != null && Time.time < rub.Until - 0.1f)
            {
                rub.Source.Release(0.08f);
            }
        }

        private static AudioClip GetClip(DefibSound sound)
        {
            if (Clips.TryGetValue(sound, out AudioClip clip) && clip != null)
            {
                return clip;
            }

            string name = sound.ToString().ToLowerInvariant();
            using var reader = new BinaryReader(typeof(DefibSounds).Assembly.GetManifestResourceStream(name + ".wav"));
            reader.ReadBytes(12);
            int channels = 1, rate = 48000;
            while (true)
            {
                string chunk = Encoding.ASCII.GetString(reader.ReadBytes(4));
                byte[] data = reader.ReadBytes(reader.ReadInt32());
                if (chunk == "fmt ")
                {
                    channels = BitConverter.ToInt16(data, 2);
                    rate = BitConverter.ToInt32(data, 4);
                }
                else if (chunk == "data")
                {
                    var samples = new float[data.Length / 2];
                    for (int i = 0; i < samples.Length; i++)
                    {
                        samples[i] = BitConverter.ToInt16(data, i * 2) / 32768f;
                    }

                    clip = AudioClip.Create("Defibrillator_" + name, samples.Length / channels, channels, rate, false);
                    clip.SetData(samples, 0);
                    clip.hideFlags = HideFlags.DontUnloadUnusedAsset;
                    return Clips[sound] = clip;
                }
            }
        }
    }
}
