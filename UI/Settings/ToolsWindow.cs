using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using Nova.Core;
using Nova.Core.Agent;
using Nova.Orchestrator;
using Nova.Orchestrator.Agent;
using Nova.Orchestrator.Agent.Tools;
using Nova.Utilities;

namespace Nova.UI.Settings
{
    /// <summary>
    /// Modal window displaying all available Nova tools and commands.
    /// Organized by category with search/filter capability.
    /// </summary>
    public sealed class ToolsWindow : Window
    {
        private readonly IApiKeysProvider _apiKeysStore;
        private readonly IAgent? _agent;
        private readonly NovaOrchestrator? _orchestrator;
        private readonly List<ToolInfo> _allTools = new();
        private TextBox? _searchBox;
        private ListBox? _toolList;
        private ComboBox? _categoryFilter;

        private static readonly Brush BgBrush = Freeze(new SolidColorBrush(Color.FromRgb(0x0A, 0x0E, 0x0C)));
        private static readonly Brush CardBg = Freeze(new SolidColorBrush(Color.FromRgb(0x0E, 0x14, 0x1C)));
        private static readonly Brush WindowBorderBrush = Freeze(new SolidColorBrush(Color.FromArgb(0x66, 0x4D, 0xD0, 0xE1)));
        private static readonly Brush Accent = Freeze(new SolidColorBrush(Color.FromRgb(0x4D, 0xD0, 0xE1)));
        private static readonly Brush TextPrimary = Freeze(new SolidColorBrush(Color.FromRgb(0xE0, 0xF7, 0xFA)));
        private static readonly Brush TextMuted = Freeze(new SolidColorBrush(Color.FromRgb(0x9C, 0xA8, 0xB4)));
        private static readonly Brush TextDim = Freeze(new SolidColorBrush(Color.FromRgb(0x60, 0x6C, 0x78)));

        private static T Freeze<T>(T b) where T : Freezable { b.Freeze(); return b; }

        public ToolsWindow(IApiKeysProvider apiKeysStore, IAgent? agent, NovaOrchestrator? orchestrator)
        {
            _apiKeysStore = apiKeysStore;
            _agent = agent;
            _orchestrator = orchestrator;

            Title = "Nova Tools";
            Width = 700;
            Height = 550;
            MinWidth = 600;
            MinHeight = 450;
            WindowStartupLocation = WindowStartupLocation.CenterOwner;
            Background = BgBrush;
            WindowStyle = WindowStyle.SingleBorderWindow;
            ResizeMode = ResizeMode.CanResize;
            ShowInTaskbar = false;
            BorderBrush = WindowBorderBrush;
            BorderThickness = new Thickness(1);

            BuildToolsList();
            InitializeUI();
        }

