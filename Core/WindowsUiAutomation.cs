using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using Nova.Utilities;

namespace Nova.Core
{
    public sealed class WindowsUiAutomation : IGuiAutomation, IDisposable
    {
        public AutomationBackend Backend => AutomationBackend.UIAutomation;
        public bool IsAvailable => true;

        private readonly object _lock = new object();
        private IntPtr _lastWindowHandle = IntPtr.Zero;

        public async Task<GuiElement?> FindElementAsync(string name, string? automationId = null, string? className = null, CancellationToken ct = default)
        {
            return await Task.Run(() => FindElementInternal(name, automationId, className), ct);
        }

        public async Task<GuiElement?> FindElementByCoordinatesAsync(int x, int y, CancellationToken ct = default)
        {
            return await Task.Run(() =>
            {
                var hwnd = WindowFromPoint(x, y);
                if (hwnd == IntPtr.Zero) return null;
                return CreateGuiElementFromHwnd(hwnd);
            }, ct);
        }

        public async Task<IReadOnlyList<GuiElement>> FindElementsAsync(string name, CancellationToken ct = default)
        {
            return await Task.Run(() => FindElementsInternal(name), ct);
        }

        public async Task<bool> ClickAsync(string name, CancellationToken ct = default, string? automationId = null)
        {
            var element = await FindElementAsync(name, automationId, null, ct);
            if (element == null) return false;

            return await ClickAtAsync(element.Bounds.X + element.Bounds.Width / 2, element.Bounds.Y + element.Bounds.Height / 2, ct);
        }

        public async Task<bool> ClickAtAsync(int x, int y, CancellationToken ct = default)
        {
            return await Task.Run(() =>
            {
                try
                {
                    SetCursorPos(x, y);
                    Thread.Sleep(50);
                    mouse_event(MOUSEEVENTF_LEFTDOWN, 0, 0, 0, UIntPtr.Zero);
                    Thread.Sleep(50);
                    mouse_event(MOUSEEVENTF_LEFTUP, 0, 0, 0, UIntPtr.Zero);
                    return true;
                }
                catch (Exception ex)
                {
                    ErrorHandler.Handle(ex, "WindowsUiAutomation.ClickAtAsync");
                    return false;
                }
            }, ct);
        }

        public async Task<bool> DoubleClickAsync(string name, CancellationToken ct = default)
        {
            var element = await FindElementAsync(name, null, null, ct);
            if (element == null) return false;

            return await Task.Run(() =>
            {
                try
                {
                    var x = element.Bounds.X + element.Bounds.Width / 2;
                    var y = element.Bounds.Y + element.Bounds.Height / 2;
                    SetCursorPos(x, y);
                    Thread.Sleep(50);
                    mouse_event(MOUSEEVENTF_LEFTDOWN, 0, 0, 0, UIntPtr.Zero);
                    Thread.Sleep(50);
                    mouse_event(MOUSEEVENTF_LEFTUP, 0, 0, 0, UIntPtr.Zero);
                    Thread.Sleep(100);
                    mouse_event(MOUSEEVENTF_LEFTDOWN, 0, 0, 0, UIntPtr.Zero);
                    Thread.Sleep(50);
                    mouse_event(MOUSEEVENTF_LEFTUP, 0, 0, 0, UIntPtr.Zero);
                    return true;
                }
                catch (Exception ex)
                {
                    ErrorHandler.Handle(ex, "WindowsUiAutomation.DoubleClickAsync");
                    return false;
                }
            }, ct);
        }

        public async Task<bool> RightClickAsync(string name, CancellationToken ct = default)
        {
            var element = await FindElementAsync(name, null, null, ct);
            if (element == null) return false;

            return await Task.Run(() =>
            {
                try
                {
                    var x = element.Bounds.X + element.Bounds.Width / 2;
                    var y = element.Bounds.Y + element.Bounds.Height / 2;
                    SetCursorPos(x, y);
                    Thread.Sleep(50);
                    mouse_event(MOUSEEVENTF_RIGHTDOWN, 0, 0, 0, UIntPtr.Zero);
                    Thread.Sleep(50);
                    mouse_event(MOUSEEVENTF_RIGHTUP, 0, 0, 0, UIntPtr.Zero);
                    return true;
                }
                catch (Exception ex)
                {
                    ErrorHandler.Handle(ex, "WindowsUiAutomation.RightClickAsync");
                    return false;
                }
            }, ct);
        }

