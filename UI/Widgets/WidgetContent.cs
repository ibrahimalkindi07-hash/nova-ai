using System;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using Nova.Core;
using Nova.Utilities;

namespace Nova.UI.Widgets
{
    /// <summary>
    /// Builds the inner content shown inside a WidgetFrame for each
    /// widget type. Kept separate from WidgetFrame (the chrome) and
    /// WidgetHost (the registry/placement) so each stays focused on one
    /// job. Tasks and Calendar read/write through IMemoryStore only —
    /// exactly what was already built in the Memory module, nothing new.
    /// </summary>
    internal static class WidgetContent
    {
        public static FrameworkElement BuildPlaceholder(string message)
        {
            return new TextBlock
            {
                Text = message,
                // Neutral near-white gray, not the old purple-tinted
                // color — secondary/placeholder text stays dimmer than
                // Brushes.White (used for real content) but without a
                // color tint, matching the matte-black + white interface.
                Foreground = new SolidColorBrush(Color.FromRgb(0xB4, 0xB4, 0xB8)),
                FontSize = 12,
                TextWrapping = TextWrapping.Wrap,
                VerticalAlignment = VerticalAlignment.Top
            };
        }

        public static FrameworkElement BuildCalendar(IMemoryStore memoryStore)
        {
            var panel = new StackPanel();
            Refresh();
            return panel;

            void Refresh()
            {
                panel.Children.Clear();

                var entries = memoryStore.GetByCategory(MemoryCategory.ImportantDate)
                    .Concat(memoryStore.GetByCategory(MemoryCategory.ExamDate))
                    .OrderBy(e => e.CreatedAt)
                    .ToList();

                if (entries.Count == 0)
                {
                    panel.Children.Add(BuildPlaceholder("No dates remembered yet."));
                    return;
                }

                foreach (var entry in entries)
                {
                    var label = entry.Category == MemoryCategory.ExamDate ? "Exam" : "Date";
                    panel.Children.Add(new TextBlock
                    {
                        Text = $"[{label}] {entry.Content}",
                        Foreground = Brushes.White,
                        FontSize = 12,
                        TextWrapping = TextWrapping.Wrap,
                        Margin = new Thickness(0, 0, 0, 6)
                    });
                }
            }
        }

        public static FrameworkElement BuildTasks(IMemoryStore memoryStore)
        {
            var root = new DockPanel();

            var input = new TextBox
            {
                FontSize = 12,
                Padding = new Thickness(4),
                Background = new SolidColorBrush(Color.FromArgb(0x40, 0xFF, 0xFF, 0xFF)),
                Foreground = Brushes.White,
                BorderThickness = new Thickness(0)
            };

            var addButton = new Button
            {
                Content = "+",
                Width = 26,
                Margin = new Thickness(4, 0, 0, 0)
            };

            var inputRow = new Grid { Margin = new Thickness(0, 6, 0, 0) };
            inputRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            inputRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            Grid.SetColumn(input, 0);
            Grid.SetColumn(addButton, 1);
            inputRow.Children.Add(input);
            inputRow.Children.Add(addButton);
            DockPanel.SetDock(inputRow, Dock.Bottom);

            var list = new StackPanel();
            var scroll = new ScrollViewer
            {
                Content = list,
                VerticalScrollBarVisibility = ScrollBarVisibility.Auto
            };

            // inputRow is docked Bottom; scroll is the last child, so it
            // fills whatever space remains above the input row.
            root.Children.Add(inputRow);
            root.Children.Add(scroll);

            Refresh();

            addButton.Click += (s, e) => AddTask();
            input.KeyDown += (s, e) =>
            {
                if (e.Key == Key.Enter)
                {
                    AddTask();
                }
            };

            return root;

            void Refresh()
            {
                list.Children.Clear();
                var tasks = memoryStore.GetByCategory(MemoryCategory.Task);

                if (tasks.Count == 0)
                {
                    list.Children.Add(BuildPlaceholder("No tasks yet."));
                    return;
                }

                foreach (var task in tasks)
                {
                    var row = new StackPanel
                    {
                        Orientation = Orientation.Horizontal,
                        Margin = new Thickness(0, 0, 0, 4)
                    };

                    var check = new CheckBox { VerticalAlignment = VerticalAlignment.Center };
                    check.Checked += (s, e) =>
                    {
                        memoryStore.Forget(task.Id);
                        Refresh();
                    };

                    var text = new TextBlock
                    {
                        Text = task.Content,
                        Foreground = Brushes.White,
                        FontSize = 12,
                        TextWrapping = TextWrapping.Wrap,
                        VerticalAlignment = VerticalAlignment.Center,
                        Margin = new Thickness(6, 0, 0, 0)
                    };

                    row.Children.Add(check);
                    row.Children.Add(text);
                    list.Children.Add(row);
                }
            }

            void AddTask()
            {
                var text = input.Text.Trim();
                if (string.IsNullOrEmpty(text))
                {
                    return;
                }

                memoryStore.Remember(MemoryCategory.Task, text);
                input.Text = string.Empty;
                Refresh();
            }
        }

