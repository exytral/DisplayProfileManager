using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using NLog;

using DisplayProfileManager.Audio.Models;
using DisplayProfileManager.Common;
using DisplayProfileManager.Hotkeys.Models;
using DisplayProfileManager.Pointer.Models;
using DisplayProfileManager.Profiles.Models;
using DisplayProfileManager.Scripts.Models;
using DisplayProfileManager.Vrr.Models;
using DisplayProfileManager.Wallpapers.Models;

namespace DisplayProfileManager.Profiles.Persistence
{
    public static class ProfileSerializer
    {
        private static readonly Logger _logger = LoggerHelper.GetLogger();
        public const int CurrentSchemaVersion = 7;

        public static Profile DeserializeProfile(string json)
        {
            if (string.IsNullOrWhiteSpace(json))
            {
                return null;
            }

            var (duplicateMouse, duplicateVrr, duplicateDisplayMembers) = FindDuplicateSectionKeys(json);
            var root = JObject.Parse(json);
            if (duplicateMouse)
            {
                _logger.Warn("Profile member 'mouseSettings' had duplicate keys -> using its default");
                RemoveProperties(root, root.Properties().Where(p => string.Equals(p.Name, "mouseSettings", StringComparison.OrdinalIgnoreCase)).ToList());
            }

            if (duplicateVrr)
            {
                _logger.Warn("Profile member 'vrrSettings' had duplicate keys -> using its default");
                RemoveProperties(root, root.Properties().Where(p => string.Equals(p.Name, "vrrSettings", StringComparison.OrdinalIgnoreCase)).ToList());
            }

            RecoverOptionalProperty(root, "schemaVersion", typeof(int));
            ReconcileProfileSchema(root);

            RecoverScriptEntries(root);
            RecoverAudioSettings(root);
            RecoverMouseSettings(root);
            RecoverVrrSettings(root);
            RecoverDisplayVrrModelAllow(root, duplicateDisplayMembers);
            RecoverDisplayFreeSync(root, duplicateDisplayMembers);
            RecoverOptionalProperty(root, "wallpaperSettings", typeof(WallpaperSettings));
            RecoverOptionalProperty(root, "scriptSettings", typeof(ScriptSettings));
            RecoverOptionalProperty(root, "hotkeyConfig", typeof(HotkeyConfig));
            RecoverOptionalProperty(root, "enableWallpaper", typeof(bool));
            RecoverOptionalProperty(root, "enableAudio", typeof(bool));
            RecoverOptionalProperty(root, "enableScripts", typeof(bool));
            RecoverOptionalProperty(root, "name", typeof(string));
            RecoverOptionalProperty(root, "description", typeof(string));
            RecoverOptionalProperty(root, "icon", typeof(string));
            RecoverOptionalProperty(root, "createdDate", typeof(DateTime));
            RecoverOptionalProperty(root, "lastModifiedDate", typeof(DateTime));

            NormalizeAdvancedColorSchema(root);
            NormalizeSubsystemSettings(root);
            return root.ToObject<Profile>();
        }

        private static void RecoverOptionalProperty(JObject root, string propertyName, Type targetType)
        {
            var token = root[propertyName];
            if (token == null) return;

            try
            {
                token.ToObject(targetType);
            }
            catch (Exception ex)
            {
                _logger.Warn($"Profile member '{propertyName}' could not be read -> using its default: {ex.Message}");
                root.Remove(propertyName);
            }
        }

        private static readonly string[] _optionalAudioIds = ["playbackHardwareId", "captureHardwareId", "playbackContainerId", "captureContainerId"];

        private static void RecoverAudioSettings(JObject root)
        {
            foreach (var section in root.Properties().Where(p => string.Equals(p.Name, "audioSettings", StringComparison.OrdinalIgnoreCase)).ToList())
            {
                // An invalid hardware or container ID must not discard the saved devices
                if (section.Value is JObject audio)
                {
                    var invalid = audio.Properties()
                        .Where(p => p.Value.Type != JTokenType.String && _optionalAudioIds.Contains(p.Name, StringComparer.OrdinalIgnoreCase))
                        .ToList();
                    RemoveProperties(audio, invalid);
                }

                RecoverOptionalProperty(root, section.Name, typeof(AudioSetting));
            }
        }