        public async Task<bool> TypeTextAsync(string text, CancellationToken ct = default)
        {
            return await Task.Run(() =>
            {
                try
                {
                    foreach (char c in text)
                    {
                        ct.ThrowIfCancellationRequested();
                        var vk = VkKeyScan(c);
                        if (vk == -1) continue;

                        var scanCode = MapVirtualKey((uint)(vk & 0xFF), 0);
                        var isShift = (vk & 0x100) != 0;

                        if (isShift)
                            keybd_event(VK_SHIFT, 0, 0, UIntPtr.Zero);

                        keybd_event((byte)(vk & 0xFF), (byte)scanCode, 0, UIntPtr.Zero);
                        Thread.Sleep(10);
                        keybd_event((byte)(vk & 0xFF), (byte)scanCode, KEYEVENTF_KEYUP, UIntPtr.Zero);
                        Thread.Sleep(10);

                        if (isShift)
                            keybd_event(VK_SHIFT, 0, KEYEVENTF_KEYUP, UIntPtr.Zero);

                        Thread.Sleep(20);
                    }
                    return true;
                }
                catch (Exception ex)
                {
                    ErrorHandler.Handle(ex, "WindowsUiAutomation.TypeTextAsync");
                    return false;
                }
            }, ct);
        }

        public async Task<bool> SendKeysAsync(string keys, CancellationToken ct = default)
        {
            return await Task.Run(() =>
            {
                try
                {
                    foreach (var key in ParseKeySequence(keys))
                    {
                        ct.ThrowIfCancellationRequested();
                        SendVirtualKey(key);
                        Thread.Sleep(50);
                    }
                    return true;
                }
                catch (Exception ex)
                {
                    ErrorHandler.Handle(ex, "WindowsUiAutomation.SendKeysAsync");
                    return false;
                }
            }, ct);
        }

        public async Task<bool> PressKeyAsync(string key, CancellationToken ct = default)
        {
            return await SendKeysAsync(key, ct);
        }

        public async Task<bool> DragAsync(int fromX, int fromY, int toX, int toY, CancellationToken ct = default)
        {
            return await Task.Run(() =>
            {
                try
                {
                    SetCursorPos(fromX, fromY);
                    Thread.Sleep(50);
                    mouse_event(MOUSEEVENTF_LEFTDOWN, 0, 0, 0, UIntPtr.Zero);
                    Thread.Sleep(100);

                    var steps = 10;
                    for (int i = 1; i <= steps; i++)
                    {
                        ct.ThrowIfCancellationRequested();
                        var x = fromX + (toX - fromX) * i / steps;
                        var y = fromY + (toY - fromY) * i / steps;
                        SetCursorPos(x, y);
                        Thread.Sleep(20);
                    }

                    mouse_event(MOUSEEVENTF_LEFTUP, 0, 0, 0, UIntPtr.Zero);
                    return true;
                }
                catch (Exception ex)
                {
                    ErrorHandler.Handle(ex, "WindowsUiAutomation.DragAsync");
                    return false;
                }
            }, ct);
        }

        public async Task<byte[]> CaptureScreenAsync(ScreenRegion? region = null, CancellationToken ct = default)
        {
            return await Task.Run(() =>
            {
                try
                {
                    int x = region?.X ?? 0;
                    int y = region?.Y ?? 0;
                    int width = region?.Width ?? GetSystemMetrics(SM_CXSCREEN);
                    int height = region?.Height ?? GetSystemMetrics(SM_CYSCREEN);

                    using var bitmap = new Bitmap(width, height, System.Drawing.Imaging.PixelFormat.Format32bppArgb);
                    using (var g = Graphics.FromImage(bitmap))
                    {
                        var hdcDest = g.GetHdc();
                        try
                        {
                            var hdcSrc = CreateDC("DISPLAY", null, null, IntPtr.Zero);
                            if (hdcSrc == IntPtr.Zero) return Array.Empty<byte>();

                            try
                            {
                                BitBlt(hdcDest, 0, 0, width, height, hdcSrc, x, y, SRCCOPY);
                            }
                            finally
                            {
                                DeleteDC(hdcSrc);
                            }
                        }
                        finally
                        {
                            g.ReleaseHdc(hdcDest);
                        }
                    }

                    using var ms = new System.IO.MemoryStream();
                    bitmap.Save(ms, System.Drawing.Imaging.ImageFormat.Png);
                    return ms.ToArray();
                }
                catch (Exception ex)
                {
                    ErrorHandler.Handle(ex, "WindowsUiAutomation.CaptureScreenAsync");
                    return Array.Empty<byte>();
                }
            }, ct);
        }

