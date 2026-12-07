using System.Threading.Tasks;
using Nova.Core;

namespace Nova.UI.Visual
{
    /// <summary>
    /// Default IShutdownVisual — plays ParticleVolumeController's
    /// dissolve (the volume contracts and fades, never an "explosion"),
    /// then completes.
    /// </summary>
    public class ShutdownVisualController : IShutdownVisual
    {
        private readonly ParticleVolumeController _volume;

        public ShutdownVisualController(ParticleVolumeController volume)
        {
            _volume = volume;
        }

        public Task PlayShutdownSequenceAsync()
        {
            var tcs = new TaskCompletionSource();
            _volume.PlayDissolve(onComplete: () => tcs.TrySetResult());
            return tcs.Task;
        }
    }
}
