using System;
using System.Runtime.InteropServices;

namespace Nova.Core.ScreenAwareness
{
    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Auto)]
    public struct Rect
    {
        public int Left;
        public int Top;
        public int Right;
        public int Bottom;
    }
}