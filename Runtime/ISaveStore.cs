using System.Threading;
using System.Threading.Tasks;

namespace Mwm.Persistence
{
    /// <summary>Stores typed game data by logical address.</summary>
    public interface ISaveStore
    {
        Task SaveAsync<T>(SaveAddress address, T value, CancellationToken cancellationToken = default);

        /// <summary>Distinguishes missing entries from entries containing a default or null value.</summary>
        Task<SaveReadResult<T>> LoadAsync<T>(SaveAddress address, CancellationToken cancellationToken = default);

        /// <summary>Removes one entry and returns whether it existed.</summary>
        Task<bool> DeleteAsync(SaveAddress address, CancellationToken cancellationToken = default);
    }
}
