---
type: feature
status: current
tags:
  - feature
  - security
aliases: []
---

# Secret Protection

**Status:** Implemented (machine-bound at-rest encryption always on, optional master-password layer with enroll/unlock/change/reset UI, tests).

## Overview

RepoWeaver stores credentials — LLM auth tokens and repository passwords/access tokens — in its SQLite database. The database is a single file under `~/.repoweaver/`, so anyone who can copy that file can read every stored secret unless the values are encrypted *before* they reach disk.

Protection is two layers, deliberately separated by threat model:

* **Machine-bound keys (always on).** Every secret is encrypted with .NET DataProtection keys whose application name embeds the machine name (`RepoWeaver@{MachineName}`). A copied database file therefore does not decrypt on another machine — this stops casual file theft and backup leakage without any user action.
* **Master password (opt-in).** Machine-bound keys live in the same user profile as the database. Someone with access to the whole profile gets both. The optional master password adds a second factor that exists *only* in the user's head: with it enrolled, secrets are re-encrypted under a PBKDF2-derived key, and the profile copy alone no longer suffices.

The design goal is graceful degradation at every layer: losing the DataProtection keys must not brick the app, and being locked out by the master password must not make the rest of RepoWeaver unusable.

## Workflow

### Value formats on disk

Secret columns carry a versioned prefix so the read path can dispatch without schema changes:

| Stored form | Meaning | Read behavior |
| ---         | ---     | ---           |
| no prefix   | legacy plaintext (written before encryption existed) | returned as-is; re-encrypted the next time the value is changed |
| `v1:`       | DataProtection ciphertext | decrypted with the machine-bound keyring |
| `v3:`       | AES-256-GCM ciphertext under the master-password key | decrypted only while unlocked |

There is no one-time migration pass. Legacy values migrate lazily — EF Core only writes properties that changed, so an untouched legacy secret stays plaintext until its owner next edits it, at which point it comes back through the converter and is stored encrypted. Enrollment is the one eager exception: setting a master password immediately re-encrypts every stored secret to `v3:` while the user is present to confirm.

### Lifecycle operations

* **Enroll** — derive the key from the password (PBKDF2-HMAC-SHA256, 600,000 iterations), write a keycheck file (`~/.repoweaver/master.keycheck`, mode 0600) holding iterations + salt + an HMAC over a fixed constant, then re-encrypt all secrets to `v3:`. The HMAC is what distinguishes *wrong password* from *corruption* at unlock time.
* **Unlock** — re-derive and compare the HMAC in constant time. Success loads the AES key into memory; failure reports a wrong-password error without revealing whether the keycheck itself is damaged.
* **Change password** — verify the current password via the same HMAC check, re-encrypt every `v3:` field under the new key, save, *then* write the new keycheck. Any step failing leaves the old password fully working (all-or-nothing).
* **Reset** — destructive by design: wipes all six secret columns and deletes the keycheck. There is no recovery path for a forgotten password; the enrollment UI says so explicitly.

## Components

### The encryption point: an EF Core value converter

Encryption lives in `RepoWeaverDbContext`'s model configuration as a value converter on the six secret properties (`ProjectEntity.LlmAuthToken`, `IssueEnhancementAuthToken`; `RepositorySettingsEntity.Password`, `AccessToken`; `IssueSourceEntity.Password`, `AccessToken`). This is the single chokepoint every read and write already passes through, so no service, mapping or view model ever sees ciphertext — and none had to change when encryption was added. The converter is only attached when a protector is injected, which keeps test contexts that pass none behaving exactly as before.

### SecretFieldProtector (v1)

Thin wrapper over a named DataProtection protector (`RepoWeaver.Secrets.v1`). Encrypts non-empty values with the `v1:` prefix; decrypts prefixed values; returns legacy plaintext unchanged. A per-field decrypt failure (missing keyring, tampered file) returns an empty string and raises `DecryptFailed` instead of throwing — the affected field shows a "re-enter your secret" caption while the rest of the app keeps working.

### PasswordSecretProtector (v3)

Implements `ILockableSecretProtector` and wraps the v1 protector as its fallback: `v3:` values use AES-256-GCM under the derived key (fresh 12-byte nonce per field, 16-byte tag), everything else falls through to DataProtection. Derived material is 64 bytes — first half the AES key, second half an HMAC key for the keycheck. Both are zeroed with `CryptographicOperations.ZeroMemory` on lock and reset.

Lock semantics are asymmetric on purpose:

* **Read while locked** — `Unprotect` returns empty and raises `LockRequired`, so views degrade to "secret hidden" without crashing a list load.
* **Write while locked** — `Protect` throws `SecretLockedException`. Silently storing plaintext (or refusing the whole save) would both be worse: the user must consciously unlock before a new secret can persist.

### UI

Settings → **Security** tab (`SecuritySettingsView`) shows the current state and only the actions that apply: enroll when unprotected; unlock + reset when locked; change + reset when unlocked. All four operations run through one dialog window (`SecurityDialog`) in one of four modes, mirroring the house dialog pattern. Passwords are read from named boxes in code-behind and never bound to observable properties, so they do not sit in view-model state. At startup, an enrolled-but-locked instance prompts for unlock right after the main window opens, with *Continue locked* as an explicit choice.

## The EF model-cache trap

EF Core caches the context model **per context type**, not per instance — the default cache key is only `(contextType, designTime)`. A value converter that captures a protector in `OnModelCreating` therefore belongs to whichever context of that type was created first, and every later context silently reuses it. In production this is harmless: dependency injection hands every context the same singleton protector, so the shared model captured the right instance. In tests it is a live bug — a second context built with a different protector reads and writes through the first one's converter (proven: a context built with protector B stored values with protector A's prefix). The test suite works around it with `UniqueModelCacheKeyFactory`, which adds the context instance itself to the cache key. Any future test that mixes protector types through a plain factory will hit the same wall.

## Limitations

* No OS keyring integration — unlock is always manual; there is no auto-unlock via Secret Service or TPM sealing.
* PBKDF2, not scrypt/argon2 — adequate at 600k iterations, but a native KDF would resist GPU attacks better.
* The master password is per installation, not per project; one password guards every project's secrets on that machine.
* `v1:` values stay DataProtection-only until changed — enrolling a password does not retroactively cover secrets that are never touched again (enrollment re-encrypts what exists *today*).
* Reset protection erases all stored secrets at once; there is no per-field or per-project granularity.

## Testing

`RepoWeaver.Tests/Security/SecretProtectionTests.cs` covers the v1 layer against an ephemeral in-memory keyring: round-trip with raw-SQL verification of the stored ciphertext, lazy legacy migration, and lost-key soft failure. `PasswordProtectionTests.cs` covers the full v3 lifecycle — unenrolled passthrough, enroll + round-trip, wrong/right unlock, locked read/write semantics, enrollment migration of legacy values, change-password rotation, wrong-current rejection, and reset — each test on a throwaway data root and database. Both files use the unique model-cache factory described above.

## Related

* [[Database/DbContext]] — where the value converter is configured and the six secret columns live.
* [[Domain/EntitiesAndModels]] — the entities carrying secret fields.
* [[UI/Architecture]] — the dialog pattern `SecurityDialog` follows.
* [[Features/Doom Loop Protection]] — another safety feature with its own settings surface in the same Settings window.
