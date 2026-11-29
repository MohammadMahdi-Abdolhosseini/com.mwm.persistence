---
name: mwm-persistence
description: Use when using com.mwm.persistence for Unity saves through JSON files or PlayerPrefs, or migrating legacy ISavable data.
---

# MWM persistence

## Implementations

Construct `JsonSaveStore` once per backing store and inject `ISaveStore`. Select `FileSaveDocumentStorage` or `PlayerPrefsSaveDocumentStorage` at startup. Use stable `SaveAddress` values and await I/O. For encryption wrap the adapter with `EncryptedSaveDocumentStorage` and inject the game's cipher.

## Best practices

Map legacy `.save` filename stems to collections and retain the exact entry keys. Exercise representative level and user-created content data against copies of actual saves. Backend or encryption switches require an explicit migration decision.

## Verify the integration

Run persistence Edit Mode tests and round-trip representative fixtures on the intended player target.

## Use cases

Save progress snapshots to JSON files. Use PlayerPrefs for small settings; use encrypted storage when the game supplies a cipher and key policy.

For complete setup and dependency details, read README.md and package.json from the installed package or its matching Git tag. Check the project manifest and lockfile for the revision actually in use.
