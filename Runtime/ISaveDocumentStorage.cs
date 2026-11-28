using System.Threading;
using System.Threading.Tasks;

namespace Mwm.Persistence
{
    /// <summary>Stores one serialized document per collection for a single save store.</summary>
    public interface ISaveDocumentStorage
    {
        /// <summary>Returns null when the collection has no document.</summary>
        Task<string> ReadAsync(string collection, CancellationToken cancellationToken);

        /// <summary>Publishes a complete replacement document.</summary>
        Task WriteAsync(string collection, string document, CancellationToken cancellationToken);

        /// <summary>Removes a document. A missing collection is already deleted.</summary>
        Task DeleteAsync(string collection, CancellationToken cancellationToken);
    }
}