        public async Task<byte[]> CaptureElementAsync(string name, CancellationToken ct = default)
        {
            var element = await FindElementAsync(name, null, null, ct);
            if (element == null) return Array.Empty<byte>();

            var region = new ScreenRegion
            {
                X = element.Bounds.X,
                Y = element.Bounds.Y,
                Width = element.Bounds.Width,
                Height = element.Bounds.Height
            };

            return await CaptureScreenAsync(region, ct);
        }

        public async Task<bool> WaitForElementAsync(string name, TimeSpan timeout, CancellationToken ct = default)
        {
            var deadline = DateTime.UtcNow + timeout;
            while (DateTime.UtcNow < deadline)
            {
                ct.ThrowIfCancellationRequested();
                var element = await FindElementAsync(name, null, null, ct);
                if (element != null) return true;
                await Task.Delay(500, ct);
            }
            return false;
        }

        public async Task<bool> ScrollAsync(int x, int y, int delta, CancellationToken ct = default)
        {
            return await Task.Run(() =>
            {
                try
                {
                    SetCursorPos(x, y);
                    Thread.Sleep(50);
                    mouse_event(MOUSEEVENTF_WHEEL, 0, 0, (uint)delta, UIntPtr.Zero);
                    return true;
                }
                catch (Exception ex)
                {
                    ErrorHandler.Handle(ex, "WindowsUiAutomation.ScrollAsync");
                    return false;
                }
            }, ct);
        }

        public async Task<GuiElement?> GetFocusedElementAsync(CancellationToken ct = default)
        {
            return await Task.Run(() =>
            {
                var hwnd = GetForegroundWindow();
                if (hwnd == IntPtr.Zero) return null;
                return CreateGuiElementFromHwnd(hwnd);
            }, ct);
        }

        public async Task<IReadOnlyList<GuiElement>> GetAllElementsAsync(CancellationToken ct = default)
        {
            return await Task.Run(() =>
            {
                var elements = new List<GuiElement>();
                EnumWindows((hwnd, lParam) =>
                {
                    if (IsWindowVisible(hwnd))
                    {
                        var element = CreateGuiElementFromHwnd(hwnd);
                        if (element != null) elements.Add(element);
                    }
                    return true;
                }, IntPtr.Zero);
                return elements.AsReadOnly();
            }, ct);
        }

        private GuiElement? FindElementInternal(string name, string? automationId, string? className)
        {
            var elements = FindElementsInternal(name);
            return elements.FirstOrDefault();
        }

        private List<GuiElement> FindElementsInternal(string name)
        {
            var results = new List<GuiElement>();
            EnumWindows((hwnd, lParam) =>
            {
                if (!IsWindowVisible(hwnd)) return true;

                var length = GetWindowTextLength(hwnd);
                if (length > 0)
                {
                    var sb = new System.Text.StringBuilder(length + 1);
                    GetWindowText(hwnd, sb, sb.Capacity);
                    var windowTitle = sb.ToString();

                    if (windowTitle.Contains(name, StringComparison.OrdinalIgnoreCase))
                    {
                        var element = CreateGuiElementFromHwnd(hwnd);
                        if (element != null) results.Add(element);
                    }
                }
                return true;
            }, IntPtr.Zero);
            return results;
        }