        private static void RecoverMouseSettings(JObject root)
        {
            if (!TryGetSinglePropertyIgnoreCase(root, "mouseSettings", out var mouseProperties))
            {
                if (mouseProperties.Count > 1)
                {
                    _logger.Warn("Profile member 'mouseSettings' had ambiguous duplicate aliases -> using its default");
                    RemoveProperties(root, mouseProperties);
                }
                return;
            }

            var mouseProperty = mouseProperties[0];
            var token = mouseProperty.Value;
            if (token.Type == JTokenType.Null)
            {
                root.Remove(mouseProperty.Name);
                return;
            }

            if (token is not JObject mouseObject)
            {
                _logger.Warn($"Profile member 'mouseSettings' had unexpected JSON type '{token.Type}' -> using its default");
                root.Remove(mouseProperty.Name);
                return;
            }

            if (!TryGetOptionalSinglePropertyIgnoreCase(mouseObject, "enabled", out var enabledToken) ||
                (enabledToken != null && enabledToken.Type != JTokenType.Boolean))
            {
                _logger.Warn("Profile member 'mouseSettings.enabled' was invalid -> using its default");
                root.Remove(mouseProperty.Name);
                return;
            }

            if (!TryValidateMouseBoolField(mouseObject, "applySwapButtons", "swapButtons") ||
                !TryValidateMouseIntField(
                    mouseObject,
                    "applyDoubleClickTime",
                    "doubleClickTime",
                    MouseSetting.MinDoubleClickTime,
                    MouseSetting.MaxDoubleClickTime,
                    out _) ||
                !TryValidateMouseIntField(
                    mouseObject,
                    "applyPointerSpeed",
                    "pointerSpeed",
                    MouseSetting.MinPointerSpeed,
                    MouseSetting.MaxPointerSpeed,
                    out _) ||
                !TryValidateMouseBoolField(mouseObject, "applyPointerPrecision", "enhancePointerPrecision") ||
                !TryValidateMouseIntField(mouseObject, "applyMouseTrails", "mouseTrails", 0, MouseSetting.MaxMouseTrails, out var trailsProperty) ||
                !TryValidateMouseIntField(
                    mouseObject,
                    "applyVerticalScroll",
                    "verticalScrollLines",
                    MouseSetting.MinScrollAmount,
                    MouseSetting.MaxScrollAmount,
                    out _) ||
                !TryValidateMouseIntField(
                    mouseObject,
                    "applyHorizontalScroll",
                    "horizontalScrollChars",
                    MouseSetting.MinScrollAmount,
                    MouseSetting.MaxScrollAmount,
                    out _))
            {
                root.Remove(mouseProperty.Name);
                return;
            }

            // Windows also uses a trail value of 1 for off
            if (trailsProperty != null && trailsProperty.Value.Value<long>() == 1)
                trailsProperty.Value = 0;

            try
            {
                if (mouseObject.ToObject<MouseSetting>() == null)
                {
                    _logger.Warn("Profile member 'mouseSettings' could not be read -> using its default");
                    root.Remove(mouseProperty.Name);
                }
            }
            catch (Exception ex)
            {
                _logger.Warn($"Profile member 'mouseSettings' could not be read -> using its default: {ex.Message}");
                root.Remove(mouseProperty.Name);
            }
        }

        private static bool TryValidateMouseBoolField(JObject mouseObject, string applyPropertyName, string valuePropertyName)
        {
            if (!TryGetOptionalSinglePropertyIgnoreCase(mouseObject, applyPropertyName, out var applyToken) ||
                (applyToken != null && applyToken.Type != JTokenType.Boolean))
            {
                _logger.Warn($"Profile member 'mouseSettings.{applyPropertyName}' was invalid -> using its default");
                return false;
            }

            if (!TryGetOptionalSinglePropertyIgnoreCase(mouseObject, valuePropertyName, out var valueToken))
            {
                _logger.Warn($"Profile member 'mouseSettings.{valuePropertyName}' had ambiguous duplicate aliases -> using its default");
                return false;
            }

            bool isApplied = applyToken?.Value<bool>() ?? false;
            if (isApplied && valueToken == null)
            {
                _logger.Warn($"Profile member 'mouseSettings.{valuePropertyName}' was missing while enabled -> using its default");
                return false;
            }

            if (valueToken != null && valueToken.Type != JTokenType.Boolean)
            {
                _logger.Warn($"Profile member 'mouseSettings.{valuePropertyName}' had unexpected JSON type '{valueToken.Type}' -> using its default");
                return false;
            }

            return true;
        }

