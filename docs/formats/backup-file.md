# Recordum Backup File Format (`.recbak`)

This document defines the binary envelope and archive layout of Recordum backup files (`.recbak`), version 2, and legacy version 1. An independent implementation can decrypt and read any `.recbak` file using only this specification and the user's passphrase.

---

## 1. Encrypted Envelope (Version 2)

A `.recbak` version 2 file consists of a **41-byte header**, a **16-byte passphrase check**, and a sequence of authenticated **AES-256-GCM chunks** (`ciphertext_i ‖ tag_i`, 16-byte tag per chunk). The plaintext chunk size for version `0x02` is fixed at **1 MiB** (`1,048,576` bytes; not stored in the header).

| Byte Offset | Length | Type / Endianness | Value / Meaning |
|---|---|---|---|
| `0..3` | 4 B | ASCII | Magic bytes `"RCBK"` (`0x52 0x43 0x42 0x4B`). |
| `4` | 1 B | `uint8` | Envelope version. Current writer emits `0x02`. `0x01` is legacy [Version 1](#3-version-1); `0x00` is rejected; `> 0x02` requires a newer version of Recordum. |
| `5..7` | 3 B | `byte[3]` | Reserved (writers emit `0x00 0x00 0x00`; readers ignore them, but they are authenticated in AAD). |
| `8` | 1 B | `uint8` | KDF identifier. MUST be `0x01` (Argon2id, Argon2 version `0x13`, no secret, no associated data, 32-byte key output). |
| `9..10` | 2 B | `uint16` big-endian | Argon2id memory cost in **MiB** (writer default: `64`; valid reader range: `8..1024`). Passed to Argon2id in **KiB**: `header_value * 1024` (`64` → `65536` KiB). |
| `11` | 1 B | `uint8` | Argon2id iteration count (writer default: `4`; valid reader range: `1..24`). |
| `12` | 1 B | `uint8` | Argon2id degree of parallelism (writer default: `2`; valid reader range: `1..8`). |
| `13..28` | 16 B | `byte[16]` | Random 128-bit Argon2id salt. |
| `29..40` | 12 B | `byte[12]` | Random 96-bit base AES-GCM nonce (fresh on every write). |
| `41..56` | 16 B | `byte[16]` | **Passphrase check**: 16-byte AES-256-GCM tag over a 0-byte plaintext, with the 41-byte header (`0..40`) as AAD and nonce `base_nonce XOR (11 zero bytes ‖ 0x02)`. |
| `57..` | variable | `chunk[]` | Sequence of chunks `ciphertext_i ‖ tag_i` (`i = 0, 1, ...` up to `2^32 − 1`), encrypted with the 32-byte Argon2id key derived from the non-empty UTF-8 passphrase. |

Chunk framing, nonces, and key separation:

- **Chunk size and final short chunk**: Every non-final chunk carries exactly `1 MiB` (`1,048,576` B) of plaintext (`1,048,592` B on disk). The final chunk carries **0 to `1 MiB − 1`** bytes of plaintext (`16` to `1,048,591` B on disk). When the archive size is an exact multiple of `1 MiB` (including `0` bytes), a final empty chunk (`0` B ciphertext + `16` B tag) is written so a full chunk is never the last chunk.
- **Per-chunk nonce**: For 0-based chunk index `i` (`uint32`), the 96-bit AES-256-GCM nonce is `base_nonce XOR (7 zero bytes ‖ BE32(i) ‖ final_byte)`, where `final_byte` is `0x00` for non-final chunks and `0x01` for the final chunk. Explicitly: `nonce[0..6] = base_nonce[0..6]`, `nonce[7..10] = base_nonce[7..10] XOR BE32(i)`, and `nonce[11] = base_nonce[11] XOR final_byte`.
- **Per-chunk AAD**: Every chunk and the passphrase check pass the exact **41-byte header** (`bytes 0..40`) as AES-256-GCM associated data (AAD).
- **Why the three uses of the key never share a nonce**: All three operations with the same key (`Chunk`, `FinalChunk`, `PassphraseCheck`) XOR a distinct role byte into `nonce[11]`: `0x00` for non-final chunks (`i = 0, 1, ...`), `0x01` for the final chunk, and `0x02` for the passphrase check (`i = 0`). Because `0x00`, `0x01`, and `0x02` are disjoint in `nonce[11]`, `PassphraseCheck` and `FinalChunk` each run once per file, and `BE32(i)` in `bytes 7..10` is strictly increasing across non-final chunks, no `(key, nonce)` pair can repeat within a file.

---

## 2. Reading a File

The names in parentheses are the error codes Recordum uses internally.

1. **Read the 41-byte header (`bytes 0..40`)**:
   - Fewer than 4 bytes or `bytes 0..3` ≠ `"RCBK"` → **not a Recordum backup file** (`invalid_format`).
   - 4 to 40 bytes (EOF inside header) → **damaged/truncated file** (`damaged`).
2. **Check version (`byte 4`) before KDF fields** (a newer format may redefine the remaining header bytes):
   - Version `< 1` (`0x00`) → **unsupported format** (`invalid_format`).
   - Version `> 2` → **a newer version of Recordum is required** (`incompatible_schema`).
3. **Validate KDF (`byte 8`) and Argon2id limits before allocating memory**:
   - `byte 8` ≠ `0x01` → **unsupported KDF** (`invalid_format`).
   - Memory (`bytes 9..10`, BE `uint16`) outside `8..1024` MiB, iterations (`byte 11`) outside `1..24`, or parallelism (`byte 12`) outside `1..8` → **invalid parameters** (`invalid_format`).
   - If version is `0x01`, branch to [Version 1](#3-version-1).
4. **Derive the 32-byte key**: Run Argon2id (version `0x13`, no secret, no associated data) on the UTF-8 passphrase bytes, 16-byte salt (`13..28`), memory `header_mib * 1024` KiB, iterations, and parallelism. The passphrase is used exactly as typed: no trimming, no Unicode normalization. It is never empty: refuse an empty one before opening the file.
5. **Verify the passphrase check (`bytes 41..56`)**:
   - Fewer than 16 bytes available → **damaged/truncated file** (`damaged`).
   - Decrypt empty plaintext using `bytes 41..56` as tag, nonce `base_nonce XOR (11 zero bytes ‖ 0x02)`, and AAD = `bytes 0..40`.
   - Tag mismatch → **wrong passphrase**, or damage within the first 57 bytes; the two cannot be distinguished (`invalid_passphrase`). Stop immediately without reading the rest of the file or writing output.
6. **Stream chunks starting at byte `57`** (`i = 0, 1, ...`, up to `2^32 − 1`):
   - Fill a buffer of `1 MiB + 16 B` (`1,048,592` B), looping over short reads, until it is full or the file ends. Fewer than 16 bytes → **file ended before the last chunk / damaged** (`damaged`).
   - If `read == 1,048,592`, `final_byte = 0x00`; if `read < 1,048,592`, this is the final chunk (`final_byte = 0x01`).
   - Decrypt `read - 16` ciphertext bytes using the last 16 bytes as tag, nonce `base_nonce XOR (7 zero bytes ‖ BE32(i) ‖ final_byte)`, and AAD = `bytes 0..40`.
   - Tag mismatch → **damaged file** (`damaged`); the passphrase is known to be right.
   - Write the `read - 16` plaintext bytes (when `> 0`) to the output archive.
   - The final chunk is the end of the file: bytes appended after it become part of its buffer and its tag no longer matches.
   - More than `2^32` chunks → `invalid_format`.
7. **Discard on failure**: If any step fails, delete/discard all plaintext written so far.

---

## 3. Version 1

Version `0x01` was written until December 2026. Writers no longer emit it; readers support it permanently.

- Uses the exact same **41-byte header** (`0..40`) with `byte 4 == 0x01` and the same KDF validation bounds. The reserved bytes are ignored and, with no AAD, not authenticated.
- Has **no passphrase check** at byte `41`.
- From byte `41` to EOF is a **single** `ciphertext ‖ tag` payload (last 16 bytes = tag; `< 16` bytes is rejected as `damaged`).
- Recordum holds the body (ciphertext and tag) in memory, so it refuses one above **2 GiB** (`2,147,483,648` bytes) with `invalid_format`. That is a limit of this reader, not of the format.
- AES-256-GCM parameters: key = 32-byte Argon2id output, nonce = exact 12-byte `base_nonce` (`29..40`), **no AAD** (empty), tag = last 16 bytes.
- Because there is no passphrase check, a wrong passphrase and a damaged file cannot be distinguished (`invalid_passphrase`).

---

## 4. Archive Contents

Decrypting the envelope yields a standard ZIP archive (Deflate, ZIP64 when needed). `manifest.json` and `db/recordum.db` are always there; an archive without either is `invalid_format`, and an entry whose data end before the length it declares is `damaged`. Never write more than an entry declares:

```text
manifest.json
db/recordum.db
attachments/...          (optional)
```

### `manifest.json`

UTF-8 JSON (no BOM) serialized with `System.Text.Json` using `snake_case` property names (`JsonNamingPolicy.SnakeCaseLower`) and default enum/date converters:

- `created_at_utc` is an ISO 8601 UTC string (`YYYY-MM-DDTHH:MM:SS[.fffffff]Z`).
- `kind` (`BackupKind` enum) is serialized as a **JSON integer**: `0` = `Manual`, `1` = `Auto`, `2` = `PreRestore`.

| Field | JSON Type | Meaning |
|---|---|---|
| `schema_version` | `string` | Database schema version from `app_settings` (e.g. `"3.0"`), as `major.minor` numbers. Recordum restores `3.0` up to its own version. It refuses a newer one (`incompatible_schema`), and a missing one or anything before `3.0` (`trial_schema`): those come from the trial versions, whose habits had another shape. The same check is made on the `schema_version` inside the database, which counts more than this one. A program that only reads the data can ignore it. |
| `app_version` | `string` | Recordum version that created the backup. |
| `created_at_utc` | `string` | UTC creation timestamp in ISO 8601 format. |
| `kind` | `integer` | Backup kind: `0` (`Manual`), `1` (`Auto`), or `2` (`PreRestore`). |
| `size_bytes_uncompressed` | `integer` | Uncompressed size placeholder (currently `0`). |
| `counts` | `object` | Row counts (`BackupCounts`): `habits` (`integer`, active non-deleted habits), `completions` (`integer`), `notes` (`integer`), `attachments` (`integer`). |
| `plugins` | `array` | List of activated plugin snapshots (`PluginManifestSnapshot`): each object has `plugin_id` (`string`), `version` (`string`), `enabled` (`boolean`), `sideloaded` (`boolean`). |
| `permissions` | `object` | Plugin permission grants (`PermissionState`): `grants_by_plugin` (`object` mapping plugin ID `string` to `string[]`, currently `{}`). |

### `db/recordum.db`

Plaintext SQLite 3 database (`"SQLite format 3\0"`), produced via `VACUUM INTO` with an empty key (`key=`). Any standard SQLite 3 tool or library (such as Python's `sqlite3`) can open and query it directly. Note three details:

- Its pages are **4096 bytes**. A program that writes `.recbak` files must keep that size: Recordum does not restore a database with another one.
- Because it originates from a SQLCipher 4 database, pages may have **80 reserved bytes per page** (declared in the SQLite header at offset `20`). Standard SQLite 3 readers handle this automatically.
- Tables carry `trg_sync_*` (`AFTER INSERT` / `UPDATE` / `DELETE`) triggers calling application-registered SQL functions (`recordum_now_ms()`, `recordum_sync_applying()`). Reading (`SELECT`) works anywhere; modifying rows (`INSERT`, `UPDATE`, `DELETE`) fails with `no such function` unless those functions are registered or the triggers are dropped.

### `attachments/…`

Usually absent: photos live in the database (table `attachment`, columns `content` and `thumbnail`). Recordum kept them as files before that, and until the app imports them they travel here, one entry per file, as `attachments/{note_id}/{attachment_id}.{ext}` with `/` separators.

---

## 5. What Is Inside, and What Is Not

- **Inside**: Every user table and attachment in plaintext — habits, completions, journal notes, photos, sync metadata, and `app_settings` — **including the device-sync passphrase (`sync.passphrase` in `app_settings`) if sync is configured**. Handle an extracted archive or `db/recordum.db` with the same confidentiality as the live diary.
- **Not inside**: The device's database encryption key (`IDbKeyProvider`, stored outside the database in DPAPI, Android Keystore, or platform secret storage) and the automatic-backup passphrase (`IAutoBackupKeyStore`, stored outside the database in DPAPI or platform secret storage; `app_settings` only stores non-secret schedule settings such as `backup.auto.enabled` and `backup.auto.frequency_days`).

---

## 6. Compatibility

- Envelope versions `1` and `2` are read permanently. This is about the container: what is inside is restored only from schema `3.0` on (see `schema_version` in §4).
- Argon2id cost parameters (`memory_mib`, `iterations`, `parallelism`) can be increased by future writers without changing the envelope version because they are stored in the header (within the reader limits in §2).
- The chunk size (`1 MiB`) is fixed by envelope version `0x02` and cannot change without a new envelope version.

---

## 7. Try It

`tests/Recordum.Data.Tests/Fixtures/recbak/windows-v2.recbak` is a version 2 reference archive, with data of a trial version (schema 2.x), that decrypts with the passphrase `cross-platform-reference`.
