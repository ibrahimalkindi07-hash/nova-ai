using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;

namespace Nova.Core
{
    public enum AutomationBackend
    {
        Native,
        UIAutomation,
        PythonPyAutoGUI,
        Coordinates
    }

    public sealed class GuiElement
    {
        public string Name { get; set; } = string.Empty;
        public string AutomationId { get; set; } = string.Empty;
        public string ClassName { get; set; } = string.Empty;
        public System.Drawing.Rectangle Bounds { get; set; }
        public bool IsEnabled { get; set; }
        public bool IsVisible { get; set; }
        public GuiElement? Parent { get; set; }
        public List<GuiElement> Children { get; set; } = new();
    }

    public sealed class ScreenRegion
    {
        public int X { get; set; }
        public int Y { get; set; }
        public int Width { get; set; }
        public int Height { get; set; }
    }

    public interface IGuiAutomation
    {
        AutomationBackend Backend { get; }
        bool IsAvailable { get; }

        Task<GuiElement?> FindElementAsync(string name, string? automationId = null, string? className = null, CancellationToken ct = default);
        Task<GuiElement?> FindElementByCoordinatesAsync(int x, int y, CancellationToken ct = default);
        Task<IReadOnlyList<GuiElement>> FindElementsAsync(string name, CancellationToken ct = default);
        Task<bool> ClickAsync(string name, CancellationToken ct = default, string? automationId = null);
        Task<bool> ClickAtAsync(int x, int y, CancellationToken ct = default);
        Task<bool> DoubleClickAsync(string name, CancellationToken ct = default);
        Task<bool> RightClickAsync(string name, CancellationToken ct = default);
        Task<bool> TypeTextAsync(string text, CancellationToken ct = default);
        Task<bool> SendKeysAsync(string keys, CancellationToken ct = default);
        Task<bool> PressKeyAsync(string key, CancellationToken ct = default);
        Task<bool> DragAsync(int fromX, int fromY, int toX, int toY, CancellationToken ct = default);
        Task<byte[]> CaptureScreenAsync(ScreenRegion? region = null, CancellationToken ct = default);
        Task<byte[]> CaptureElementAsync(string name, CancellationToken ct = default);
        Task<bool> WaitForElementAsync(string name, TimeSpan timeout, CancellationToken ct = default);
        Task<bool> ScrollAsync(int x, int y, int delta, CancellationToken ct = default);
        Task<GuiElement?> GetFocusedElementAsync(CancellationToken ct = default);
        Task<IReadOnlyList<GuiElement>> GetAllElementsAsync(CancellationToken ct = default);
    }

    public interface IGuiAutomationFactory
    {
        IGuiAutomation Create(AutomationBackend preferredBackend);
        IReadOnlyList<AutomationBackend> GetAvailableBackends();
    }
}