        private static bool TryValidateMouseIntField(
            JObject mouseObject,
            string applyPropertyName,
            string valuePropertyName,
            int minValue,
            int maxValue,
            out JProperty matchedValueProperty)
        {
            matchedValueProperty = null;
            if (!TryGetOptionalSinglePropertyIgnoreCase(mouseObject, applyPropertyName, out var applyToken) ||
                (applyToken != null && applyToken.Type != JTokenType.Boolean))
            {
                _logger.Warn($"Profile member 'mouseSettings.{applyPropertyName}' was invalid -> using its default");
                return false;
            }

            if (!TryGetSinglePropertyIgnoreCase(mouseObject, valuePropertyName, out var valueProperties))
            {
                if (valueProperties.Count > 1)
                {
                    _logger.Warn($"Profile member 'mouseSettings.{valuePropertyName}' had ambiguous duplicate aliases -> using its default");
                    return false;
                }
            }
            else
            {
                matchedValueProperty = valueProperties[0];
            }

            bool isApplied = applyToken?.Value<bool>() ?? false;
            if (isApplied && matchedValueProperty == null)
            {
                _logger.Warn($"Profile member 'mouseSettings.{valuePropertyName}' was missing while enabled -> using its default");
                return false;
            }

            if (matchedValueProperty != null)
            {
                if (matchedValueProperty.Value.Type != JTokenType.Integer)
                {
                    _logger.Warn($"Profile member 'mouseSettings.{valuePropertyName}' had unexpected JSON type '{matchedValueProperty.Value.Type}' -> using its default");
                    return false;
                }

                if (matchedValueProperty.Value is not JValue { Value: long numericValue })
                {
                    _logger.Warn($"Profile member 'mouseSettings.{valuePropertyName}' value {matchedValueProperty.Value} was outside [{minValue}, {maxValue}] -> using its default");
                    return false;
                }
                if (numericValue < minValue || numericValue > maxValue)
                {
                    _logger.Warn($"Profile member 'mouseSettings.{valuePropertyName}' value {numericValue} was outside [{minValue}, {maxValue}] -> using its default");
                    return false;
                }
            }

            return true;
        }

        private static void RecoverVrrSettings(JObject root)
        {
            if (!TryGetSinglePropertyIgnoreCase(root, "vrrSettings", out var vrrProperties))
            {
                if (vrrProperties.Count > 1)
                {
                    _logger.Warn("Profile member 'vrrSettings' had ambiguous duplicate aliases -> using its default");
                    RemoveProperties(root, vrrProperties);
                }
                return;
            }

            var vrrProperty = vrrProperties[0];
            var token = vrrProperty.Value;
            if (token.Type == JTokenType.Null)
            {
                root.Remove(vrrProperty.Name);
                return;
            }

            if (token is not JObject vrrObject)
            {
                _logger.Warn($"Profile member 'vrrSettings' had unexpected JSON type '{token.Type}' -> using its default");
                root.Remove(vrrProperty.Name);
                return;
            }

            if (!TryGetOptionalSinglePropertyIgnoreCase(vrrObject, "enabled", out var enabledToken))
            {
                _logger.Warn("Profile member 'vrrSettings.enabled' had ambiguous duplicate aliases -> using its default");
                root.Remove(vrrProperty.Name);
                return;
            }

            if (enabledToken != null && enabledToken.Type != JTokenType.Boolean)
            {
                _logger.Warn($"Profile member 'vrrSettings.enabled' had unexpected JSON type '{enabledToken.Type}' -> using its default");
                root.Remove(vrrProperty.Name);
                return;
            }

            if (!TryGetOptionalSinglePropertyIgnoreCase(vrrObject, "mode", out var modeToken))
            {
                _logger.Warn("Profile member 'vrrSettings.mode' had ambiguous duplicate aliases -> using its default");
                root.Remove(vrrProperty.Name);
                return;
            }

            bool isEnabled = enabledToken?.Value<bool>() ?? false;
            if (isEnabled && modeToken == null)
            {
                _logger.Warn("Profile member 'vrrSettings.mode' was missing while VRR was enabled -> using its default");
                root.Remove(vrrProperty.Name);
                return;
            }

            if (modeToken != null && (modeToken.Type != JTokenType.String || !IsValidNamedEnum<VrrMode>(modeToken.Value<string>())))
            {
                _logger.Warn("Profile member 'vrrSettings.mode' had an invalid VRR mode -> using its default");
                root.Remove(vrrProperty.Name);
                return;
            }

            try
            {
                var vrr = vrrObject.ToObject<VrrSetting>();
                if (vrr == null || !Enum.IsDefined(typeof(VrrMode), vrr.Mode))
                {
                    _logger.Warn("Profile member 'vrrSettings' had an invalid VRR mode -> using its default");
                    root.Remove(vrrProperty.Name);
                }
            }
            catch (Exception ex)
            {
                _logger.Warn($"Profile member 'vrrSettings' could not be read -> using its default: {ex.Message}");
                root.Remove(vrrProperty.Name);
            }
        }

