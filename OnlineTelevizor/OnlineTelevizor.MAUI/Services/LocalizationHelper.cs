using OnlineTelevizor.Resources.Strings;
using System.Collections.Generic;
using System.Globalization;

namespace OnlineTelevizor.Services
{
    public class LanguageOption
    {
        public string Code { get; set; }
        public string DisplayName { get; set; }
    }

    public static class LocalizationHelper
    {
        private static readonly CultureInfo _systemCulture = CultureInfo.CurrentUICulture;

        public static void ApplyLanguage(string languageCode)
        {
            var culture = string.IsNullOrWhiteSpace(languageCode)
                ? _systemCulture
                : new CultureInfo(languageCode);

            AppResources.Culture = culture;
            CultureInfo.DefaultThreadCurrentUICulture = culture;
            CultureInfo.CurrentUICulture = culture;
        }

        public static List<LanguageOption> GetLanguageOptions()
        {
            return new List<LanguageOption>
            {
                new LanguageOption { Code = string.Empty, DisplayName = AppResources.SettingsLanguageSystem },
                new LanguageOption { Code = "en", DisplayName = "English" },
                new LanguageOption { Code = "ar", DisplayName = "العربية (Arabic)" },
                new LanguageOption { Code = "az", DisplayName = "Azərbaycan (Azerbaijani)" },
                new LanguageOption { Code = "bn", DisplayName = "বাংলা (Bengali)" },
                new LanguageOption { Code = "cs", DisplayName = "Čeština (Czech)" },
                new LanguageOption { Code = "fr", DisplayName = "Français (French)" },
                new LanguageOption { Code = "de", DisplayName = "Deutsch (German)" },
                new LanguageOption { Code = "el", DisplayName = "Ελληνικά (Greek)" },
                new LanguageOption { Code = "hi", DisplayName = "हिन्दी (Hindi)" },
                new LanguageOption { Code = "id", DisplayName = "Bahasa Indonesia (Indonesian)" },
                new LanguageOption { Code = "it", DisplayName = "Italiano (Italian)" },
                new LanguageOption { Code = "ja", DisplayName = "日本語 (Japanese)" },
                new LanguageOption { Code = "zh", DisplayName = "中文 (Mandarin Chinese)" },
                new LanguageOption { Code = "pl", DisplayName = "Polski (Polish)" },
                new LanguageOption { Code = "pt", DisplayName = "Português (Portuguese)" },
                new LanguageOption { Code = "ru", DisplayName = "Русский (Russian)" },
                new LanguageOption { Code = "es", DisplayName = "Español (Spanish)" },
                new LanguageOption { Code = "th", DisplayName = "ไทย (Thai)" },
                new LanguageOption { Code = "uk", DisplayName = "Українська (Ukrainian)" },
                new LanguageOption { Code = "ur", DisplayName = "اردو (Urdu)" },
                new LanguageOption { Code = "vi", DisplayName = "Tiếng Việt (Vietnamese)" }
            };
        }
    }
}
