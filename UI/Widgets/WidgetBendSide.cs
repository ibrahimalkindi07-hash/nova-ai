namespace Nova.UI.Widgets
{
    /// <summary>
    /// Which edge of a WidgetFrame is currently bulging toward the orb,
    /// if any. Recomputed every frame from the widget's position
    /// relative to the orb — see WidgetFrame's orb-proximity handling.
    /// </summary>
    public enum WidgetBendSide
    {
        None,
        Top,
        Right,
        Bottom,
        Left
    }
}
