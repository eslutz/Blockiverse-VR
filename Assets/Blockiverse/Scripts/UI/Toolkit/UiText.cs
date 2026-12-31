using System;
using System.Collections.Generic;
using Blockiverse.Core;
using Blockiverse.WorldGen;
using UnityEngine.Localization.Tables;

namespace Blockiverse.UI.Toolkit
{
    // Plan Phase 4: the localization surface for UI Toolkit screens.
    //
    // Static labels do NOT use this class — they bind in UXML via the package's native
    // LocalizedString binding, which UI Builder authors and which updates on locale change by
    // itself. This class exists for DYNAMIC text only: counts, statuses, names resolved at
    // runtime.
    //
    // House rules, enforced by review and the enforcement suite:
    //  - New-screen table entries use NAMED Smart arguments ({count}, {host}) — positional {0}
    //    is the legacy dialect and appears only in migrated entries.
    //  - Quantities are passed as numerics (the locale formats them); identifiers — seeds,
    //    ports, addresses, coordinates — are pre-stringified invariant by the caller, because
    //    port 8080 must never render as "8,080".
    public static class UiText
    {
        public static string WeatherName(WeatherState weather) => Get(weather switch
        {
            WeatherState.PartlyCloudy => "ui.value.weather_state.partly_cloudy",
            WeatherState.Overcast => "ui.value.weather_state.overcast",
            WeatherState.LightRain => "ui.value.weather_state.light_rain",
            WeatherState.HeavyRain => "ui.value.weather_state.heavy_rain",
            WeatherState.Thunderstorm => "ui.value.weather_state.thunderstorm",
            WeatherState.LightSnow => "ui.value.weather_state.light_snow",
            WeatherState.HeavySnow => "ui.value.weather_state.heavy_snow",
            WeatherState.Blizzard => "ui.value.weather_state.blizzard",
            WeatherState.Fog => "ui.value.weather_state.fog",
            _ => "ui.value.weather_state.clear"
        });

        public static string Get(string key)
        {
            StringTableEntry entry = GameTextTable.Entry(key);
            return entry?.Value ?? GameTextTable.Fallback(key);
        }

        // TRANSITIONAL (dies at the uGUI cutover): positional formatting over the migrated
        // legacy entries, byte-parity with the uGUI shim's Format. The migrated ui.status.*
        // entries are Smart-off positional patterns; re-authoring ~60 of them as named-Smart
        // twins while both backends ship the same copy would double the table for the
        // coexistence window. New entries still use named Smart arguments via Get(key, args);
        // identifiers must be pre-stringified invariant by the caller, same as everywhere.
        public static string Format(string key, params object[] args)
        {
            StringTableEntry entry = GameTextTable.Entry(key);

            if (entry == null)
                return GameTextTable.Fallback(key);

            return string.Format(System.Globalization.CultureInfo.InvariantCulture, entry.Value, args);
        }

        public static string Get(string key, params (string name, object value)[] args)
        {
            StringTableEntry entry = GameTextTable.Entry(key);

            if (entry == null)
                return GameTextTable.Fallback(key);

            var named = new Dictionary<string, object>(args.Length, StringComparer.Ordinal);

            foreach ((string name, object value) in args)
                named[name] = value;

            // Smart entries format named args through the package's SmartFormat pipeline with
            // the entry's own locale; migrated Smart-off entries would ignore the dictionary,
            // which is why new-screen entries must be authored Smart.
            return entry.GetLocalizedString(new object[] { named });
        }
    }
}
