---
name: mwm-persistence
description: Use when adding Unity file or PlayerPrefs saves, encrypted storage, or migrating a legacy ISavable workflow.
---

# MWM Persistence

## How to use

Choose an `ISaveDocumentStorage` adapter at bootstrap and wrap it with `JsonSaveStore`. Use `FileSaveDocumentStorage` for file-capable targets or `PlayerPrefsSaveDocumentStorage` on Unity's main thread. Gameplay assemblies reference `Mwm.Persistence` and accept the resulting `ISaveStore`. The bootstrap also references the JSON and concrete adapter assemblies. Import **Adapter Injection** for both configurations.

## Implementation

- Use a stable `SaveAddress` for each collection and key. On load check `Found` before applying the value so a missing entry and a stored default remain distinct.
- For optional encryption, wrap either storage adapter with `EncryptedSaveDocumentStorage` and supply the game's stable 32-byte key to `AesCbcHmacSaveDocumentCipher`. Keep plaintext debug saves in their own namespace.
- For migration, inventory the old directory or namespace, collection layout, keys, and payloads. Validate representative existing saves, then explicitly migrate or start fresh when switching backends.

## Best practices

Share one store instance per save directory or namespace so writes to sibling entries are serialized. Commit a reward and its deduplication marker together when they are one game operation. Surface malformed data or write failures so callers can recover. Verify target storage limits and preserve reflected save DTOs when needed for IL2CPP.

## Verify

Exercise new, existing, and malformed saves, concurrent writes to sibling entries, and a forced restart after saving on each target adapter.

For exact dependencies and supported versions, check the installed package's README and package.json and match them to the project's manifest and lockfile.