        private void BuildToolsList()
        {
            // PC Control tools
            _allTools.Add(new ToolInfo("windows_open_app", "Windows", "Open Application", "Launch any Windows application by name (e.g., notepad, chrome, spotify)", ToolCategory.Windows));
            _allTools.Add(new ToolInfo("windows_close_app", "Windows", "Close Application", "Close a running Windows application by name", ToolCategory.Windows));
            _allTools.Add(new ToolInfo("file_search", "Windows", "Search Files", "Search the file system for files matching a name", ToolCategory.FileSystem));
            _allTools.Add(new ToolInfo("file_list", "Windows", "List Directory", "List the immediate contents of a directory", ToolCategory.FileSystem));
            _allTools.Add(new ToolInfo("file_read", "Windows", "Read File", "Read the text contents of a file (capped at 64KB)", ToolCategory.FileSystem));
            _allTools.Add(new ToolInfo("create_folder", "Windows", "Create Folder", "Create a folder at the given path", ToolCategory.FileSystem));
            _allTools.Add(new ToolInfo("browser_open", "Windows", "Open Browser", "Open a URL or named topic in the default browser", ToolCategory.Browser));
            _allTools.Add(new ToolInfo("system_info", "System", "System Info", "Get current system information: OS, time, memory, disk, working directory", ToolCategory.SystemInfo));
            _allTools.Add(new ToolInfo("process_list", "System", "Process List", "List currently running processes", ToolCategory.Process));

            // Memory tools
            _allTools.Add(new ToolInfo("memory_remember", "Memory", "Remember", "Remember a fact for future reference", ToolCategory.Memory));
            _allTools.Add(new ToolInfo("memory_recall", "Memory", "Recall", "Search long-term memory for facts relevant to a query", ToolCategory.Memory));

            // Calendar & Tasks
            _allTools.Add(new ToolInfo("calendar_add", "Productivity", "Add Calendar Event", "Add an event to the local calendar", ToolCategory.General));
            _allTools.Add(new ToolInfo("calendar_list", "Productivity", "List Calendar Events", "List upcoming calendar events", ToolCategory.General));
            _allTools.Add(new ToolInfo("task_add", "Productivity", "Add Task", "Add a task to the local task list", ToolCategory.General));
            _allTools.Add(new ToolInfo("task_list", "Productivity", "List Tasks", "List tasks from the local task store", ToolCategory.General));
            _allTools.Add(new ToolInfo("task_complete", "Productivity", "Complete Task", "Mark a task as completed", ToolCategory.General));

            // Screen Awareness
            _allTools.Add(new ToolInfo("screen_capture", "Vision", "Screen Capture", "Capture a screenshot with multi-monitor, region, and active window support", ToolCategory.SystemInfo));
            _allTools.Add(new ToolInfo("screen_analyze", "Vision", "Analyze Screen", "Analyze screen content using OCR + vision model", ToolCategory.Research));
            _allTools.Add(new ToolInfo("screen_error_detect", "Vision", "Detect Errors", "Detect error messages, crash dialogs, or error indicators on screen", ToolCategory.Research));
            _allTools.Add(new ToolInfo("screen_ocr", "Vision", "Screen OCR", "Extract text from the screen using OCR", ToolCategory.SystemInfo));

            // Autonomous Tasks
            _allTools.Add(new ToolInfo("autonomous_task", "Automation", "Autonomous Task", "Create and execute a complex autonomous task", ToolCategory.General));
            _allTools.Add(new ToolInfo("task_status", "Automation", "Task Status", "Get the status of an autonomous task", ToolCategory.General));
            _allTools.Add(new ToolInfo("autonomous_task_list", "Automation", "List Tasks", "List all autonomous tasks", ToolCategory.General));
            _allTools.Add(new ToolInfo("task_cancel", "Automation", "Cancel Task", "Cancel a running autonomous task", ToolCategory.General));
            _allTools.Add(new ToolInfo("task_queue", "Automation", "Task Queue", "Manage the autonomous task queue", ToolCategory.General));
            _allTools.Add(new ToolInfo("task_history", "Automation", "Task History", "Query autonomous task history", ToolCategory.General));

            // Web Research
            _allTools.Add(new ToolInfo("web_research", "Research", "Web Research", "Perform deep web research on a topic with citations", ToolCategory.Research));

            // GUI Automation
            _allTools.Add(new ToolInfo("gui_automate", "Automation", "GUI Automate", "Automate GUI interactions using Windows UI Automation or PyAutoGUI", ToolCategory.SystemInfo));

            // Offline Core
            _allTools.Add(new ToolInfo("offline_core", "Offline", "Offline Core", "Use Nova's offline capabilities when no internet/AI is available", ToolCategory.General));

            // Multi-Model Verification
            _allTools.Add(new ToolInfo("verify_result", "Verification", "Verify Result", "Verify an important result using a second AI model", ToolCategory.General));

            // VPN
            _allTools.Add(new ToolInfo("vpn_control", "Network", "VPN Control", "Control VPN connections", ToolCategory.SystemInfo));

            // System Intelligence
            _allTools.Add(new ToolInfo("system_diagnostics", "System", "System Diagnostics", "Run comprehensive system diagnostics", ToolCategory.SystemInfo));
            _allTools.Add(new ToolInfo("storage_tool", "System", "Storage Info", "Get detailed storage information", ToolCategory.SystemInfo));
            _allTools.Add(new ToolInfo("download_manager", "System", "Download Manager", "Manage file downloads", ToolCategory.SystemInfo));

            // Security
            _allTools.Add(new ToolInfo("danger_mode", "System", "Danger Mode", "Control Danger Mode for sensitive operations", ToolCategory.General));
            _allTools.Add(new ToolInfo("credential_vault", "System", "Credential Vault", "Manage secure credentials", ToolCategory.General));

            // Home Sense
            _allTools.Add(new ToolInfo("home_sense", "Home", "Home Sense", "Home Sense device monitoring", ToolCategory.General));

            // Agent Tools
            _allTools.Add(new ToolInfo("ai_chat", "Agent", "AI Chat", "Direct AI model conversation", ToolCategory.General));
            _allTools.Add(new ToolInfo("weather", "Agent", "Weather", "Get current weather information", ToolCategory.General));
            _allTools.Add(new ToolInfo("music_control", "Agent", "Music Control", "Control music playback", ToolCategory.General));
            _allTools.Add(new ToolInfo("now_playing", "Agent", "Now Playing", "Show currently playing track", ToolCategory.General));
            _allTools.Add(new ToolInfo("project_set_current", "Agent", "Set Current Project", "Set the current project context", ToolCategory.General));
            _allTools.Add(new ToolInfo("project_get_current", "Agent", "Get Current Project", "Get the current project context", ToolCategory.General));
            _allTools.Add(new ToolInfo("record_activity", "Agent", "Record Activity", "Record an activity to the timeline", ToolCategory.General));

            // Workflow/Automation
            _allTools.Add(new ToolInfo("workflow_run", "Automation", "Run Workflow", "Run a named automation workflow", ToolCategory.Automation));
            _allTools.Add(new ToolInfo("automation_stop", "Automation", "Emergency Stop", "Trigger emergency stop on current workflow", ToolCategory.Automation));
            _allTools.Add(new ToolInfo("session_control", "System", "Session Control", "Change Nova's operating mode (sleep/wake/shutdown)", ToolCategory.General));

            // Deep Search
            _allTools.Add(new ToolInfo("deep_search", "Research", "Deep Search", "Perform deep web search", ToolCategory.Research));

            // Widgets
            _allTools.Add(new ToolInfo("widget_open", "Widgets", "Open Widget", "Open a widget inside Nova (e.g., news)", ToolCategory.Widget));

            // Background Automation
            _allTools.Add(new ToolInfo("background_task", "Automation", "Background Task", "Run a complex automation task in the background", ToolCategory.Automation));
            _allTools.Add(new ToolInfo("browser_automate", "Automation", "Browser Automate", "Automate browser interactions", ToolCategory.Browser));
            _allTools.Add(new ToolInfo("window_manage", "System", "Window Manage", "Manage application windows", ToolCategory.SystemInfo));

            // Parallel Tasks
            _allTools.Add(new ToolInfo("parallel_task_submit", "Parallel", "Submit Parallel Task", "Submit a task for parallel execution", ToolCategory.Automation));
            _allTools.Add(new ToolInfo("parallel_task_control", "Parallel", "Control Parallel Task", "Control a parallel task (cancel, pause, resume)", ToolCategory.Automation));
            _allTools.Add(new ToolInfo("parallel_task_status", "Parallel", "Parallel Task Status", "Get status of parallel tasks", ToolCategory.Automation));
            _allTools.Add(new ToolInfo("parallel_task_resources", "Parallel", "Parallel Task Resources", "View current resource locks", ToolCategory.SystemInfo));
            _allTools.Add(new ToolInfo("parallel_composite_task", "Parallel", "Composite Task", "Create a composite task with subtasks", ToolCategory.Automation));
        }

