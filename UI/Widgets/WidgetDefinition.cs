using System;
using System.Collections.Generic;
using System.Windows;

namespace Nova.UI.Widgets
{
    /// <summary>
    /// Describes one kind of widget Nova knows how to show: its
    /// identity, the words that summon it by voice/text, whether it's
    /// visible by default, and how to build its content. Adding a new
    /// widget type only ever means registering one more of these in
    /// WidgetHost — nothing else in the widget system needs to change.
    /// </summary>
    public class WidgetDefinition
    {
        public string Id { get; }
        public string DisplayName { get; }
        public IReadOnlyList<string> Aliases { get; }
        public bool IsDefaultVisible { get; }
        public Func<FrameworkElement> CreateContent { get; }

        public WidgetDefinition(
            string id,
            string displayName,
            IReadOnlyList<string> aliases,
            bool isDefaultVisible,
            Func<FrameworkElement> createContent)
        {
            Id = id;
            DisplayName = displayName;
            Aliases = aliases;
            IsDefaultVisible = isDefaultVisible;
            CreateContent = createContent;
        }
    }
}