        /// <summary>
        /// A typed fallback for when the microphone isn't available.
        /// sendMessage is a delegate straight into
        /// NovaOrchestrator.HandleUserInputAsync — the exact same
        /// pipeline voice input goes through (classification, routing,
        /// AI providers or PC commands). This widget only supplies the
        /// text box and transcript; it doesn't decide anything itself.
        /// </summary>
        public static FrameworkElement BuildChat(Func<string, Task<string>> sendMessage)
        {
            var root = new DockPanel();

            var transcript = new StackPanel();
            var scroll = new ScrollViewer
            {
                Content = transcript,
                VerticalScrollBarVisibility = ScrollBarVisibility.Auto
            };

            var input = new TextBox
            {
                FontSize = 12,
                Padding = new Thickness(4),
                Background = new SolidColorBrush(Color.FromArgb(0x40, 0xFF, 0xFF, 0xFF)),
                Foreground = Brushes.White,
                BorderThickness = new Thickness(0)
            };

            var sendButton = new Button
            {
                Content = "Send",
                Margin = new Thickness(4, 0, 0, 0),
                Padding = new Thickness(8, 0, 8, 0)
            };

            var inputRow = new Grid { Margin = new Thickness(0, 6, 0, 0) };
            inputRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            inputRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            Grid.SetColumn(input, 0);
            Grid.SetColumn(sendButton, 1);
            inputRow.Children.Add(input);
            inputRow.Children.Add(sendButton);
            DockPanel.SetDock(inputRow, Dock.Bottom);

            // inputRow is docked Bottom; scroll is the last child, so it
            // fills whatever space remains above the input row.
            root.Children.Add(inputRow);
            root.Children.Add(scroll);

            AppendLine("Type here if voice isn't available.");

            sendButton.Click += (s, e) => Send();
            input.KeyDown += (s, e) =>
            {
                if (e.Key == Key.Enter)
                {
                    Send();
                }
            };

            return root;

            void AppendLine(string text)
            {
                transcript.Children.Add(new TextBlock
                {
                    Text = text,
                    Foreground = new SolidColorBrush(Color.FromRgb(0xB4, 0xB4, 0xB8)),
                    FontSize = 12,
                    TextWrapping = TextWrapping.Wrap,
                    Margin = new Thickness(0, 0, 0, 6)
                });
                scroll.ScrollToBottom();
            }

            void AppendMessage(string speaker, string text)
            {
                transcript.Children.Add(new TextBlock
                {
                    Text = $"{speaker}: {text}",
                    Foreground = Brushes.White,
                    FontSize = 12,
                    TextWrapping = TextWrapping.Wrap,
                    Margin = new Thickness(0, 0, 0, 6)
                });
                scroll.ScrollToBottom();
            }

            async void Send()
            {
                var text = input.Text.Trim();
                if (string.IsNullOrEmpty(text))
                {
                    return;
                }

                input.Text = string.Empty;
                input.IsEnabled = false;
                sendButton.IsEnabled = false;

                AppendMessage("You", text);

                try
                {
                    var reply = await sendMessage(text);
                    AppendMessage("Nova", string.IsNullOrWhiteSpace(reply) ? "(no reply)" : reply);
                }
                catch (Exception ex)
                {
                    ErrorHandler.Handle(ex, "Chat widget send");
                    AppendLine("Something went wrong sending that.");
                }
                finally
                {
                    input.IsEnabled = true;
                    sendButton.IsEnabled = true;
                    input.Focus();
                }
            }
        }
    }
}
