using System;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace Mwm.Persistence.Json
{
    /// <summary>Manages typed entries in a JSON object per save collection.</summary>
    public sealed class JsonSaveStore : ISaveStore
    {
        private readonly ISaveDocumentStorage storage;
        private readonly SemaphoreSlim operations = new SemaphoreSlim(1, 1);

        public JsonSaveStore(ISaveDocumentStorage storage)
        {
            this.storage = storage ?? throw new ArgumentNullException(nameof(storage));
        }

        public async Task SaveAsync<T>(SaveAddress address, T value, CancellationToken cancellationToken = default)
        {
            ValidateAddress(address);
            cancellationToken.ThrowIfCancellationRequested();
            JToken entry = value is null
                ? JValue.CreateNull()
                : JToken.FromObject(value, JsonSerializer.Create());

            await operations.WaitAsync(cancellationToken);
            try
            {
                var document = await ReadDocumentAsync(address.Collection, cancellationToken) ?? new JObject();
                document[address.Key] = entry;
                await storage.WriteAsync(address.Collection, document.ToString(Formatting.None), cancellationToken);
            }
            finally
            {
                operations.Release();
            }
        }

        public async Task<SaveReadResult<T>> LoadAsync<T>(
            SaveAddress address, CancellationToken cancellationToken = default)
        {
            ValidateAddress(address);
            JObject document;

            await operations.WaitAsync(cancellationToken);
            try
            {
                document = await ReadDocumentAsync(address.Collection, cancellationToken);
            }
            finally
            {
                operations.Release();
            }

            return document != null && document.TryGetValue(address.Key, StringComparison.Ordinal, out JToken entry)
                ? new SaveReadResult<T>(entry.ToObject<T>(JsonSerializer.Create()))
                : default;
        }

        public async Task<bool> DeleteAsync(SaveAddress address, CancellationToken cancellationToken = default)
        {
            ValidateAddress(address);
            await operations.WaitAsync(cancellationToken);
            try
            {
                var document = await ReadDocumentAsync(address.Collection, cancellationToken);
                if (document == null || !document.Remove(address.Key))
                    return false;

                if (document.Count == 0)
                    await storage.DeleteAsync(address.Collection, cancellationToken);
                else
                    await storage.WriteAsync(address.Collection, document.ToString(Formatting.None), cancellationToken);

                return true;
            }
            finally
            {
                operations.Release();
            }
        }

        private async Task<JObject> ReadDocumentAsync(string collection, CancellationToken cancellationToken)
        {
            string content = await storage.ReadAsync(collection, cancellationToken);
            if (content == null)
                return null;

            using var reader = new JsonTextReader(new StringReader(content)) { DateParseHandling = DateParseHandling.None };
            JObject document = JObject.Load(reader);
            if (reader.TokenType != JsonToken.EndObject || reader.Depth != 0 || reader.Read())
                throw new JsonReaderException("Expected one complete JSON object in the save document.");

            return document;
        }

        private static void ValidateAddress(SaveAddress address)
        {
            if (address.Collection == null)
                throw new ArgumentException("Use a constructed save address.", nameof(address));
        }
    }
}
