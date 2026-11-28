using System.Threading;
using System.Threading.Tasks;

namespace Mwm.Persistence.Encryption
{
    /// <summary>Authenticates ciphertext and binds it to its save collection.</summary>
    public interface ISaveDocumentCipher
    {
        Task<string> EncryptAsync(string collection, string document, CancellationToken cancellationToken);
        Task<string> DecryptAsync(string collection, string document, CancellationToken cancellationToken);
    }
}
