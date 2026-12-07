namespace Nova.Core
{
    /// <summary>
    /// The result of a Windows-control action. Text is always populated
    /// — even on failure — with something safe to speak or display, so
    /// the caller never has to special-case a failed result.
    /// </summary>
    public class WindowsActionResult
    {
        public bool Success { get; init; }
        public string Message { get; init; } = string.Empty;

        public static WindowsActionResult Ok(string message) => new WindowsActionResult { Success = true, Message = message };

        public static WindowsActionResult Failed(string message) => new WindowsActionResult { Success = false, Message = message };
    }
}
