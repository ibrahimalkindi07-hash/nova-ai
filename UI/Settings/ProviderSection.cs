using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using Nova.Core;
using Nova.Utilities;

namespace Nova.UI.Settings
{
    public class ProviderSection
    {
        private readonly ProviderKind _kind;
        private readonly string _helpText;
        private readonly StackPanel _root = new StackPanel { Margin = new Thickness(0, 0, 0, 12) };
        private readonly List<ApiKeyEntry> _entries = new();

        public UIElement Root => _root;

        public ProviderSection(ProviderKind kind, string helpText)
        {
            _kind = kind;
            _helpText = helpText;
            BuildUI();
        }

        private void BuildUI()
        {
            var header = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 8) };
            var title = new TextBlock
            {
                Text = _kind.ToString(),
                FontSize = 14,
                FontWeight = FontWeights.SemiBold,
                Foreground = new SolidColorBrush(Color.FromRgb(0xE0, 0xF7, 0xFA)),
                VerticalAlignment = VerticalAlignment.Center
            };
            header.Children.Add(title);

            var helpBtn = new Button
            {
                Content = "?",
                Width = 24,
                Height = 24,
                Margin = new Thickness(8, 0, 0, 0),
                Padding = new Thickness(0),
                Background = new SolidColorBrush(Color.FromArgb(0x40, 0x4D, 0xD0, 0xE1)),
                Foreground = new SolidColorBrush(Color.FromRgb(0xE0, 0xF7, 0xFA)),
                BorderBrush = new SolidColorBrush(Color.FromArgb(0x80, 0x4D, 0xD0, 0xE1)),
                BorderThickness = new Thickness(1),
                Cursor = Cursors.Hand,
                ToolTip = _helpText
            };
            header.Children.Add(helpBtn);

            var addBtn = new Button
            {
                Content = "+ Add Key",
                Style = (Style)Application.Current.FindResource("SmallButton"),
                Margin = new Thickness(0, 0, 0, 8)
            };
            addBtn.Click += (s, e) => AddEntry();
            header.Children.Add(addBtn);

            _root.Children.Add(header);

            var entriesPanel = new StackPanel { Margin = new Thickness(0, 0, 0, 8) };
            _root.Children.Add(entriesPanel);
            _root.Tag = entriesPanel;
        }

        public void LoadEntries(IReadOnlyList<ApiKeyEntry> entries)
        {
            var entriesPanel = _root.Tag as StackPanel;
            if (entriesPanel == null) return;

            entriesPanel.Children.Clear();
            _entries.Clear();

            foreach (var entry in entries)
            {
                AddEntryToUI(entriesPanel, entry);
            }
        }

        private void AddEntry()
        {
            var entry = new ApiKeyEntry(Guid.NewGuid().ToString("N")[..8], "");
            _entries.Add(entry);
            var entriesPanel = _root.Tag as StackPanel;
            if (entriesPanel != null)
            {
                AddEntryToUI(entriesPanel, entry);
            }
        }

        private void AddEntryToUI(StackPanel panel, ApiKeyEntry entry)
        {
            var border = new Border
            {
                Background = new SolidColorBrush(Color.FromRgb(0x0A, 0x0E, 0x14)),
                BorderBrush = new SolidColorBrush(Color.FromArgb(0x40, 0x4D, 0xD0, 0xE1)),
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(6),
                Padding = new Thickness(12),
                Margin = new Thickness(0, 0, 0, 8)
            };

            var grid = new Grid();
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            var label = new TextBox
            {
                Text = entry.Label,
                Background = new SolidColorBrush(Color.FromRgb(0x0A, 0x0E, 0x14)),
                Foreground = new SolidColorBrush(Color.FromRgb(0xE0, 0xF7, 0xFA)),
                BorderBrush = new SolidColorBrush(Color.FromArgb(0x40, 0x4D, 0xD0, 0xE1)),
                BorderThickness = new Thickness(1),
                Padding = new Thickness(8, 6, 8, 6),
                FontSize = 12,
                CaretBrush = new SolidColorBrush(Color.FromRgb(0x4D, 0xD0, 0xE1)),
                MinWidth = 120
            };
            label.LostFocus += (s, e) => { entry.Label = label.Text; };
            Grid.SetColumn(label, 0);
            grid.Children.Add(label);

            var keyBox = new PasswordBox
            {
                Password = entry.Key,
                Background = new SolidColorBrush(Color.FromRgb(0x0A, 0x0E, 0x14)),
                Foreground = new SolidColorBrush(Color.FromRgb(0xE0, 0xF7, 0xFA)),
                BorderBrush = new SolidColorBrush(Color.FromArgb(0x40, 0x4D, 0xD0, 0xE1)),
                BorderThickness = new Thickness(1),
                Padding = new Thickness(8, 6, 8, 6),
                FontSize = 12,
                CaretBrush = new SolidColorBrush(Color.FromRgb(0x4D, 0xD0, 0xE1)),
                Width = 250
            };
            keyBox.PasswordChanged += (s, e) => { entry.Key = keyBox.Password; };
            Grid.SetColumn(keyBox, 1);
            grid.Children.Add(keyBox);

            var removeBtn = new Button
            {
                Content = "✕",
                Style = (Style)Application.Current.FindResource("DangerButton"),
                Padding = new Thickness(8, 4, 8, 4),
                Margin = new Thickness(8, 0, 0, 0)
            };
            removeBtn.Click += (s, e) =>
            {
                _entries.Remove(entry);
                var panel = _root.Tag as StackPanel;
                if (panel != null) panel.Children.Remove(border);
            };
            Grid.SetColumn(removeBtn, 2);
            grid.Children.Add(removeBtn);

            border.Child = grid;
            panel.Children.Add(border);
        }

        public IReadOnlyList<ApiKeyEntry> GetEntries() => _entries.AsReadOnly();
    }
}