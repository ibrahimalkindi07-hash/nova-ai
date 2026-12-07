using System.Threading.Tasks;

namespace Nova.Core
{
    /// <summary>
    /// Plays Nova's controlled visual shutdown sequence (particles
    /// contract and fade toward the dark background) and completes once
    /// it's finished, so ISessionController.ShutdownAsync can let it
    /// play out before the window actually closes. Optional by design —
    /// if none is supplied, shutdown proceeds immediately without a
    /// sequence rather than failing.
    /// </summary>
    public interface IShutdownVisual
    {
        Task PlayShutdownSequenceAsync();
    }
}