        private void InitializeUI()
        {
            var grid = new Grid();
            grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto }); // Header
            grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto }); // Filter
            grid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) }); // Content
            grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto }); // Footer

            // Header
            var headerBorder = new Border
            {
                Background = CardBg,
                BorderBrush = BorderBrush,
                BorderThickness = new Thickness(0, 0, 0, 1),
                Padding = new Thickness(20, 16, 20, 16)
            };
            var headerGrid = new Grid();
            headerGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            headerGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            var titleText = new TextBlock
            {
                Text = "NOVA TOOLS",
                FontFamily = new FontFamily("Segoe UI"),
                FontSize = 16,
                FontWeight = FontWeights.SemiBold,
                Foreground = TextPrimary,
                VerticalAlignment = VerticalAlignment.Center
            };
            headerGrid.Children.Add(titleText);
            Grid.SetColumn(titleText, 0);

            var countText = new TextBlock
            {
                Text = $"{_allTools.Count} tools available",
                FontFamily = new FontFamily("Segoe UI"),
                FontSize = 11,
                Foreground = TextMuted,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(0, 0, 16, 0)
            };
            headerGrid.Children.Add(countText);
            Grid.SetColumn(countText, 1);

            headerBorder.Child = headerGrid;
            grid.Children.Add(headerBorder);
            Grid.SetRow(headerBorder, 0);

            // Search/Filter bar
            var filterBorder = new Border
            {
                Background = CardBg,
                BorderBrush = BorderBrush,
                BorderThickness = new Thickness(0, 0, 0, 1),
                Padding = new Thickness(16, 12, 16, 12)
            };
            var filterGrid = new Grid();
            filterGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            filterGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            _searchBox = new TextBox
            {
                FontFamily = new FontFamily("Segoe UI"),
                FontSize = 13,
                Foreground = TextPrimary,
                Background = Freeze(new SolidColorBrush(Color.FromRgb(0x0A, 0x10, 0x18))),
                BorderBrush = Freeze(new SolidColorBrush(Color.FromArgb(0x44, 0x4D, 0xD0, 0xE1))),
                BorderThickness = new Thickness(1),
                Padding = new Thickness(12, 8, 12, 8),
                Margin = new Thickness(0, 0, 12, 0),
                VerticalAlignment = VerticalAlignment.Center
            };
            // Add placeholder text via GotFocus/LostFocus
            _searchBox.Text = "Search tools...";
            _searchBox.Foreground = TextDim;
            _searchBox.GotFocus += (s, e) =>
            {
                if (_searchBox.Text == "Search tools...")
                {
                    _searchBox.Text = "";
                    _searchBox.Foreground = TextPrimary;
                }
            };
            _searchBox.LostFocus += (s, e) =>
            {
                if (string.IsNullOrWhiteSpace(_searchBox.Text))
                {
                    _searchBox.Text = "Search tools...";
                    _searchBox.Foreground = TextDim;
                }
            };
            _searchBox.TextChanged += (s, e) => FilterTools();
            filterGrid.Children.Add(_searchBox);
            Grid.SetColumn(_searchBox, 0);

            _categoryFilter = new ComboBox
            {
                FontFamily = new FontFamily("Segoe UI"),
                FontSize = 12,
                Foreground = TextPrimary,
                Background = Freeze(new SolidColorBrush(Color.FromRgb(0x0A, 0x10, 0x18))),
                BorderBrush = Freeze(new SolidColorBrush(Color.FromArgb(0x44, 0x4D, 0xD0, 0xE1))),
                BorderThickness = new Thickness(1),
                Padding = new Thickness(8, 4, 8, 4),
                MinWidth = 160,
                VerticalAlignment = VerticalAlignment.Center,
                ItemsSource = new[] { "All" }.Concat(_allTools.Select(t => t.Category).Distinct().OrderBy(x => x))
            };
            _categoryFilter.SelectedIndex = 0;
            _categoryFilter.SelectionChanged += (s, e) => FilterTools();
            filterGrid.Children.Add(_categoryFilter);
            Grid.SetColumn(_categoryFilter, 1);

            filterBorder.Child = filterGrid;
            grid.Children.Add(filterBorder);
            Grid.SetRow(filterBorder, 1);

            // Tool list
            _toolList = new ListBox
            {
                Background = BgBrush,
                BorderBrush = BorderBrush,
                BorderThickness = new Thickness(1),
                ItemTemplate = CreateToolTemplate()
            };
            _toolList.ItemsSource = _allTools;
            _toolList.MouseDoubleClick += ToolList_MouseDoubleClick;
            grid.Children.Add(_toolList);
            Grid.SetRow(_toolList, 2);

            // Footer
            var footerBorder = new Border
            {
                Background = CardBg,
                BorderBrush = BorderBrush,
                BorderThickness = new Thickness(0, 1, 0, 0),
                Padding = new Thickness(16, 10, 16, 10)
            };
            var footerText = new TextBlock
            {
                Text = "Double-click a tool to see detailed usage. Use the search box or category filter to narrow results.",
                FontFamily = new FontFamily("Segoe UI"),
                FontSize = 11,
                Foreground = TextDim,
                VerticalAlignment = VerticalAlignment.Center
            };
            footerBorder.Child = footerText;
            grid.Children.Add(footerBorder);
            Grid.SetRow(footerBorder, 3);

            Content = grid;
        }

        private DataTemplate CreateToolTemplate()
        {
            const string xaml = @"
                <DataTemplate xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation'
                              xmlns:x='http://schemas.microsoft.com/winfx/2006/xaml'
                              xmlns:sys='clr-namespace:System;assembly=mscorlib'>
                    <Border Background='#0E141C' BorderBrush='#1A1F26' BorderThickness='0,0,0,1' Padding='16,12,16,12' Margin='4,0,4,0'>
                        <Grid>
                            <Grid.ColumnDefinitions>
                                <ColumnDefinition Width='Auto'/>
                                <ColumnDefinition Width='*'/>
                                <ColumnDefinition Width='Auto'/>
                            </Grid.ColumnDefinitions>
                            <!-- Category badge -->
                            <Border Grid.Column='0' Background='#1A2C36' BorderBrush='#4DD0E1' BorderThickness='1' CornerRadius='3' Padding='6,2,6,2' Margin='0,0,12,0' VerticalAlignment='Center'>
                                <TextBlock Text='{Binding Category}' FontFamily='Segoe UI' FontSize='9' FontWeight='SemiBold' Foreground='#4DD0E1' />
                            </Border>
                            <!-- Name & Description -->
                            <StackPanel Grid.Column='1' Margin='0,0,12,0' VerticalAlignment='Center'>
                                <TextBlock Text='{Binding Name}' FontFamily='Segoe UI' FontSize='12' FontWeight='SemiBold' Foreground='#E0F7FA' />
                                <TextBlock Text='{Binding Description}' FontFamily='Segoe UI' FontSize='10' Foreground='#9CA8B4' Margin='0,2,0,0' MaxWidth='400' TextTrimming='CharacterEllipsis' />
                            </StackPanel>
                            <!-- Tool name (code) -->
                            <TextBlock Grid.Column='2' Text='{Binding ToolName}' FontFamily='Consolas' FontSize='10' Foreground='#606C78' VerticalAlignment='Center' Margin='12,0,0,0' />
                        </Grid>
                    </Border>
                </DataTemplate>";
            return (DataTemplate)System.Windows.Markup.XamlReader.Parse(xaml);
        }

        private void FilterTools()
        {
            if (_toolList == null || _searchBox == null || _categoryFilter == null) return;

            var searchText = _searchBox.Text?.ToLowerInvariant() ?? "";
            if (searchText == "search tools...") searchText = "";
            var selectedCategory = _categoryFilter.SelectedItem as string ?? "All";

            var filtered = _allTools.Where(t =>
                (selectedCategory == "All" || t.Category == selectedCategory) &&
                (string.IsNullOrEmpty(searchText) ||
                 t.Name.ToLowerInvariant().Contains(searchText) ||
                 t.Description.ToLowerInvariant().Contains(searchText) ||
                 t.ToolName.ToLowerInvariant().Contains(searchText) ||
                 t.Category.ToLowerInvariant().Contains(searchText)));

            _toolList.ItemsSource = filtered.ToList();
        }

        private void ToolList_MouseDoubleClick(object sender, MouseButtonEventArgs e)
        {
            if (_toolList?.SelectedItem is ToolInfo tool)
            {
                ShowToolDetail(tool);
            }
        }

        private void ShowToolDetail(ToolInfo tool)
        {
            var detailWindow = new Window
            {
                Title = $"Tool: {tool.Name}",
                Width = 500,
                Height = 350,
                MinWidth = 450,
                MinHeight = 300,
                WindowStartupLocation = WindowStartupLocation.CenterOwner,
                Owner = this,
                Background = BgBrush,
                WindowStyle = WindowStyle.SingleBorderWindow,
                ResizeMode = ResizeMode.CanResize
            };

            var border = new Border
            {
                Background = CardBg,
                BorderBrush = BorderBrush,
                BorderThickness = new Thickness(1),
                Padding = new Thickness(24),
                Margin = new Thickness(16)
            };

            var stack = new StackPanel();
            stack.Children.Add(new TextBlock
            {
                Text = tool.Name,
                FontFamily = new FontFamily("Segoe UI"),
                FontSize = 18,
                FontWeight = FontWeights.SemiBold,
                Foreground = TextPrimary,
                Margin = new Thickness(0, 0, 0, 8)
            });
            stack.Children.Add(new TextBlock
            {
                Text = tool.Description,
                FontFamily = new FontFamily("Segoe UI"),
                FontSize = 13,
                Foreground = TextMuted,
                Margin = new Thickness(0, 0, 0, 16),
                TextWrapping = TextWrapping.Wrap
            });

            // Details grid
            var grid = new Grid();
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

            AddDetailRow(grid, 0, "Tool Name:", tool.ToolName, TextMuted, TextPrimary);
            AddDetailRow(grid, 1, "Category:", tool.Category, TextMuted, TextPrimary);
            AddDetailRow(grid, 2, "Requires Confirmation:", tool.RequiresConfirmation ? "Yes" : "No", TextMuted, tool.RequiresConfirmation ? Accent : TextMuted);
            AddDetailRow(grid, 3, "Timeout:", $"{tool.TimeoutMs / 1000}s", TextMuted, TextPrimary);

            stack.Children.Add(grid);

            var closeBtn = new Button
            {
                Content = "Close",
                Width = 100,
                Height = 36,
                Margin = new Thickness(0, 20, 0, 0),
                HorizontalAlignment = HorizontalAlignment.Right,
                Background = Accent,
                Foreground = Freeze(new SolidColorBrush(Color.FromRgb(0x0A, 0x14, 0x1E))),
                FontFamily = new FontFamily("Segoe UI"),
                FontSize = 12,
                FontWeight = FontWeights.SemiBold,
                BorderThickness = new Thickness(0)
            };
            closeBtn.Click += (s, e) => detailWindow.Close();
            stack.Children.Add(closeBtn);

            border.Child = stack;
            detailWindow.Content = border;
            detailWindow.ShowDialog();
        }

        private void AddDetailRow(Grid grid, int row, string label, string value, Brush labelBrush, Brush valueBrush)
        {
            var labelText = new TextBlock
            {
                Text = label,
                FontFamily = new FontFamily("Segoe UI"),
                FontSize = 11,
                Foreground = labelBrush,
                VerticalAlignment = VerticalAlignment.Center
            };
            grid.Children.Add(labelText);
            Grid.SetRow(labelText, row);
            Grid.SetColumn(labelText, 0);

            var valueText = new TextBlock
            {
                Text = value,
                FontFamily = new FontFamily("Consolas"),
                FontSize = 11,
                Foreground = valueBrush,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(12, 0, 0, 0)
            };
            grid.Children.Add(valueText);
            Grid.SetRow(valueText, row);
            Grid.SetColumn(valueText, 1);
        }
    }

    internal sealed class ToolInfo
    {
        public string ToolName { get; }
        public string Category { get; }
        public string Name { get; }
        public string Description { get; }
        public ToolCategory ToolCategory { get; }
        public bool RequiresConfirmation => ToolCategory switch
        {
            ToolCategory.Windows or ToolCategory.FileSystem or ToolCategory.Browser or ToolCategory.Automation or ToolCategory.General => true,
            _ => false
        };
        public int TimeoutMs => ToolCategory switch
        {
            ToolCategory.Research => 60000,
            ToolCategory.Automation => 120000,
            _ => 30000
        };

        public ToolInfo(string toolName, string category, string name, string description, ToolCategory toolCategory)
        {
            ToolName = toolName;
            Category = category;
            Name = name;
            Description = description;
            ToolCategory = toolCategory;
        }
    }
}