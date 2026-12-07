using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using Nova.Core;
using Nova.Utilities;

namespace Nova.UI.Widgets
{
    /// <summary>
    /// Owns every widget shown inside Nova: registers the known
    /// widget types, shows the default set at startup, and opens
    /// additional ones on request (via IWidgetLauncher, called from
    /// PcCommandHandler) — each appearing as a native, movable,
    /// resizable, hideable, closeable, pinnable panel on the shared
    /// canvas rather than a separate OS window. Adding a new widget type
    /// is one more call in RegisterDefinitions; nothing else here needs
    /// to change.
    /// </summary>
    public class WidgetHost : IWidgetLauncher
    {
        private const double DefaultWidgetWidth = 260;
        private const double DefaultWidgetHeight = 190;
        private const double EdgeMargin = 32;

        private readonly Canvas _canvas;
        private readonly FrameworkElement? _orbReference;
        private readonly Dictionary<string, WidgetDefinition> _definitions = new(StringComparer.OrdinalIgnoreCase);
        private readonly Dictionary<string, WidgetFrame> _activeFrames = new(StringComparer.OrdinalIgnoreCase);

        private double _width;
        private double _height;
        private int _cascadeCounter;

        public WidgetHost(
            Canvas canvas,
            double width,
            double height,
            IMemoryStore memoryStore,
            FrameworkElement? orbReference = null)
        {
            _canvas = canvas;
            _width = width;
            _height = height;
            _orbReference = orbReference;

            RegisterDefinitions(memoryStore);
        }

        /// <summary>Shows every widget flagged IsDefaultVisible. Call once at startup.</summary>
        public void ShowDefaultWidgets()
        {
            foreach (var definition in _definitions.Values.Where(d => d.IsDefaultVisible))
            {
                TryShowWidget(definition.Id);
            }
        }

        public bool TryShowWidget(string widgetNameOrAlias)
        {
            var definition = FindDefinition(widgetNameOrAlias);
            if (definition == null)
            {
                return false;
            }

            if (_activeFrames.TryGetValue(definition.Id, out var existing))
            {
                existing.Visibility = Visibility.Visible;
                WidgetFrame.BringToFront(existing);
                return true;
            }

            var corner = AssignCorner();
            var frame = new WidgetFrame(_canvas, definition.Id, definition.DisplayName, definition.CreateContent(), corner, _orbReference)
            {
                Width = DefaultWidgetWidth,
                Height = DefaultWidgetHeight
            };
            frame.HideRequested += HideWidget;
            frame.CloseRequested += CloseWidget;

            PositionForCorner(frame, corner);

            _canvas.Children.Add(frame);
            _activeFrames[definition.Id] = frame;

            Logger.LogInfo($"Widget shown: {definition.DisplayName}.");
            return true;
        }

        public void HideWidget(string widgetId)
        {
            if (_activeFrames.TryGetValue(widgetId, out var frame))
            {
                frame.Visibility = Visibility.Collapsed;
            }
        }

        public void CloseWidget(string widgetId)
        {
            if (_activeFrames.TryGetValue(widgetId, out var frame))
            {
                frame.StopAnimating();
                _canvas.Children.Remove(frame);
                _activeFrames.Remove(widgetId);
            }
        }

        /// <summary>
        /// Hides every currently open widget without closing it — used
        /// when Nova goes to sleep. Distinct from CloseWidget: nothing
        /// is removed, so ShowAllWidgets can bring back exactly what was
        /// open before, not just the default set.
        /// </summary>
        public void HideAllWidgets()
        {
            foreach (var frame in _activeFrames.Values)
            {
                frame.Visibility = Visibility.Collapsed;
            }
        }

        /// <summary>Reverses HideAllWidgets — used when Nova wakes up.</summary>
        public void ShowAllWidgets()
        {
            foreach (var frame in _activeFrames.Values)
            {
                frame.Visibility = Visibility.Visible;
            }
        }

        /// <summary>Repositions only the widgets still anchored to a
        /// corner (i.e. never manually dragged) after a window resize.</summary>
        public void Resize(double width, double height)
        {
            _width = width;
            _height = height;

            foreach (var frame in _activeFrames.Values)
            {
                if (frame.Anchor != WidgetCorner.None)
                {
                    PositionForCorner(frame, frame.Anchor);
                }
            }
        }

        private WidgetDefinition? FindDefinition(string nameOrAlias)
        {
            var key = (nameOrAlias ?? string.Empty).Trim();
            if (key.Length == 0)
            {
                return null;
            }

            if (_definitions.TryGetValue(key, out var byId))
            {
                return byId;
            }

            return _definitions.Values.FirstOrDefault(d =>
                d.Aliases.Any(a => string.Equals(a, key, StringComparison.OrdinalIgnoreCase)));
        }

        private WidgetCorner AssignCorner()
        {
            // Only the four default widgets get a "real" corner; anything
            // opened afterward cascades near the center instead so it
            // doesn't collide with them.
            var corners = new[] { WidgetCorner.TopLeft, WidgetCorner.TopRight, WidgetCorner.BottomLeft, WidgetCorner.BottomRight };
            var used = _activeFrames.Values.Select(f => f.Anchor).ToHashSet();

            foreach (var corner in corners)
            {
                if (!used.Contains(corner))
                {
                    return corner;
                }
            }

            return WidgetCorner.None;
        }

        private void PositionForCorner(WidgetFrame frame, WidgetCorner corner)
        {
            double left, top;

            switch (corner)
            {
                case WidgetCorner.TopLeft:
                    left = EdgeMargin;
                    top = EdgeMargin;
                    break;
                case WidgetCorner.TopRight:
                    left = _width - frame.Width - EdgeMargin;
                    top = EdgeMargin;
                    break;
                case WidgetCorner.BottomLeft:
                    left = EdgeMargin;
                    top = _height - frame.Height - EdgeMargin;
                    break;
                case WidgetCorner.BottomRight:
                    left = _width - frame.Width - EdgeMargin;
                    top = _height - frame.Height - EdgeMargin;
                    break;
                default:
                    // Cascade on-request widgets so repeated opens don't stack exactly on top of each other.
                    var offset = (_cascadeCounter++ % 6) * 28;
                    left = (_width / 2) - (frame.Width / 2) + offset;
                    top = (_height / 2) - (frame.Height / 2) + offset - 160;
                    break;
            }

            Canvas.SetLeft(frame, Math.Max(0, left));
            Canvas.SetTop(frame, Math.Max(0, top));
        }

        /// <summary>
        /// Weather, Calendar, Tasks, Music, and Chat used to register
        /// here as default floating widgets — they now live in the
        /// permanent Sidebar and ChatBar instead (see Sidebar.cs,
        /// ChatBar.cs, constructed alongside this in MainWindow), so
        /// they've been removed from this registry entirely, not just
        /// hidden. WidgetHost/WidgetFrame are otherwise unchanged and
        /// still handle anything Nova shows on request, like News below.
        /// </summary>
        private void RegisterDefinitions(IMemoryStore memoryStore)
        {
            Register("news", "News", new[] { "news", "the news", "headlines" }, isDefault: false,
                () => WidgetContent.BuildPlaceholder("Not yet connected to a news source.\nSay \"open news in Chrome\" to read it there for now."));
        }

        private void Register(string id, string displayName, string[] aliases, bool isDefault, Func<FrameworkElement> createContent)
        {
            _definitions[id] = new WidgetDefinition(id, displayName, aliases, isDefault, createContent);
        }
    }
}
