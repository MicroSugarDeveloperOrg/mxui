using MicroSugar.Mxui.Localization;
namespace MicroSugar.Mxui.PlatformPreferences;

/// <summary>Only LC_MESSAGES/LANGUAGE/LANG select UI text; a change of LC_TIME or region does not.</summary>
internal static class LinuxLanguagePreferences
{
    internal static string? FromAssignments(IEnumerable<string> lines)
    {
        var values = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var line in lines)
        {
            var text = line.Trim(); if (text.StartsWith("#", StringComparison.Ordinal)) continue;
            if (text.StartsWith("export ", StringComparison.Ordinal)) text = text.Substring(7).Trim();
            var equals = text.IndexOf('='); if (equals < 1) continue;
            values[text.Substring(0, equals).Trim()] = text.Substring(equals + 1).Trim().Trim('\"', '\'');
        }
        foreach (var key in new[] { "LANGUAGE", "LC_ALL", "LC_MESSAGES", "LANG" })
            if (values.TryGetValue(key, out var value) && SystemLanguageTags.Parse(value) is { } culture) return culture.Name;
        return null;
    }
    internal static string? FromKde(IEnumerable<string> lines)
    {
        bool translations = false;
        foreach (var line in lines)
        {
            var text = line.Trim(); if (text.StartsWith("[", StringComparison.Ordinal)) { translations = text == "[Translations]"; continue; }
            if (translations && text.StartsWith("LANGUAGE=", StringComparison.Ordinal)) return SystemLanguageTags.Parse(text.Substring(9))?.Name;
        }
        return null;
    }
}
