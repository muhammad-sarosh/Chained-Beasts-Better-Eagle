# Making a Chained Beasts mod for BeastManager

This guide starts with a compiled BepInEx plugin. It covers what to ship, how BeastManager installs it, and how to keep updates working. Players can import your ZIP directly. You do not need a registry entry, a repository, a BeastManager SDK, or a custom installer.

**Current target** · Chained Beasts 1.2.0 for Windows (Steam build `27542405`), BepInEx `6.0.0-be.794` IL2CPP, BeastManager package format `1`. Check the [release notes](https://github.com/muhammad-sarosh/BeastManager/releases/latest) when targeting a different release. BeastManager checks the game assembly and metadata before deployment. Changing a number in a manifest cannot make an incompatible DLL work.

[First package](#first-package) · [Manifest](#manifest) · [Profiles and dependencies](#profiles-and-dependencies) · [Updates](#updates) · [Release checklist](#release-checklist) · [Troubleshooting](#troubleshooting)

## Compatibility policy

BeastManager 1.x supports package format 1. Existing valid format 1 packages for the supported game build do not need repackaging for the manager upgrade. Keep the same ID, file path capitalization, plugin GUID and update source. A manager release alone does not require a mod version bump.

Within format 1, new optional fields must leave older packages working. A change to required fields or their meaning needs a new package format. Support for a game build is a separate compatibility decision. Check the target before each game update.

## First package

Build and test against the target IL2CPP loader and game assemblies. UI, gameplay, networking and cosmetic plugins use the same layout. The plugin must work from the plugins directory without running an installer. Mods that need root file replacements, preloader patchers or extra installation scripts cannot be fully installed through this format.

Create a staging directory called `package`. Substitute your own stable identifier, name and compiled DLL throughout. For a minimal local mod, create these files:

```text
package/
├── mod.json
└── BepInEx/
    └── plugins/
        └── example.lobby-tools/
            └── LobbyTools.dll
```

Save this as `package/mod.json` in UTF-8. Use JSON with double quotes, no comments and no trailing commas.

```json
{
  "format": 1,
  "gameBuild": 27542405,
  "id": "example.lobby-tools",
  "name": "Lobby Tools",
  "version": "1.0.0",
  "scope": "local"
}
```

Run this from the directory containing `package` using Python. Pick a new output filename for each release.

```sh
python -m zipfile -c LobbyTools-1.0.0.zip package/mod.json package/BepInEx
python -m zipfile -l LobbyTools-1.0.0.zip
```

If you have artwork, add `package/icon.png` to the end of the first command. A graphical ZIP tool works too. Select the **contents** of `package`. Opening the ZIP must show `mod.json` immediately. A wrapper folder such as `LobbyTools-1.0.0/mod.json` will fail.

Close the game. Drag the ZIP into **Library** or select **Import ZIP**. Install the loader if prompted. Launch modded, exercise the feature and check the BepInEx log for load errors. Import validates the package layout and metadata. It does not prove that the DLL is a working plugin.

## Manifest

This example adds optional metadata and an update source. Replace the sample repository with one you control, or remove `updates` for manual distribution.

```json
{
  "format": 1,
  "gameBuild": 27542405,
  "id": "example.lobby-tools",
  "name": "Lobby Tools",
  "version": "1.0.0",
  "scope": "local",
  "description": "Show extra lobby information on this computer.",
  "configs": ["example.lobby-tools.cfg"],
  "requires": {},
  "updates": {
    "provider": "github",
    "repository": "example/LobbyTools",
    "asset": "LobbyTools-{version}.zip"
  }
}
```

| Field | Required | Contract |
| --- | --- | --- |
| `format` | Yes | Integer `1`. This identifies the package schema, independently of app and mod versions. |
| `gameBuild` | Yes | Integer `27542405` for this target. A quoted string or list fails. |
| `id` | Yes | Unique, permanent, 1–71 characters. Match `^[a-z0-9][a-z0-9.-]{0,70}$`. Use an author prefix. No underscores, spaces or uppercase letters. |
| `name` | Yes | Display string, 1–80 characters. You can rename the mod without changing its ID. |
| `version` | Yes | String of three dot-separated numeric components. No `v`, suffix, build metadata or version ranges. Avoid leading zeros. |
| `scope` | Yes | Exactly `local`, `host` or `everyone`. See below. |
| `description` | No | Plain text up to 300 characters. |
| `configs` | No | Array of bare filenames ending in lowercase `.cfg`. |
| `requires` | No | Object mapping required BeastManager mod IDs to exact version strings. |
| `updates` | No | One provider object. Omit the entire field for local ZIPs. |

Keep the plugin's BepInEx GUID stable too. Using the same string as the package ID can simplify naming. BeastManager reads the manifest ID and version, so keep them consistent with the plugin metadata. It does not infer either from a DLL or filename. Leave `files` and `iconHash` to the manager.

### Files and limits

- Use the exact case `mod.json`, `icon.png` and `BepInEx/plugins/`. Use forward slashes in ZIP paths. The reader also accepts a single `Payload/` prefix on plugin paths for compatibility. Keep the manifest and icon at the ZIP root.
- Include at least one DLL. Put runtime assets and private libraries beside your plugin in its own subdirectory. Resolve asset paths relative to your installed plugin. Leave out game assemblies, the loader, installers, source archives and user data. Only files under the plugin path are deployed, including non-DLL files.
- Keep paths unique ignoring case. Each file or directory component must be 1–120 characters. Use letters, digits, underscores, dots, spaces, plus signs, parentheses or hyphens. Avoid trailing dots or spaces, Windows device names, traversal and absolute paths. Keep paths short for Windows.
- For manual import, keep the ZIP **under 160,000,000 bytes**, expanded contents **under 600,000,000 bytes**, and total entries **below 6,000**, including directories. Use standard ZIP compression without a password.
- Optional root `icon.png` must be a PNG of at most 2,000,000 bytes, with each dimension from 1 to 1,024 pixels. A square design with transparent margins works well. Without it, the manager uses a generic icon.

### Settings and persistent files

Generate defaults on first launch. For example, if your plugin writes `BepInEx/config/example.lobby-tools.cfg`, declare only `"configs": ["example.lobby-tools.cfg"]`. Match the actual filename and case. Each existing declared file gets a control on the mod card. **Settings** also lists top-level CFG files. Players edit plain text with the game closed. JSON and nested paths are unsupported in `configs`.

Keep settings, saves and mutable data outside the deployed plugin tree. Files in the ZIP are tracked by content. Editing them at runtime can trigger an external file conflict. Generated data under `BepInEx/config` survives disable, update and removal. Migrate old settings in your plugin and avoid overwriting user choices.

## Profiles and dependencies

| Scope | Choose it when | Compare party |
| --- | --- | --- |
| `local` | Only the user's client needs the feature, such as a private UI panel. | Excluded |
| `host` | The host alone provides the behavior and unmodified clients work. | Excluded. Explain host requirements to players. |
| `everyone` | All participants need the same protocol or gameplay behavior. | Compares mod IDs and exact versions. |

Test with real host and client combinations. Scope is guidance for players. BeastManager does not enforce lobby admission, synchronize gameplay or compare settings. **Export** records all enabled IDs and versions plus a party subset. **Import profile** requires every listed version already installed, including local mods. The exported file contains no DLLs or settings.

Use an exact dependency when your plugin cannot run without another managed mod:

```json
{"requires": {"example.shared-api": "2.1.0"}}
```

Install and enable dependencies first. There is no automatic dependency download, optional dependency field, range resolution or load-order control. Declare runtime requirements in the plugin as needed. BepInEx itself is supplied separately. Avoid cycles.

**All profiles share one installed version and configuration per ID.** BeastManager checks dependency IDs and exact version strings in every saved profile. An inactive profile can block an update. To change a pinned dependency, disable dependents in every affected profile first, update the dependency and dependent packages, then re-enable them in dependency order. Two enabled packages cannot claim the same file, even if the bytes match.

Disabling removes tracked plugin files while keeping the package in local storage. Removing a mod takes it out of every profile. Keep filenames and directories stable across releases. Importing over a matching unmanaged file can adopt it. If the bytes differ, a new import offers a verified backup before replacement. Avoid asking players to overwrite managed DLLs by hand. BeastManager protects externally modified files.

## Updates

### Manual ZIPs

Omit `updates` and distribute the ZIP anywhere. Users import the next full ZIP with the same `id` and confirm replacement. Existing profile membership is retained. A changed ID creates a separate entry. Reimport also supports a same-version replacement or a downgrade. Use a higher version for normal releases.

### Choosing a provider

Put **one** of the following objects inside the manifest as the value of `updates`. Use public HTTPS downloads. Never include credentials or personal tokens. Players can disable startup checks in Settings and use **Check updates** to see provider errors.

**GitHub Releases**

```json
{"provider":"github","repository":"example/LobbyTools","asset":"LobbyTools-{version}.zip"}
```

**GitLab.com Releases**

```json
{"provider":"gitlab","repository":"example/tools/LobbyTools","asset":"LobbyTools-{version}.zip"}
```

Use a repository path, without a host, leading slash or `.git`. The manager reads the latest release from GitHub or GitLab.com. For GitHub upload a release asset. For GitLab create a release asset link whose **name** matches the template. A repository tag alone is insufficient.

For example, publish version `1.1.0` with tag `v1.1.0` or `1.1.0`, manifest version `"1.1.0"` and asset name `LobbyTools-1.1.0.zip`. The manager strips one leading lowercase `v` from the tag and substitutes `{version}` before matching the name exactly. The template must end in lowercase `.zip`. Keep the template unchanged across releases. Choose the manager package, never a standalone installer or generated source archive. Private repository authentication is not supported.

**Custom HTTPS feed**

```json
{"provider":"custom","url":"https://example.com/lobby-tools/latest.json"}
```

Publish the following as a separate JSON document at the stable feed URL. Replace the sample download and placeholder digest with the real values.

```json
{
  "version": "1.1.0",
  "download": "https://example.com/lobby-tools/LobbyTools-1.1.0.zip",
  "sha256": "REPLACE_WITH_64_HEXADECIMAL_DIGITS"
}
```

Hash the **finished ZIP**. In PowerShell run `(Get-FileHash -Algorithm SHA256 .\LobbyTools-1.1.0.zip).Hash.ToLowerInvariant()`. Paste the hash without a prefix. Upload the ZIP first, then publish the feed. Its version must match the manifest without a `v`. The feed must fit within 1,000,000 bytes. The download URL must serve the ZIP directly over HTTPS.

**Nexus Mods**

```json
{"provider":"nexus","game":"example","modId":12}
```

Replace the example values with the game's Nexus URL slug (lowercase letters, digits and hyphens) and the positive integer mod ID, not a file ID. The listing version must use three numeric components. Players need the `NEXUS_API_KEY` environment variable for version checks. The manager opens the website for manual download. Players import the manager ZIP themselves. There is no NXM handling.

### What can block an update?

- The manager compares numeric components and offers only newer versions. It downloads a complete package after confirmation. **Update all** covers directly downloadable updates only.
- The downloaded ZIP must match the expected ID, version and entire `updates` object. Changing providers, repository paths, feed URLs or asset templates requires a **manual ZIP import**. Tell users when you change sources, including a move from local distribution.
- A supplied release digest is checked against the ZIP's SHA-256. A custom feed always requires a digest. GitHub, GitLab and Nexus metadata responses are limited to 2,000,000 bytes. A checksum cannot establish that a publisher is trustworthy.
- A new dependency pin, shared path or externally edited plugin file can block deployment even when download succeeds.

## Release checklist

1. Inspect the final archive, including capitalization and root files. Check the manifest version, stable ID, target build and dependency pins.
2. Import the packaged ZIP into a clean test library. Confirm the name, icon, description and multiplayer label. Launch through Steam and verify the plugin loads and its assets work.
3. Change a setting, close the game and check **Configure**. Disable and re-enable the plugin, switch profiles and verify the setting persists.
4. Upgrade from the previous release with the mod enabled in one profile and disabled in another. Check that obsolete tracked files disappear and the disabled profile stays disabled.
5. Test with and without each dependency. For networked mods, verify actual multiplayer behavior and compare exported profiles.
6. If publishing updates, check from the previous version using **Check updates**. Test the exact downloadable ZIP. For Nexus, test the website and reimport path.
7. Remove the plugin. Confirm unrelated files and user settings survive. Document any manual cleanup or configuration migration.

## Troubleshooting

| Symptom | What to check |
| --- | --- |
| A root mod.json is required | ZIP the contents of the staging folder. Check for an extra directory or a hidden .txt extension. |
| No plugin DLL | Check the case of `BepInEx/plugins/`, forward slashes and the presence of a compiled DLL. |
| Requires format or game build | Check numeric fields, release notes and actual installed game build. |
| Imported but no effect | Verify the active profile, launch modded and inspect the plugin log for loader or dependency errors. |
| Configure missing | Run once, close the game, then verify the generated filename against `configs`. |
| External file conflict | Back up the changed file and identify its owner. Restore the tracked version before retrying. Do not delete unrelated plugins. |
| No matching asset | Compare the latest release tag, asset name and installed template, including case. |
| Unexpected package identity or source changed | Compare the ZIP's manifest with the installed ID, expected version and update object. Use manual import for a trusted source change. |

[Back to BeastManager](README.md)
