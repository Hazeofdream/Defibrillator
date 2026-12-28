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
        RubLoop,
        Charged,
        ChargedLoop,
        Fire
    }

    internal static class DefibSounds
    {
        /// <summary>Length of rub_loop.wav, in seconds. It has three strokes.</summary>
        public const float RubLoopLength = 0.6048f;

        /// <summary>Length of charged_start.wav, in seconds.</summary>
        public const float ChargedStartLength = 0.54f;

        /// <summary>How long charged_start.wav fades out at its end, while the hum fades in.</summary>
        public const float ChargedFade = 0.08f;

        private static readonly Dictionary<DefibSound, AudioClip> Clips = new();

        /// <summary>A loop plays until it is given to <see cref="Stop"/>.</summary>
        public static BetterSource Play(DefibSound sound, HeldDefib defib)
        {
            try
            {
                if (!Singleton<BetterAudio>.Instantiated)
                {
                    return null;
                }

                AudioClip clip = GetClip(sound);
                float volume = Plugin.Volume.Value;
                int range = sound == DefibSound.Fire ? 50 : 25;
                PlayOptions options = PlayOptions.Default;
                options.volume = volume;
                options.isLooped = sound is DefibSound.RubLoop or DefibSound.ChargedLoop;
                BetterSource source = Singleton<BetterAudio>.Instance.PlayAtPoint(defib.Position, clip,
                    BetterAudio.AudioSourceGroupType.Character, range, ref options);
                if (source != null)
                {
                    source.SetBaseVolume(volume);
                    source.UpdateSourceVolume();
                    if (sound == DefibSound.ChargedLoop)
                    {
                        source.VolumeFadeIn(ChargedFade);
                    }
                }

                return source;
            }
            catch (Exception ex)
            {
                Plugin.Log.LogWarning($"Could not play {sound}: {ex.Message}");
                return null;
            }
        }

        public static void Stop(BetterSource source) => source.Release(0.08f);

        private static AudioClip GetClip(DefibSound sound)
        {
            if (Clips.TryGetValue(sound, out AudioClip clip) && clip != null)
            {
                return clip;
            }

            string name = sound switch
            {
                DefibSound.RubLoop => "rub_loop",
                DefibSound.Charged => "charged_start",
                DefibSound.ChargedLoop => "charged_loop",
                _ => sound.ToString().ToLowerInvariant()
            };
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
