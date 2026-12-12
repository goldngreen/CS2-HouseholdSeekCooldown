using System.Collections.Generic;
using Colossal;

namespace HouseholdSeekCooldown
{
    /// <summary>English texts for the Options page.</summary>
    public class LocaleEN : IDictionarySource
    {
        private readonly Setting m_Setting;

        public LocaleEN(Setting setting)
        {
            m_Setting = setting;
        }

        public IEnumerable<KeyValuePair<string, string>> ReadEntries(IList<IDictionaryEntryError> errors, Dictionary<string, int> indexCounts)
        {
            return new Dictionary<string, string>
            {
                { m_Setting.GetSettingsLocaleID(), "Household Seek Cooldown" },
                { m_Setting.GetOptionTabLocaleID(Setting.kSection), "Main" },
                { m_Setting.GetOptionGroupLocaleID(Setting.kDiagnosticsGroup), "Diagnostics" },
                { m_Setting.GetOptionLabelLocaleID(nameof(Setting.EnableDiagnostics)), "Enable diagnostics" },
                {
                    m_Setting.GetOptionDescLocaleID(nameof(Setting.EnableDiagnostics)),
                    "Counts home searches by kind of household and writes a report to Logs/HouseholdSeekCooldown.log " +
                    "about every 22 game minutes. Costs a little CPU; leave off for normal play. The fix itself works either way."
                },
            };
        }

        public void Unload()
        {
        }
    }
}
