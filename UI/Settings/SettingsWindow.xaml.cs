using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using Nova.Core;
using Nova.Data;
using Nova.Platform;
using Nova.Spotify;
using Nova.Utilities;

namespace Nova.UI.Settings
{
    /// <summary>
    /// The settings dialog. Large, readable, organized into sections.
    /// </summary>
    public partial class SettingsWindow : Window
    {
        private readonly ApiKeysStore _store;
        private readonly SpotifyConfig _spotify;
        private readonly Dictionary<ProviderKind, ProviderSection> _sections = new();
        private readonly Dictionary<ProviderKind, string> _helpText = new()
        {
            [ProviderKind.OpenAI] =
                "Used for: gpt-4o-mini (coding), dall-e-3 (image). Get one at platform.openai.com → API keys.",
            [ProviderKind.Anthropic] =
                "Used for: claude-3-5-sonnet (reasoning). Get one at console.anthropic.com → Settings → API Keys.",
            [ProviderKind.Gemini] =
                "Used for: gemini-1.5-flash (conversation). Get one at aistudio.google.com → API keys.",
            [ProviderKind.ElevenLabs] =
                "Used for: voice output (TTS). Get one at elevenlabs.io → Profile + API key."
        };

        private NovaSettings _novaSettings;

        public SettingsWindow(ApiKeysStore store, SpotifyConfig spotify)
        {
            InitializeComponent();
            _store = store ?? throw new ArgumentNullException(nameof(store));
            _spotify = spotify ?? throw new ArgumentNullException(nameof(spotify));

            LoadNovaSettings();
            BuildProviderSections();
            LoadSpotifySettings();
            LoadAppearanceSettings();
            LoadAnimationSettings();
            LoadAudioSettings();
            LoadStartupSettings();
            LoadWidgetSettings();
            LoadAdvancedSettings();

            SaveButton.Click += (s, e) => Save();
            CancelButton.Click += (s, e) => { DialogResult = false; Close(); };
            PreviewKeyDown += (s, e) =>
            {
                if (e.Key == Key.Escape) { DialogResult = false; Close(); }
            };

            AnimationIntensitySlider.ValueChanged += (s, e) => AnimationIntensityValue.Text = $"{(e.NewValue * 100):F0}%";
            GlowIntensitySlider.ValueChanged += (s, e) => GlowIntensityValue.Text = $"{(e.NewValue * 100):F0}%";
            GridBrightnessSlider.ValueChanged += (s, e) => GridBrightnessValue.Text = $"{(e.NewValue * 100):F0}%";
            CoreBrightnessSlider.ValueChanged += (s, e) => CoreBrightnessValue.Text = $"{(e.NewValue * 100):F0}%";

            OpenDataFolderButton.Click += (s, e) => OpenDataFolder();
        }

