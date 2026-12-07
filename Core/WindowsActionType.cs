namespace Nova.Core
{
    /// <summary>
    /// The kinds of Windows-control actions Nova can perform. Adding a
    /// new capability later means adding one value here plus one
    /// IWindowsCommandHandler implementation — nothing else changes.
    /// </summary>
    public enum WindowsActionType
    {
        OpenApp,
        CloseApp,
        OpenFileOrFolder,
        SearchFiles,
        CreateFolder,
        RenameItem,
        CopyFile,
        OpenSettings
    }
}
