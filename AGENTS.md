# com.mwm.persistence

## Use in a game

Install Newtonsoft.Json 3.2.2 through the declared UPM dependency. At bootstrap, inject one `JsonSaveStore` per backing store. Use `FileSaveDocumentStorage` with the game's save directory or `PlayerPrefsSaveDocumentStorage` with a stable namespace. Use `SaveAddress(collection, key)` and await operations. Wrap the chosen adapter with `EncryptedSaveDocumentStorage` when the game supplies a cipher. See [README.md](README.md) and [package.json](package.json) for installation and dependencies.

## Functional gaps and adoption work

The package has no `ISavable` lifecycle bridge, synchronous load, or automatic backend/encryption migration. For existing plaintext files, map the original filename stem to `collection` and preserve the original entry key. Fixture-check the directory, JSON payloads and case before switching live data.

## Verify changes

Run the Edit Mode persistence suite and test a copy of each game's shipped saves, including drawings and reloads on the chosen player target.
