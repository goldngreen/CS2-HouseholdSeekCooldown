using System;
using Colossal.IO.AssetDatabase;
using Game.Modding;
using Game.Settings;

namespace HouseholdSeekCooldown
{
    [FileLocation("ModsSettings/" + nameof(HouseholdSeekCooldown) + "/" + nameof(HouseholdSeekCooldown))]
    public class Setting : ModSetting
    {
        public const string kSection = "Main";
        public const string kDiagnosticsGroup = "Diagnostics";

        private bool m_EnableDiagnostics;

        /// <summary>Raised when the checkbox changes (also on load).</summary>
        public static event Action<bool> DiagnosticsChanged;

        public Setting(IMod mod) : base(mod)
        {
        }

        [SettingsUISection(kSection, kDiagnosticsGroup)]
        public bool EnableDiagnostics
        {
            get => m_EnableDiagnostics;
            set
            {
                m_EnableDiagnostics = value;
                DiagnosticsChanged?.Invoke(value);
            }
        }

        public override void SetDefaults()
        {
            m_EnableDiagnostics = false;
        }
    }
}
