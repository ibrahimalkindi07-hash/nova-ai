namespace Nova.Configuration
{
    /// <summary>
    /// Placeholder settings for a future phone/companion-device
    /// integration (Phase 13). Disabled by default, and each capability
    /// has its own permission flag defaulting to false — nothing reads
    /// or requests phone data until a real provider exists, the user
    /// has connected a device, and each specific permission has been
    /// explicitly granted.
    /// </summary>
    public class PhoneConfig
    {
        public bool Enabled { get; set; } = false;
        public bool NotificationsPermitted { get; set; } = false;
        public bool FilesPermitted { get; set; } = false;
        public bool CalendarPermitted { get; set; } = false;
    }
}
