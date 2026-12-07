namespace Nova.UI.Widgets
{
    /// <summary>
    /// Which screen corner a widget auto-repositions to on window
    /// resize. Cleared to None the moment the user drags the widget
    /// themselves, so a manually placed widget stays where they put it.
    /// </summary>
    public enum WidgetCorner
    {
        None,
        TopLeft,
        TopRight,
        BottomLeft,
        BottomRight
    }
}