        private GuiElement? CreateGuiElementFromHwnd(IntPtr hwnd)
        {
            try
            {
                if (!GetWindowRect(hwnd, out RECT rect)) return null;

                var length = GetWindowTextLength(hwnd);
                string title = string.Empty;
                if (length > 0)
                {
                    var sb = new System.Text.StringBuilder(length + 1);
                    GetWindowText(hwnd, sb, sb.Capacity);
                    title = sb.ToString();
                }

                var classNameSb = new System.Text.StringBuilder(256);
                GetClassName(hwnd, classNameSb, classNameSb.Capacity);

                return new GuiElement
                {
                    Name = title,
                    ClassName = classNameSb.ToString(),
                    Bounds = new Rectangle(rect.Left, rect.Top, rect.Right - rect.Left, rect.Bottom - rect.Top),
                    IsEnabled = IsWindowEnabled(hwnd),
                    IsVisible = IsWindowVisible(hwnd)
                };
            }
            catch
            {
                return null;
            }
        }

        private static List<VirtualKey> ParseKeySequence(string keys)
        {
            var result = new List<VirtualKey>();
            var parts = keys.Split(new[] { '+', ' ' }, StringSplitOptions.RemoveEmptyEntries);

            foreach (var part in parts)
            {
                if (Enum.TryParse<VirtualKey>(part, true, out var vk))
                {
                    result.Add(vk);
                }
                else
                {
                    foreach (char c in part)
                    {
                        var vkCode = VkKeyScan(c);
                        if (vkCode != -1)
                            result.Add((VirtualKey)(vkCode & 0xFF));
                    }
                }
            }
            return result;
        }

        private static void SendVirtualKey(VirtualKey key)
        {
            var scanCode = MapVirtualKey((uint)key, 0);
            keybd_event((byte)key, (byte)scanCode, 0, UIntPtr.Zero);
            Thread.Sleep(10);
            keybd_event((byte)key, (byte)scanCode, KEYEVENTF_KEYUP, UIntPtr.Zero);
        }

        public void Dispose() { }

        #region P/Invoke

        private const int SM_CXSCREEN = 0;
        private const int SM_CYSCREEN = 1;
        private const int SRCCOPY = 0x00CC0020;
        private const uint MOUSEEVENTF_LEFTDOWN = 0x0002;
        private const uint MOUSEEVENTF_LEFTUP = 0x0004;
        private const uint MOUSEEVENTF_RIGHTDOWN = 0x0008;
        private const uint MOUSEEVENTF_RIGHTUP = 0x0010;
        private const uint MOUSEEVENTF_WHEEL = 0x0800;
        private const int KEYEVENTF_KEYUP = 0x0002;
        private const byte VK_SHIFT = 0x10;

        [StructLayout(LayoutKind.Sequential)]
        private struct RECT { public int Left, Top, Right, Bottom; }

        [DllImport("user32.dll")]
        private static extern int GetSystemMetrics(int nIndex);

        [DllImport("user32.dll")]
        private static extern bool GetWindowRect(IntPtr hWnd, out RECT lpRect);

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        private static extern int GetWindowText(IntPtr hWnd, System.Text.StringBuilder lpString, int nMaxCount);

        [DllImport("user32.dll")]
        private static extern int GetWindowTextLength(IntPtr hWnd);

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        private static extern int GetClassName(IntPtr hWnd, System.Text.StringBuilder lpClassName, int nMaxCount);

        [DllImport("user32.dll")]
        private static extern bool IsWindowVisible(IntPtr hWnd);

        [DllImport("user32.dll")]
        private static extern bool IsWindowEnabled(IntPtr hWnd);

        [DllImport("user32.dll")]
        private static extern IntPtr WindowFromPoint(int x, int y);

        [DllImport("user32.dll")]
        private static extern bool EnumWindows(EnumWindowsProc lpEnumFunc, IntPtr lParam);

        [DllImport("user32.dll")]
        private static extern bool SetCursorPos(int X, int Y);

        [DllImport("user32.dll")]
        private static extern void mouse_event(uint dwFlags, uint dx, uint dy, uint dwData, UIntPtr dwExtraInfo);

        [DllImport("user32.dll")]
        private static extern void keybd_event(byte bVk, byte bScan, int dwFlags, UIntPtr dwExtraInfo);

        [DllImport("user32.dll")]
        private static extern short VkKeyScan(char ch);

