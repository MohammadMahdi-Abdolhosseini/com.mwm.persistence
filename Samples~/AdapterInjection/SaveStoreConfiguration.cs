using System.IO;
using Mwm.Persistence.Encryption;
using Mwm.Persistence.Files;
using Mwm.Persistence.Json;
using Mwm.Persistence.PlayerPrefs;

namespace Mwm.Persistence.Samples
{
    public static class SaveStoreConfiguration
    {
        public static ISaveStore Files(string root, ISaveDocumentCipher cipher = null)
        {
            string mode = cipher == null ? "plaintext" : "encrypted";
            return Create(new FileSaveDocumentStorage(Path.Combine(root, mode)), cipher);
        }

        public static ISaveStore PlayerPrefs(string saveNamespace, ISaveDocumentCipher cipher = null)
        {
            string mode = cipher == null ? "plaintext" : "encrypted";
            return Create(new PlayerPrefsSaveDocumentStorage(saveNamespace + "-" + mode), cipher);
        }

        private static ISaveStore Create(ISaveDocumentStorage storage, ISaveDocumentCipher cipher) =>
            new JsonSaveStore(cipher == null ? storage : new EncryptedSaveDocumentStorage(storage, cipher));
    }
}
