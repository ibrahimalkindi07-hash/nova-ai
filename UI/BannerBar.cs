using System;
using System.IO;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Microsoft.Win32;
using Nova.Utilities;

namespace Nova.UI
{
    /// <summary>
    /// Where the banner's chosen file path is remembered between launches.
    /// Nothing here ever picks or clears an image on its own — the file is
    /// only ever set by <see cref="BannerBar"/> in response to a click.
    /// </summary>
    internal static class BannerStore
    {
        private static readonly string FilePath = Path.Combine("Data", "banner_settings.json");

        public static string? Load()
        {
            try
            {
                if (!File.Exists(FilePath)) return null;
                var json = File.ReadAllText(FilePath);
                var doc = JsonSerializer.Deserialize<BannerData>(json);
                var path = doc?.ImagePath;
                return !string.IsNullOrWhiteSpace(path) && File.Exists(path) ? path : null;
            }
            catch (Exception ex)
            {
                ErrorHandler.Handle(ex, "Banner: loading settings");
                return null;
            }
        }

        public static void Save(string? imagePath)
        {
            try
            {
                var dir = Path.GetDirectoryName(FilePath);
                if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir)) Directory.CreateDirectory(dir);
                File.WriteAllText(FilePath, JsonSerializer.Serialize(new BannerData { ImagePath = imagePath }));
            }
            catch (Exception ex)
            {
                ErrorHandler.Handle(ex, "Banner: saving settings");
            }
        }

        private sealed class BannerData
        {
            public string? ImagePath { get; set; }
        }
    }

    /// <summary>
    /// The thin banner strip at the top of the shell. Three states, and
    /// only the user's own clicks move it between them:
    /// <list type="bullet">
    /// <item><b>Empty</b> — shows only an "Upload Banner" pill.</item>
    /// <item><b>Set</b> — shows the chosen image, cropped to fill the strip.
    ///   Hovering reveals a small "Remove" pill in the corner.</item>
    /// </list>
    /// Nova never generates, replaces, or clears this on its own — the
    /// only calls that change <see cref="BannerStore"/> are inside this
    /// class's own click handlers.
    /// </summary>
    public sealed class BannerBar : Border
    {
        private readonly Image _image;
        private readonly Button _uploadButton;
        private readonly Button _removeButton;
        private readonly Grid _root;

        public BannerBar()
        {
            Height = 96;
            CornerRadius = new CornerRadius(10);
            Background = MaroonTheme.SurfaceAltBrush;
            BorderBrush = MaroonTheme.HairlineBrush;
            BorderThickness = new Thickness(1);
            ClipToBounds = true;

            _root = new Grid();
            Child = _root;

            _image = new Image
            {
                Stretch = Stretch.UniformToFill,
                Visibility = Visibility.Collapsed
            };
            _root.Children.Add(_image);

            _uploadButton = BuildPill("⤴  Upload Banner");
            _uploadButton.HorizontalAlignment = HorizontalAlignment.Center;
            _uploadButton.VerticalAlignment = VerticalAlignment.Center;
            _uploadButton.Click += (_, _) => PickImage();
            _root.Children.Add(_uploadButton);

            _removeButton = BuildPill("✕  Remove");
            _removeButton.HorizontalAlignment = HorizontalAlignment.Right;
            _removeButton.VerticalAlignment = VerticalAlignment.Top;
            _removeButton.Margin = new Thickness(0, 10, 14, 0);
            _removeButton.Visibility = Visibility.Collapsed;
            _removeButton.Click += (_, _) => Remove();
            _root.Children.Add(_removeButton);

            var corners = new HudCorners { ArmLength = 12, IsHitTestVisible = false };
            _root.Children.Add(corners);

            MouseEnter += (_, _) => { if (HasImage) _removeButton.Visibility = Visibility.Visible; };
            MouseLeave += (_, _) => _removeButton.Visibility = Visibility.Collapsed;

            var saved = BannerStore.Load();
            if (saved != null) LoadImageFrom(saved, persist: false);
        }

        public bool HasImage => _image.Visibility == Visibility.Visible;

        private static Button BuildPill(string text)
        {
            var button = new Button
            {
                Content = text,
                Padding = new Thickness(14, 7, 14, 7),
                Background = MaroonTheme.SurfaceRaisedBrush,
                Foreground = MaroonTheme.TextBrush,
                BorderBrush = MaroonTheme.HairlineBrightBrush,
                BorderThickness = new Thickness(1),
                FontFamily = MaroonTheme.Ui,
                FontSize = MaroonTheme.SizeLabel,
                Cursor = Cursors.Hand
            };
            var template = new ControlTemplate(typeof(Button));
            var factory = new FrameworkElementFactory(typeof(Border));
            var templatedParent = new System.Windows.Data.RelativeSource(System.Windows.Data.RelativeSourceMode.TemplatedParent);
            factory.SetBinding(Border.BackgroundProperty, new System.Windows.Data.Binding(nameof(Button.Background)) { RelativeSource = templatedParent });
            factory.SetBinding(Border.BorderBrushProperty, new System.Windows.Data.Binding(nameof(Button.BorderBrush)) { RelativeSource = templatedParent });
            factory.SetBinding(Border.BorderThicknessProperty, new System.Windows.Data.Binding(nameof(Button.BorderThickness)) { RelativeSource = templatedParent });
            factory.SetValue(Border.CornerRadiusProperty, MaroonTheme.RadiusPill);
            var presenter = new FrameworkElementFactory(typeof(ContentPresenter));
            presenter.SetValue(ContentPresenter.HorizontalAlignmentProperty, HorizontalAlignment.Center);
            presenter.SetValue(ContentPresenter.VerticalAlignmentProperty, VerticalAlignment.Center);
            presenter.SetValue(ContentPresenter.MarginProperty, new Thickness(2));
            factory.AppendChild(presenter);
            template.VisualTree = factory;
            button.Template = template;
            return button;
        }

        /// <summary>Opens Windows' own file picker. Only ever called from the Upload click handler.</summary>
        private void PickImage()
        {
            var dialog = new OpenFileDialog
            {
                Title = "Choose a banner image",
                Filter = "Image files (*.png;*.jpg;*.jpeg;*.bmp;*.gif;*.webp)|*.png;*.jpg;*.jpeg;*.bmp;*.gif;*.webp|All files (*.*)|*.*",
                CheckFileExists = true
            };

            if (dialog.ShowDialog() == true)
            {
                LoadImageFrom(dialog.FileName, persist: true);
            }
        }

        private void LoadImageFrom(string path, bool persist)
        {
            try
            {
                var bitmap = new BitmapImage();
                bitmap.BeginInit();
                bitmap.CacheOption = BitmapCacheOption.OnLoad;
                bitmap.UriSource = new Uri(path, UriKind.Absolute);
                bitmap.EndInit();
                bitmap.Freeze();

                _image.Source = bitmap;
                _image.Visibility = Visibility.Visible;
                _uploadButton.Visibility = Visibility.Collapsed;

                if (persist) BannerStore.Save(path);
                Logger.LogInfo($"Banner: set to '{path}'.");
            }
            catch (Exception ex)
            {
                ErrorHandler.Handle(ex, "Banner: loading image");
            }
        }

        /// <summary>Only ever called from the Remove click handler — never automatic.</summary>
        private void Remove()
        {
            _image.Source = null;
            _image.Visibility = Visibility.Collapsed;
            _uploadButton.Visibility = Visibility.Visible;
            _removeButton.Visibility = Visibility.Collapsed;
            BannerStore.Save(null);
            Logger.LogInfo("Banner: removed by user.");
        }
    }
}
