using System;
using System.Threading;
using System.Threading.Tasks;

namespace Mwm.Persistence.Encryption
{
    public sealed class EncryptedSaveDocumentStorage : ISaveDocumentStorage
    {
        private readonly ISaveDocumentStorage storage;
        private readonly ISaveDocumentCipher cipher;

        public EncryptedSaveDocumentStorage(ISaveDocumentStorage storage, ISaveDocumentCipher cipher)
        {
            this.storage = storage ?? throw new ArgumentNullException(nameof(storage));
            this.cipher = cipher ?? throw new ArgumentNullException(nameof(cipher));
        }

        public async Task<string> ReadAsync(string collection, CancellationToken cancellationToken)
        {
            string document = await storage.ReadAsync(collection, cancellationToken);
            return document == null ? null : await cipher.DecryptAsync(collection, document, cancellationToken);
        }

        public async Task WriteAsync(string collection, string document, CancellationToken cancellationToken)
        {
            string encrypted = await cipher.EncryptAsync(collection, document, cancellationToken);
            cancellationToken.ThrowIfCancellationRequested();
            await storage.WriteAsync(collection, encrypted, cancellationToken);
        }

        public Task DeleteAsync(string collection, CancellationToken cancellationToken) =>
            storage.DeleteAsync(collection, cancellationToken);
    }
}
