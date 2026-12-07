namespace Nova.Core
{
    /// <summary>
    /// The kinds of things Nova's memory can hold. Every stored
    /// MemoryEntry belongs to exactly one category, which is what keeps
    /// memory organized and searchable by type rather than being one
    /// flat, undifferentiated pile of text.
    /// </summary>
    public enum MemoryCategory
    {
        Name,
        Preference,
        Project,
        Routine,
        ImportantDate,
        ExamDate,
        Task,
        ConversationContext
    }
}
