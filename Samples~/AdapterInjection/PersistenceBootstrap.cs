using System;
using System.IO;
using Mwm.Persistence.Files;
using Mwm.Persistence.Json;
using Mwm.Persistence.PlayerPrefs;
using UnityEngine;

namespace Mwm.Persistence.Samples
{
    public sealed class PersistenceBootstrap : MonoBehaviour
    {
        private enum SaveBackend
        {
            PlayerPrefs,
            Files
        }

        private const string SaveNamespace = "mwm-persistence-sample-v1";

        [SerializeField] private SaveBackend backend = SaveBackend.PlayerPrefs;

        public LevelProgressRepository Progress { get; private set; }

        private void Awake()
        {
            ISaveDocumentStorage storage = backend switch
            {
                SaveBackend.PlayerPrefs => new PlayerPrefsSaveDocumentStorage(SaveNamespace),
                SaveBackend.Files => new FileSaveDocumentStorage(
                    Path.Combine(Application.persistentDataPath, SaveNamespace)),
                _ => throw new ArgumentOutOfRangeException(nameof(backend))
            };

            ISaveStore saves = new JsonSaveStore(storage);
            Progress = new LevelProgressRepository(saves);
        }
    }
}