        private static void RecoverDisplayVrrModelAllow(JObject root, Dictionary<string, List<HashSet<string>>> duplicateDisplayMembers)
        {
            foreach (var displayProperty in root.Properties().Where(p => string.Equals(p.Name, "displaySettings", StringComparison.OrdinalIgnoreCase)))
            {
                if (displayProperty.Value is not JArray displaySettings) continue;

                duplicateDisplayMembers.TryGetValue(displayProperty.Name, out var duplicates);
                for (int i = 0; i < displaySettings.Count; i++)
                {
                    if (displaySettings[i] is not JObject display) continue;

                    var matches = display.Properties().Where(p => string.Equals(p.Name, "vrrModelAllow", StringComparison.OrdinalIgnoreCase)).ToList();
                    if (matches.Count == 0) continue;

                    if (matches.Count > 1 || duplicates?.ElementAtOrDefault(i)?.Contains("vrrModelAllow") == true)
                    {
                        _logger.Warn("Profile display member 'vrrModelAllow' had duplicate keys -> using its default");
                        RemoveProperties(display, matches);
                        continue;
                    }

                    var property = matches[0];
                    if (property.Value.Type == JTokenType.Null)
                    {
                        display.Remove(property.Name);
                        continue;
                    }

                    if (property.Value.Type != JTokenType.String || !IsValidNamedEnum<VrrModelAllow>(property.Value.Value<string>()))
                    {
                        _logger.Warn("Profile display member 'vrrModelAllow' was invalid -> using its default");
                        display.Remove(property.Name);
                    }
                }
            }
        }

        private static void RecoverDisplayFreeSync(JObject root, Dictionary<string, List<HashSet<string>>> duplicateDisplayMembers)
        {
            foreach (var section in root.Properties().Where(p => string.Equals(p.Name, "displaySettings", StringComparison.OrdinalIgnoreCase)))
            {
                if (section.Value is not JArray displays) continue;

                duplicateDisplayMembers.TryGetValue(section.Name, out var duplicates);
                for (int i = 0; i < displays.Count; i++)
                {
                    if (displays[i] is not JObject display) continue;

                    var state = display.Properties().Where(p => string.Equals(p.Name, "isFreeSyncEnabled", StringComparison.OrdinalIgnoreCase)).ToList();
                    if (state.Count > 1 ||
                        duplicates?.ElementAtOrDefault(i)?.Contains("isFreeSyncEnabled") == true ||
                        state.Any(p => p.Value.Type != JTokenType.Boolean))
                        RemoveProperties(display, state);

                    var serial = display.Properties().Where(p => string.Equals(p.Name, "edidSerialNumber", StringComparison.OrdinalIgnoreCase)).ToList();
                    if (serial.Count > 1 ||
                        duplicates?.ElementAtOrDefault(i)?.Contains("edidSerialNumber") == true ||
                        serial.Any(p => p.Value.Type != JTokenType.Integer || !uint.TryParse(p.Value.ToString(), out _)))
                    {
                        RemoveProperties(display, serial);
                        RemoveProperties(display, state); // The choice could reach another monitor of the same model
                    }
                }
            }
        }

        private static bool IsValidNamedEnum<TEnum>(string value) where TEnum : struct, Enum
        {
            if (string.IsNullOrWhiteSpace(value))
            {
                return false;
            }

            foreach (string name in Enum.GetNames<TEnum>())
            {
                if (string.Equals(name, value, StringComparison.OrdinalIgnoreCase))
                {
                    return true;
                }
            }

            return false;
        }