        [DllImport("user32.dll")]
        private static extern uint MapVirtualKey(uint uCode, uint uMapType);

        [DllImport("gdi32.dll", CharSet = CharSet.Unicode)]
        private static extern IntPtr CreateDC(string lpszDriver, string? lpszDevice, string? lpszOutput, IntPtr lpInitData);

        [DllImport("gdi32.dll")]
        private static extern bool DeleteDC(IntPtr hdc);

        [DllImport("gdi32.dll")]
        private static extern bool BitBlt(IntPtr hdcDest, int xDest, int yDest, int width, int height, IntPtr hdcSrc, int xSrc, int ySrc, int rop);

        [DllImport("user32.dll")]
        private static extern IntPtr GetForegroundWindow();

        private delegate bool EnumWindowsProc(IntPtr hwnd, IntPtr lParam);

        private enum VirtualKey
        {
            RETURN = 0x0D, ESCAPE = 0x1B, SPACE = 0x20,
            LEFT = 0x25, UP = 0x26, RIGHT = 0x27, DOWN = 0x28,
            TAB = 0x09, SHIFT = 0x10, CONTROL = 0x11, MENU = 0x12,
            F1 = 0x70, F2 = 0x71, F3 = 0x72, F4 = 0x73,
            F5 = 0x74, F6 = 0x75, F7 = 0x76, F8 = 0x77,
            F9 = 0x78, F10 = 0x79, F11 = 0x7A, F12 = 0x7B
        }

        #endregion
    }

    public sealed class PyAutoGuiAutomation : IGuiAutomation
    {
        public AutomationBackend Backend => AutomationBackend.PythonPyAutoGUI;
        public bool IsAvailable => CheckPythonAvailable();

        private bool CheckPythonAvailable()
        {
            try
            {
                var psi = new ProcessStartInfo
                {
                    FileName = "python",
                    Arguments = "-c \"import pyautogui; print('OK')\"",
                    RedirectStandardOutput = true,
                    RedirectStandardError = true,
                    UseShellExecute = false,
                    CreateNoWindow = true
                };
                using var proc = Process.Start(psi);
                proc?.WaitForExit(5000);
                return proc?.ExitCode == 0;
            }
            catch
            {
                return false;
            }
        }

        public async Task<GuiElement?> FindElementAsync(string name, string? automationId = null, string? className = null, CancellationToken ct = default)
        {
            return await RunPyAutoGuiAsync($"find_element('{name}')", ct);
        }

        public async Task<GuiElement?> FindElementByCoordinatesAsync(int x, int y, CancellationToken ct = default)
        {
            return await RunPyAutoGuiAsync($"find_at({x}, {y})", ct);
        }

        public async Task<IReadOnlyList<GuiElement>> FindElementsAsync(string name, CancellationToken ct = default)
        {
            return Array.Empty<GuiElement>();
        }

        public async Task<bool> ClickAsync(string name, CancellationToken ct = default, string? automationId = null)
        {
            var result = await RunPyAutoGuiAsync($"click_element('{name}')", ct);
            return result != null;
        }

        public async Task<bool> ClickAtAsync(int x, int y, CancellationToken ct = default)
        {
            var result = await RunPyAutoGuiAsync($"click_at({x}, {y})", ct);
            return result != null;
        }

        public async Task<bool> DoubleClickAsync(string name, CancellationToken ct = default)
        {
            var result = await RunPyAutoGuiAsync($"double_click('{name}')", ct);
            return result != null;
        }

        public async Task<bool> RightClickAsync(string name, CancellationToken ct = default)
        {
            var result = await RunPyAutoGuiAsync($"right_click('{name}')", ct);
            return result != null;
        }

        public async Task<bool> TypeTextAsync(string text, CancellationToken ct = default)
        {
            var escaped = text.Replace("\\", "\\\\").Replace("\"", "\\\"").Replace("\n", "\\n");
            var result = await RunPyAutoGuiAsync($"type_text('{escaped}')", ct);
            return result != null;
        }

        public async Task<bool> SendKeysAsync(string keys, CancellationToken ct = default)
        {
            var result = await RunPyAutoGuiAsync($"send_keys('{keys}')", ct);
            return result != null;
        }

