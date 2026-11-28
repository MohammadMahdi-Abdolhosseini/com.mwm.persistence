using System.IO;
using Mwm.Persistence.Encryption;
using Mwm.Persistence.Files;
using Mwm.Persistence.Json;
using Mwm.Persistence.PlayerPrefs;

namespace Mwm.Persistence.Samples
{
    public static class SaveStoreConfiguration
    {
        private const string PlaintextSuffix = "plaintext";
        private const string EncryptedSuffix = "encrypted";

        public static ISaveStore Files(string root, ISaveDocumentCipher cipher = null)
        {
            string mode = cipher == null ? PlaintextSuffix : EncryptedSuffix;
            return Create(new FileSaveDocumentStorage(Path.Combine(root, mode)), cipher);
        }

        public static ISaveStore PlayerPrefs(string saveNamespace, ISaveDocumentCipher cipher = null)
        {
            string mode = cipher == null ? PlaintextSuffix : EncryptedSuffix;
            return Create(new PlayerPrefsSaveDocumentStorage(saveNamespace + "-" + mode), cipher);
        }

        private static ISaveStore Create(ISaveDocumentStorage storage, ISaveDocumentCipher cipher) =>
            new JsonSaveStore(cipher == null ? storage : new EncryptedSaveDocumentStorage(storage, cipher));
    }
}