        private static bool TryGetSinglePropertyIgnoreCase(JObject obj, string propertyName, out List<JProperty> matches)
        {
            matches = obj.Properties().Where(p => string.Equals(p.Name, propertyName, StringComparison.OrdinalIgnoreCase)).ToList();
            return matches.Count == 1;
        }

        private static bool TryGetOptionalSinglePropertyIgnoreCase(JObject obj, string propertyName, out JToken value)
        {
            var matches = obj.Properties().Where(p => string.Equals(p.Name, propertyName, StringComparison.OrdinalIgnoreCase)).ToList();
            if (matches.Count > 1)
            {
                value = null;
                return false;
            }

            value = matches.Count == 1 ? matches[0].Value : null;
            return true;
        }

        private static void RemoveProperties(JObject obj, IEnumerable<JProperty> properties)
        {
            foreach (var property in properties)
                obj.Remove(property.Name);
        }

        private static (bool Mouse, bool Vrr, Dictionary<string, List<HashSet<string>>> DisplayMembers) FindDuplicateSectionKeys(string json)
        {
            bool duplicateMouse = false;
            bool duplicateVrr = false;
            var rootKeys = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var duplicateDisplayMembers = new Dictionary<string, List<HashSet<string>>>();

            using var reader = new JsonTextReader(new StringReader(json));
            while (reader.Read() && reader.TokenType != JsonToken.StartObject)
            {
            }

            if (reader.TokenType != JsonToken.StartObject)
            {
                return (false, false, duplicateDisplayMembers);
            }

            while (reader.Read() && reader.TokenType != JsonToken.EndObject)
            {
                if (reader.TokenType != JsonToken.PropertyName) continue;

                string propName = (string)reader.Value;
                bool isMouse = string.Equals(propName, "mouseSettings", StringComparison.OrdinalIgnoreCase);
                bool isVrr = string.Equals(propName, "vrrSettings", StringComparison.OrdinalIgnoreCase);

                if (isMouse && !rootKeys.Add("mouseSettings"))
                    duplicateMouse = true;
                if (isVrr && !rootKeys.Add("vrrSettings"))
                    duplicateVrr = true;

                if (!ReadSkippingComments(reader)) break;

                if ((isMouse || isVrr) && reader.TokenType == JsonToken.StartObject)
                {
                    if (FindDuplicateObjectKeys(reader).Count > 0)
                    {
                        if (isMouse)
                            duplicateMouse = true;
                        else
                            duplicateVrr = true;
                    }
                }
                else if (string.Equals(propName, "displaySettings", StringComparison.OrdinalIgnoreCase) && reader.TokenType == JsonToken.StartArray)
                {
                    duplicateDisplayMembers[propName] = FindDuplicateDisplayMembers(reader);
                }
                else
                {
                    reader.Skip();
                }
            }

            return (duplicateMouse, duplicateVrr, duplicateDisplayMembers);
        }

        private static List<HashSet<string>> FindDuplicateDisplayMembers(JsonTextReader reader)
        {
            var duplicates = new List<HashSet<string>>();
            while (ReadSkippingComments(reader) && reader.TokenType != JsonToken.EndArray)
            {
                if (reader.TokenType == JsonToken.StartObject)
                {
                    duplicates.Add(FindDuplicateObjectKeys(reader));
                }
                else
                {
                    reader.Skip();
                    duplicates.Add([]);
                }
            }

            return duplicates;
        }

        private static HashSet<string> FindDuplicateObjectKeys(JsonTextReader reader)
        {
            var keys = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var duplicates = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            while (reader.Read() && reader.TokenType != JsonToken.EndObject)
            {
                if (reader.TokenType != JsonToken.PropertyName) continue;

                string key = (string)reader.Value;
                if (!keys.Add(key))
                    duplicates.Add(key);

                if (!ReadSkippingComments(reader)) break;
                reader.Skip();
            }

            return duplicates;
        }

        private static bool ReadSkippingComments(JsonTextReader reader)
        {
            while (reader.Read())
            {
                if (reader.TokenType != JsonToken.Comment)
                {
                    return true;
                }
            }

            return false;
        }

