using System;
using System.IO;
using System.Text.Json;
using Nova.Utilities;

namespace Nova.UI
{
    /// <summary>
    /// The handful of UI toggles that should survive a restart — right now
    /// just whether the temporary chat bar is showing, and whether each
    /// sidebar is expanded. Deliberately tiny: this is not a general
    /// settings system, just enough that closing the chat bar sticks.
    /// </summary>
    public static class UiPreferences
    {
        private static readonly string FilePath = Path.Combine("Data", "ui_preferences.json");
        private static Data _data = Load();

        public static bool ChatBarVisible
        {
            get => _data.ChatBarVisible;
            set { _data.ChatBarVisible = value; Save(); }
        }

        public static bool LeftSidebarExpanded
        {
            get => _data.LeftSidebarExpanded;
            set { _data.LeftSidebarExpanded = value; Save(); }
        }

        public static bool RightSidebarExpanded
        {
            get => _data.RightSidebarExpanded;
            set { _data.RightSidebarExpanded = value; Save(); }
        }

        private static Data Load()
        {
            try
            {
                if (File.Exists(FilePath))
                {
                    var json = File.ReadAllText(FilePath);
                    var loaded = JsonSerializer.Deserialize<Data>(json);
                    if (loaded != null) return loaded;
                }
            }
            catch (Exception ex)
            {
                ErrorHandler.Handle(ex, "UiPreferences: loading");
            }
            return new Data();
        }

        private static void Save()
        {
            try
            {
                var dir = Path.GetDirectoryName(FilePath);
                if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir)) Directory.CreateDirectory(dir);
                File.WriteAllText(FilePath, JsonSerializer.Serialize(_data));
            }
            catch (Exception ex)
            {
                ErrorHandler.Handle(ex, "UiPreferences: saving");
            }
        }

        private sealed class Data
        {
            public bool ChatBarVisible { get; set; } = true;
            public bool LeftSidebarExpanded { get; set; } = true;
            public bool RightSidebarExpanded { get; set; } = true;
        }
    }
}
