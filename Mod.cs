using Colossal.IO.AssetDatabase;
using Colossal.Logging;
using Game;
using Game.Modding;
using Game.SceneFlow;
using Game.Simulation;

namespace HouseholdSeekCooldown
{
    public class Mod : IMod
    {
        private static readonly ILog s_Log = LogManager.GetLogger(nameof(HouseholdSeekCooldown)).SetShowsErrorsInUI(false);

        public static Setting Settings { get; private set; }

        public void OnLoad(UpdateSystem updateSystem)
        {
            s_Log.Info("OnLoad v4: registering HouseholdSeekCooldownSystem before HouseholdFindPropertySystem");

            Settings = new Setting(this);
            Settings.RegisterInOptionsUI();
            GameManager.instance.localizationManager.AddSource("en-US", new LocaleEN(Settings));
            AssetDatabase.global.LoadSettings(nameof(HouseholdSeekCooldown), Settings, new Setting(this));
            s_Log.Info($"Diagnostics {(Settings.EnableDiagnostics ? "ON" : "off")} (Options > Household Seek Cooldown)");

            updateSystem.UpdateBefore<HouseholdSeekCooldownSystem, HouseholdFindPropertySystem>(SystemUpdatePhase.GameSimulation);
        }

        public void OnDispose()
        {
            if (Settings != null)
            {
                Settings.UnregisterInOptionsUI();
                Settings = null;
            }
            s_Log.Info("OnDispose");
        }
    }
}
