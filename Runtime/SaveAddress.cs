using System;

namespace Mwm.Persistence
{
    /// <summary>Identifies an entry within a logical collection.</summary>
    public readonly struct SaveAddress
    {
        public string Collection { get; }
        public string Key { get; }

        public SaveAddress(string collection, string key)
        {
            if (string.IsNullOrWhiteSpace(collection))
                throw new ArgumentException("A save collection is required.", nameof(collection));

            if (string.IsNullOrEmpty(key))
                throw new ArgumentException("A save key is required.", nameof(key));

            Collection = collection;
            Key = key;
        }
    }
}
