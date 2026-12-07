using Nova.Core;

namespace Nova.UI.Visual
{
    /// <summary>Default IVoiceProfileController — tracks which voice is selected and tells the orb controller to bring it to the front.</summary>
    public class VoiceProfileController : IVoiceProfileController
    {
        private readonly ParticleVolumeController _orb;

        public VoiceProfileController(ParticleVolumeController orb, VoiceProfile initialProfile)
        {
            _orb = orb;
            CurrentProfile = initialProfile;
        }

        public VoiceProfile CurrentProfile { get; private set; }

        public string SelectVoice(VoiceProfile profile)
        {
            if (profile == CurrentProfile)
            {
                return $"Already using {Name(profile)}.";
            }

            CurrentProfile = profile;
            _orb.SetVoiceProfile(profile);
            return $"Switching to {Name(profile)}.";
        }

        private static string Name(VoiceProfile profile)
        {
            return profile switch
            {
                VoiceProfile.Green => "voice two",
                VoiceProfile.Gold => "voice three",
                _ => "voice one"
            };
        }
    }
}