        public SettingsWindow()
            : this(
                new Nova.Data.ApiKeysStore(System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Nova", "Data")),
                Nova.Spotify.SpotifyConfig.LoadOrCreate(System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Nova", "Data")))
        {
        }

        private void LoadNovaSettings()
        {
            var path = System.IO.Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "Nova", "Data", "nova_settings.json");

            try
            {
                if (File.Exists(path))
                {
                    var json = File.ReadAllText(path);
                    _novaSettings = System.Text.Json.JsonSerializer.Deserialize<NovaSettings>(json) ?? new NovaSettings();
                }
                else
                {
                    _novaSettings = new NovaSettings();
                }
            }
            catch
            {
                _novaSettings = new NovaSettings();
            }
        }

        private void SaveNovaSettings()
        {
            var path = System.IO.Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "Nova", "Data", "nova_settings.json");

            try
            {
                var dir = System.IO.Path.GetDirectoryName(path);
                if (!Directory.Exists(dir)) Directory.CreateDirectory(dir);

                var json = System.Text.Json.JsonSerializer.Serialize(_novaSettings, new System.Text.Json.JsonSerializerOptions { WriteIndented = true });
                File.WriteAllText(path, json);
            }
            catch (Exception ex)
            {
                ErrorHandler.Handle(ex, "Saving Nova settings");
            }
        }

        private void LoadAppearanceSettings()
        {
            AnimationIntensitySlider.Value = _novaSettings.AnimationIntensity;
            GlowIntensitySlider.Value = _novaSettings.GlowIntensity;
            GridBrightnessSlider.Value = _novaSettings.GridBrightness;
            CoreBrightnessSlider.Value = _novaSettings.CoreBrightness;
        }

        private void LoadAnimationSettings()
        {
            ReducedMotionCheckBox.IsChecked = _novaSettings.ReducedMotion;
            ParticleEffectsCheckBox.IsChecked = _novaSettings.ParticleEffects;
            GridAnimationCheckBox.IsChecked = _novaSettings.GridAnimation;
        }

        private void LoadAudioSettings()
        {
            VoiceEnabledCheckBox.IsChecked = _novaSettings.VoiceEnabled;
            VoiceOutputCheckBox.IsChecked = _novaSettings.VoiceOutput;
            WakeWordCheckBox.IsChecked = _novaSettings.WakeWord;
        }

        private void LoadStartupSettings()
        {
            try { AutoLaunchCheckBox.IsChecked = AutoLaunchService.IsEnabled; }
            catch (Exception ex) { Logger.LogWarning($"Settings: failed to read auto-launch state — {ex.Message}"); }
            StartMinimizedCheckBox.IsChecked = _novaSettings.StartMinimized;
            ShowStartupAnimationCheckBox.IsChecked = _novaSettings.ShowStartupAnimation;
        }

        private void LoadWidgetSettings()
        {
            WidgetSnappingCheckBox.IsChecked = _novaSettings.WidgetSnapping;
            WidgetAnimationsCheckBox.IsChecked = _novaSettings.WidgetAnimations;
        }

        private void LoadAdvancedSettings()
        {
            DebugModeCheckBox.IsChecked = _novaSettings.DebugMode;
            TelemetryCheckBox.IsChecked = _novaSettings.Telemetry;
        }

        private void SaveAppearanceSettings()
        {
            _novaSettings.AnimationIntensity = AnimationIntensitySlider.Value;
            _novaSettings.GlowIntensity = GlowIntensitySlider.Value;
            _novaSettings.GridBrightness = GridBrightnessSlider.Value;
            _novaSettings.CoreBrightness = CoreBrightnessSlider.Value;
        }

        private void SaveAnimationSettings()
        {
            _novaSettings.ReducedMotion = ReducedMotionCheckBox.IsChecked == true;
            _novaSettings.ParticleEffects = ParticleEffectsCheckBox.IsChecked == true;
            _novaSettings.GridAnimation = GridAnimationCheckBox.IsChecked == true;
        }

        private void SaveAudioSettings()
        {
            _novaSettings.VoiceEnabled = VoiceEnabledCheckBox.IsChecked == true;
            _novaSettings.VoiceOutput = VoiceOutputCheckBox.IsChecked == true;
            _novaSettings.WakeWord = WakeWordCheckBox.IsChecked == true;
        }

        private void SaveStartupSettings()
        {
            _novaSettings.StartMinimized = StartMinimizedCheckBox.IsChecked == true;
            _novaSettings.ShowStartupAnimation = ShowStartupAnimationCheckBox.IsChecked == true;

            try
            {
                if (AutoLaunchCheckBox.IsChecked == true)
                    AutoLaunchService.Enable();
                else
                    AutoLaunchService.Disable();
            }
            catch (Exception ex)
            {
                Logger.LogWarning($"Settings: failed to set auto-launch — {ex.Message}");
            }
        }

        private void SaveWidgetSettings()
        {
            _novaSettings.WidgetSnapping = WidgetSnappingCheckBox.IsChecked == true;
            _novaSettings.WidgetAnimations = WidgetAnimationsCheckBox.IsChecked == true;
        }

        private void SaveAdvancedSettings()
        {
            _novaSettings.DebugMode = DebugModeCheckBox.IsChecked == true;
            _novaSettings.Telemetry = TelemetryCheckBox.IsChecked == true;
        }

        private void BuildProviderSections()
        {
            var snapshot = _store.Snapshot();
            foreach (ProviderKind kind in Enum.GetValues(typeof(ProviderKind)))
            {
                var section = new ProviderSection(kind, _helpText[kind]);
                section.LoadEntries(snapshot.For(kind));
                _sections[kind] = section;
                ProvidersStack.Children.Add(section.Root);
            }
        }

        private void LoadSpotifySettings()
        {
            try { SpotifyClientIdBox.Text = _spotify.ClientId ?? string.Empty; }
            catch (Exception ex) { Logger.LogWarning($"Settings: failed to load Spotify Client ID — {ex.Message}"); }
        }

        private void Save()
        {
            try
            {
                // Save API keys
                var newConfig = new ApiKeysConfig();
                foreach (var kv in _sections)
                {
                    newConfig.Providers[kv.Key] = kv.Value.GetEntries().ToList();
                }
                _store.Save(newConfig);

                // Save Spotify
                _spotify.ClientId = SpotifyClientIdBox.Text?.Trim() ?? string.Empty;
                _spotify.Save();

                // Save Nova settings
                SaveAppearanceSettings();
                SaveAnimationSettings();
                SaveAudioSettings();
                SaveStartupSettings();
                SaveWidgetSettings();
                SaveAdvancedSettings();
                SaveNovaSettings();

                // Apply appearance changes to running UI
                ApplyAppearanceChanges();

                StatusLine.Text = "Settings saved successfully.";
                StatusLine.Foreground = (SolidColorBrush)FindResource("Success");
                DialogResult = true;
            }
            catch (Exception ex)
            {
                ErrorHandler.Handle(ex, "Saving settings");
                StatusLine.Text = $"Save failed: {ex.Message}";
                StatusLine.Foreground = (SolidColorBrush)FindResource("Danger");
            }
        }

        private void ApplyAppearanceChanges()
        {
            // Apply changes to running UI
            try
            {
                // Update DotGridBackground
                var mainWindow = Application.Current.MainWindow as MainWindow;
                if (mainWindow != null)
                {
                    var dotGrid = FindVisualChild<Nova.CommandCenter.DotGridBackground>(mainWindow);
                    if (dotGrid != null)
                    {
                        // Brightness changes would require DotGridBackground to support dynamic updates
                    }

                    // Update NovaCore brightness
                    var novaCore = FindVisualChild<Nova.UI.Visual.NovaCore>(mainWindow);
                    if (novaCore != null)
                    {
                        novaCore.SetBrightness(_novaSettings.CoreBrightness);
                    }
                }
            }
            catch (Exception ex)
            {
                Logger.LogWarning($"Settings: failed to apply appearance changes — {ex.Message}");
            }
        }

        private static T FindVisualChild<T>(DependencyObject parent) where T : DependencyObject
        {
            for (int i = 0; i < VisualTreeHelper.GetChildrenCount(parent); i++)
            {
                var child = VisualTreeHelper.GetChild(parent, i);
                if (child is T typed) return typed;
                var result = FindVisualChild<T>(child);
                if (result != null) return result;
            }
            return null;
        }

        private void OpenDataFolder()
        {
            var path = System.IO.Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "Nova", "Data");
            try
            {
                if (Directory.Exists(path))
                    Process.Start(new System.Diagnostics.ProcessStartInfo(path) { UseShellExecute = true });
            }
            catch (Exception ex)
            {
                ErrorHandler.Handle(ex, "Opening data folder");
            }
        }