        private static void RecoverScriptEntries(JObject root)
        {
            RecoverScriptEntries(root, "scripts");

            if (root["scriptSettings"] is JObject scriptSettings)
                RecoverScriptEntries(scriptSettings, "scripts");
        }

        private static void RecoverScriptEntries(JObject owner, string propertyName)
        {
            var token = owner[propertyName];
            if (token == null) return;

            if (token is not JArray scripts)
            {
                owner.Remove(propertyName);
                return;
            }

            for (int i = scripts.Count - 1; i >= 0; i--)
            {
                if (scripts[i].Type != JTokenType.Object)
                {
                    scripts.RemoveAt(i);
                    continue;
                }

                try
                {
                    scripts[i].ToObject<Script>();
                }
                catch (Exception ex)
                {
                    _logger.Warn($"Profile script entry at index {i} could not be read -> dropping it: {ex.Message}");
                    scripts.RemoveAt(i);
                }
            }
        }

        internal static int ReconcileProfileSchema(JObject root)
        {
            if (root == null) throw new ArgumentNullException(nameof(root));

            int declaredSchema = root["schemaVersion"]?.Value<int>() ?? 0;
            if (declaredSchema > CurrentSchemaVersion)
                throw new InvalidDataException($"Profile schema {declaredSchema} is newer than supported schema {CurrentSchemaVersion}");

            int effectiveSchema = declaredSchema;

            if (root["isDefault"] != null)
                effectiveSchema = Math.Min(effectiveSchema, 3);

            if (root["enableWallpaper"] != null || root["enableAudio"] != null || root["enableScripts"] != null || root["scripts"] != null)
                effectiveSchema = Math.Min(effectiveSchema, 4);

            if (root["displaySettings"] is JArray displaySettings && displaySettings.OfType<JObject>().Any(setting => setting["isAcmEnabled"] != null))
                effectiveSchema = Math.Min(effectiveSchema, 5);

            if (effectiveSchema != declaredSchema)
                root["schemaVersion"] = effectiveSchema;

            return effectiveSchema;
        }

        internal static bool NeedsProfileMigration(Profile profile) => profile != null && profile.SchemaVersion < CurrentSchemaVersion;

        internal static bool CanPersistProfileSchema(Profile profile) => profile != null && profile.SchemaVersion == CurrentSchemaVersion;

        private static void NormalizeAdvancedColorSchema(JObject root)
        {
            int schemaVersion = root["schemaVersion"]?.Value<int>() ?? 0;
            if (schemaVersion >= 6 || root["displaySettings"] is not JArray displaySettings) return;

            foreach (var displaySetting in displaySettings.OfType<JObject>())
            {
                bool hdrEnabled = displaySetting["isHdrEnabled"]?.Value<bool>() ?? false;
                bool legacyWcgEnabled = displaySetting["isAcmEnabled"]?.Value<bool>() ?? false;

                displaySetting["isWcgEnabled"] = !hdrEnabled && legacyWcgEnabled;
                displaySetting.Remove("isAcmEnabled");
            }
        }

        private static void NormalizeSubsystemSettings(JObject root)
        {
            if (root["wallpaperSettings"] is JObject wallpaperSettings && wallpaperSettings["enabled"] == null)
                wallpaperSettings["enabled"] = root["enableWallpaper"]?.Value<bool>() ?? false;

            if (root["audioSettings"] is JObject audioSettings && audioSettings["enabled"] == null)
                audioSettings["enabled"] = root["enableAudio"]?.Value<bool>() ?? false;

            if (root["mouseSettings"]?.Type == JTokenType.Null)
                root.Remove("mouseSettings");

            if (root["scriptSettings"] is not JObject scriptSettings)
            {
                scriptSettings = [];
                root["scriptSettings"] = scriptSettings;
            }

            if (scriptSettings["enabled"] == null)
                scriptSettings["enabled"] = root["enableScripts"]?.Value<bool>() ?? false;

            if (scriptSettings["scripts"] == null && root["scripts"] is JArray legacyScripts)
                scriptSettings["scripts"] = legacyScripts.DeepClone();

            root.Remove("enableWallpaper");
            root.Remove("enableAudio");
            root.Remove("enableScripts");
            root.Remove("scripts");
        }

        public static string SerializeProfile(Profile profile) => JsonConvert.SerializeObject(profile, Formatting.Indented);
    }
}
