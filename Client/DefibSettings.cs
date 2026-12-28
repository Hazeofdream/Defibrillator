using System;
using System.Text.Json;
using SPTushonka.Common.Http;

namespace Defibrillator.Client
{
    /// <summary>The part of the server's config.json that the client needs.</summary>
    internal sealed class DefibSettings
    {
        public float ChargeSeconds { get; set; } = 3f;
        public float ReviveRange { get; set; } = 2.5f;
        public float KillRange { get; set; } = 1f;

        public static DefibSettings Current { get; private set; } = new();

        public static void Load()
        {
            try
            {
                string json = RequestHandler.GetJson("/defibrillator/config");
                Current = JsonSerializer.Deserialize<DefibSettings>(json,
                    new JsonSerializerOptions { PropertyNameCaseInsensitive = true }) ?? new DefibSettings();
            }
            catch (Exception ex)
            {
                Plugin.Log.LogError($"Could not load the config from the server, is the server mod installed? Using defaults: {ex.Message}");
            }
        }
    }
}