        public async Task<bool> PressKeyAsync(string key, CancellationToken ct = default)
        {
            var result = await RunPyAutoGuiAsync($"press_key('{key}')", ct);
            return result != null;
        }

        public async Task<bool> DragAsync(int fromX, int fromY, int toX, int toY, CancellationToken ct = default)
        {
            var result = await RunPyAutoGuiAsync($"drag({fromX}, {fromY}, {toX}, {toY})", ct);
            return result != null;
        }

        public async Task<byte[]> CaptureScreenAsync(ScreenRegion? region = null, CancellationToken ct = default)
        {
            var regionStr = region != null ? $"{region.X}, {region.Y}, {region.Width}, {region.Height}" : "None";
            var result = await RunPyAutoGuiAsync($"screenshot({regionStr})", ct);
            return Array.Empty<byte>();
        }

        public async Task<byte[]> CaptureElementAsync(string name, CancellationToken ct = default)
        {
            var result = await RunPyAutoGuiAsync($"screenshot_element('{name}')", ct);
            return Array.Empty<byte>();
        }

        public async Task<bool> WaitForElementAsync(string name, TimeSpan timeout, CancellationToken ct = default)
        {
            var result = await RunPyAutoGuiAsync($"wait_for('{name}', {timeout.TotalSeconds})", ct);
            return result != null;
        }

        public async Task<bool> ScrollAsync(int x, int y, int delta, CancellationToken ct = default)
        {
            var result = await RunPyAutoGuiAsync($"scroll({x}, {y}, {delta})", ct);
            return result != null;
        }

        public async Task<GuiElement?> GetFocusedElementAsync(CancellationToken ct = default)
        {
            return await RunPyAutoGuiAsync("get_focused()", ct);
        }

        public async Task<IReadOnlyList<GuiElement>> GetAllElementsAsync(CancellationToken ct = default)
        {
            return Array.Empty<GuiElement>();
        }

        private async Task<GuiElement?> RunPyAutoGuiAsync(string command, CancellationToken ct)
        {
            try
            {
                var script = $@"
import pyautogui
import json
import sys

try:
    result = {command}
    print(json.dumps(result))
except Exception as e:
    print(json.dumps({{""error"": str(e)}}))
";

                var psi = new ProcessStartInfo
                {
                    FileName = "python",
                    Arguments = $"-c \"{script.Replace("\"", "\\\"").Replace("\n", " ")}\"",
                    RedirectStandardOutput = true,
                    RedirectStandardError = true,
                    UseShellExecute = false,
                    CreateNoWindow = true
                };

                using var proc = Process.Start(psi);
                if (proc == null) return null;

                var output = await proc.StandardOutput.ReadToEndAsync(ct);
                await proc.WaitForExitAsync(ct);

                if (proc.ExitCode != 0) return null;

                // Parse JSON result if needed
                return null;
            }
            catch (Exception ex)
            {
                ErrorHandler.Handle(ex, "PyAutoGuiAutomation");
                return null;
            }
        }
    }

    public sealed class GuiAutomationFactory : IGuiAutomationFactory
    {
        private readonly WindowsUiAutomation _windowsAuto = new();
        private readonly PyAutoGuiAutomation _pyAuto = new();

        public IGuiAutomation Create(AutomationBackend preferredBackend)
        {
            switch (preferredBackend)
            {
                case AutomationBackend.UIAutomation:
                    return _windowsAuto.IsAvailable ? _windowsAuto : _pyAuto;
                case AutomationBackend.PythonPyAutoGUI:
                    return _pyAuto.IsAvailable ? _pyAuto : _windowsAuto;
                case AutomationBackend.Native:
                    return _windowsAuto;
                default:
                    return _windowsAuto.IsAvailable ? _windowsAuto : _pyAuto;
            }
        }

        public IReadOnlyList<AutomationBackend> GetAvailableBackends()
        {
            var backends = new List<AutomationBackend> { AutomationBackend.UIAutomation, AutomationBackend.Native };
            if (_pyAuto.IsAvailable) backends.Add(AutomationBackend.PythonPyAutoGUI);
            return backends;
        }
    }
}