using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using Server.MirDatabase;
using System.Text.Json;
using System.Windows.Forms;

namespace Server.MirForms
{
    // 管理界面本地化：仅修改显示文字，不改变游戏数据、枚举、控件名称或业务键。
    internal static class AdminUi
    {
        public sealed class Caption
        {
            public string Field { get; set; } = "";
            public string Property { get; set; } = "";
            public string Original { get; set; } = "";
        }
        public sealed class Catalog
        {
            public Dictionary<string, string> Translations { get; set; } = new();
            public Dictionary<string, List<Caption>> Forms { get; set; } = new();
        }
        private static readonly Dictionary<string, string> Words = new(StringComparer.OrdinalIgnoreCase);
        private static Dictionary<string, List<Caption>> Forms = new();
        private static bool _initialized, _chinese;

        // 原有 Program.Main 在创建主窗体前已经调用 Settings.Load()。
        private static void Ensure()
        {
            if (_initialized) return;
            _initialized = true;
            _chinese = ServerDisplayText.Enabled;
            try
            {
                string path = Path.Combine(AppContext.BaseDirectory, "Localization", "AdminChinese.json");
                var data = JsonSerializer.Deserialize<Catalog>(File.ReadAllText(path));
                if (data == null) throw new InvalidDataException("Empty admin language catalog.");
                foreach (var pair in data.Translations) Words[pair.Key] = pair.Value;
                Forms = data.Forms;
            }
            catch (Exception ex)
            {
                // 语言包损坏时保留原英文界面，避免阻止服务器运行。
                _chinese = false;
                MessageBox.Show("管理界面语言包读取失败，将使用英文。\nAdmin language catalog could not be loaded.\n" + ex.Message,
                    "Language / 语言", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
        }

        internal static string T(string original)
        {
            Ensure();
            if (!_chinese || string.IsNullOrEmpty(original)) return original;
            if (Words.TryGetValue(original, out string value)) return value;
            string key = original.Trim();
            if (Words.TryGetValue(key, out value)) return value;
            if (key.EndsWith(":", StringComparison.Ordinal) &&
                Words.TryGetValue(key.TrimEnd(':').TrimEnd(), out value)) return value + "：";
            return original;
        }

        // 只在窗体完成初始化后翻译设计器中已登记的静态文字。
        // 可编辑的原始值保留在数据模型和编辑控件中。
        internal static void Attach(global::System.Windows.Forms.Control root, string formKey)
        {
            Ensure();
            if (root is Form form) form.Load += (_, _) => Apply(root, formKey);
            else if (root is UserControl control) control.Load += (_, _) => Apply(root, formKey);
        }

        private static void Apply(global::System.Windows.Forms.Control root, string formKey)
        {
            if (!_chinese) return;
            ApplyDisplayText(root);
            if (!Forms.TryGetValue(formKey, out var captions)) return;
            root.SuspendLayout();
            try
            {
                foreach (var caption in captions)
                {
                    object target = caption.Field == "@root" ? root :
                        root.GetType().GetField(caption.Field, BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic)?.GetValue(root);
                    string translated = T(caption.Original);
                    if (translated == caption.Original || target == null) continue;
                    if (caption.Property == "ToolTipText")
                    {
                        if (target is ToolStripItem tip && tip.ToolTipText == caption.Original) tip.ToolTipText = translated;
                        continue;
                    }
                    if (caption.Property != "Text") continue;
                    if (target is global::System.Windows.Forms.Control c && (c is Form || c is UserControl || c is Label || c is ButtonBase || c is GroupBox || c is TabPage))
                    {
                        if (c.Text == caption.Original) c.Text = translated;
                    }
                    else if (target is ColumnHeader column)
                    {
                        if (column.Text == caption.Original) column.Text = translated;
                    }
                    else if (target is ToolStripItem item && (item is ToolStripMenuItem || item is ToolStripButton || item is ToolStripLabel || item is ToolStripStatusLabel || item is ToolStripDropDownButton || item is ToolStripSplitButton))
                    {
                        if (item.Text == caption.Original) item.Text = translated;
                    }
                }
            }
            finally { root.ResumeLayout(true); }
        }

        private static void ApplyDisplayText(global::System.Windows.Forms.Control control)
        {
            if (control is Form window) window.Text = T(window.Text);
            if (control is TextBox box) box.PlaceholderText = T(box.PlaceholderText);
            if (control is DataGridView grid)
            {
                foreach (DataGridViewColumn column in grid.Columns)
                    column.HeaderText = T(column.HeaderText);
            }
            if (control is ListControl list && string.IsNullOrEmpty(list.DisplayMember))
            {
                list.Format += FormatDatabaseEntry;
                list.FormattingEnabled = true;
            }
            foreach (global::System.Windows.Forms.Control child in control.Controls)
                ApplyDisplayText(child);
        }

        internal static void FormatNameList(ListControl list)
        {
            list.Format += (_, e) =>
            {
                if (e.ListItem is string name)
                    e.Value = name == "None" ? T(name) : ServerDisplayText.Name(name);
            };
            list.FormattingEnabled = true;
        }

        internal static string NameFilter(System.Data.DataTable table, string index, string name, string query)
        {
            var matches = table.Rows.Cast<System.Data.DataRow>()
                .Where(row => row.RowState != System.Data.DataRowState.Deleted && !row.IsNull(index) && row[name] is string raw &&
                    (raw.Contains(query, StringComparison.OrdinalIgnoreCase) ||
                     ServerDisplayText.Name(raw).Contains(query, StringComparison.OrdinalIgnoreCase)))
                .Select(row => Convert.ToInt32(row[index])).ToArray();
            return matches.Length == 0 ? "1 = 0" : $"[{index}] IN ({string.Join(",", matches)})";
        }

        private static void FormatDatabaseEntry(object sender, ListControlConvertEventArgs e)
        {
            switch (e.ListItem)
            {
                case global::Server.MirDatabase.NPCInfo npc:
                    e.Value = $" [{npc.Index}] {ServerDisplayText.Name(npc.FileName)}: {ServerDisplayText.Name(npc.Name)}, {Functions.PointToString(npc.Location)}";
                    break;
                case MapInfo map: e.Value = $"{map.Index}: {ServerDisplayText.Name(map.Title)}"; break;
                case MonsterInfo monster: e.Value = $"{monster.Index}: {ServerDisplayText.Name(monster.Name)}"; break;
                case ItemInfo item: e.Value = $"{item.Index}: {ServerDisplayText.Name(item.Name)}"; break;
                case MagicInfo magic: e.Value = ServerDisplayText.Name(magic.Name); break;
                case GameShopItem shop when shop.Info != null:
                    e.Value = $"{shop.GIndex}: {ServerDisplayText.Name(shop.Info.Name)}"; break;
                case QuestInfo quest: e.Value = $"{quest.Index}:   {ServerDisplayText.Name(quest.Name)}"; break;
            }
        }

        // 使用原有语言配置；重启时同时加载原日志语言包和新管理界面语言包。
        internal static void AddLanguageMenu(MenuStrip menu)
        {
            Ensure();
            if (menu.Items.ContainsKey("AdminUiLanguageMenu")) return;
            var language = new ToolStripMenuItem(_chinese ? "语言 / Language" : "Language / 语言") { Name = "AdminUiLanguageMenu" };
            var chinese = new ToolStripMenuItem("简体中文");
            var english = new ToolStripMenuItem("English");
            void UpdateChecks()
            {
                chinese.Checked = string.Equals(global::Server.Settings.Language, "Chinese", StringComparison.OrdinalIgnoreCase);
                english.Checked = !chinese.Checked;
            }
            void Select(string value)
            {
                string old = global::Server.Settings.Language;
                try
                {
                    global::Server.Settings.Language = value;
                    global::Server.Settings.Save();
                    UpdateChecks();
                    MessageBox.Show("语言设置已保存。请正常停止服务器并关闭程序，再重新启动。\nLanguage saved. Stop the server normally, close the program and restart it.",
                        "Language / 语言", MessageBoxButtons.OK, MessageBoxIcon.Information);
                }
                catch (Exception ex)
                {
                    global::Server.Settings.Language = old;
                    UpdateChecks();
                    MessageBox.Show("保存语言失败 / Could not save language:\n" + ex.Message, "Language / 语言", MessageBoxButtons.OK, MessageBoxIcon.Error);
                }
            }
            chinese.Click += (_, _) => Select("Chinese");
            english.Click += (_, _) => Select("English");
            language.DropDownItems.Add(chinese);
            language.DropDownItems.Add(english);
            UpdateChecks();
            menu.Items.Add(language);
        }
    }
}