        private void OpenDataFolderButton_Click(object sender, RoutedEventArgs e)
        {
            OpenDataFolder();
        }

        private void SaveButton_Click(object sender, RoutedEventArgs e)
        {
            Save();
        }

        private void CancelButton_Click(object sender, RoutedEventArgs e)
        {
            DialogResult = false;
            Close();
        }
    }

    public class NovaSettings
    {
        // Appearance
        public double AnimationIntensity { get; set; } = 0.8;
        public double GlowIntensity { get; set; } = 0.7;
        public double GridBrightness { get; set; } = 0.3;
        public double CoreBrightness { get; set; } = 1.0;

        // Animation & Performance
        public bool ReducedMotion { get; set; } = false;
        public bool ParticleEffects { get; set; } = true;
        public bool GridAnimation { get; set; } = false;

        // Audio / Voice
        public bool VoiceEnabled { get; set; } = false;
        public bool VoiceOutput { get; set; } = true;
        public bool WakeWord { get; set; } = false;

        // Startup
        public bool StartMinimized { get; set; } = false;
        public bool ShowStartupAnimation { get; set; } = true;

        // Widgets
        public bool WidgetSnapping { get; set; } = true;
        public bool WidgetAnimations { get; set; } = true;

        // Advanced
        public bool DebugMode { get; set; } = false;
        public bool Telemetry { get; set; } = false;
    }
}