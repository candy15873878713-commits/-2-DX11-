using System.Text.Json;

namespace Server
{
    public static class ServerDisplayText
    {
        private sealed class Catalog
        {
            public Dictionary<string, string> Names { get; set; } = new();
            public Dictionary<string, string> Dialogue { get; set; } = new();
        }

        private static readonly Lazy<Catalog> Chinese = new(LoadCatalog);

        private static Catalog LoadCatalog()
        {
            var path = Path.Combine(AppContext.BaseDirectory, "Localization", "GameChinese.json");
            try
            {
                var catalog = JsonSerializer.Deserialize<Catalog>(File.ReadAllText(path));
                if (catalog?.Names == null || catalog.Dialogue == null)
                    throw new JsonException("Missing display text tables.");
                return catalog;
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
            {
                MessageQueue.Instance.Enqueue($"无法加载游戏中文语言包 {path} ({ex.Message})");
                return new Catalog();
            }
        }

        private static readonly Lazy<bool> ActiveLanguage = new(() =>
            string.Equals(Settings.Language, "Chinese", StringComparison.OrdinalIgnoreCase));

        public static bool Enabled => ActiveLanguage.Value;

        public static string Name(string source) =>
            Enabled && source != null && Chinese.Value.Names.TryGetValue(source, out var text) ? text : source;

        public static string ItemDescription(string source)
        {
            if (!Enabled || string.IsNullOrEmpty(source)) return source;
            return System.Text.RegularExpressions.Regex.Replace(source, @"[^\r\n]+", match => Dialogue(match.Value));
        }

        public static ItemInfo ItemForClient(ItemInfo info)
        {
            if (!Enabled) return info;
            // The client uses the raw name to find class- and level-specific variants.
            string name = Name(info.FriendlyName);
            string description = ItemDescription(info.ToolTip);
            if (name != info.FriendlyName)
                description = string.IsNullOrEmpty(description) ? name : name + "\r\n" + description;
            return info.WithToolTip(description);
        }

        public static string Dialogue(string source)
        {
            if (!Enabled || string.IsNullOrWhiteSpace(source)) return source;
            var key = source.Trim();
            if (!Chinese.Value.Dialogue.TryGetValue(key, out var text)) return source;
            int start = source.IndexOf(key, StringComparison.Ordinal);
            return source[..start] + text + source[(start + key.Length)..];
        }
    }
}
