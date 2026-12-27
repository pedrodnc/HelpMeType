# Changelog

Format based on [Keep a Changelog](https://keepachangelog.com/en/1.1.0/). Versions follow [SemVer](https://semver.org/).

## [3.2.0] - 2026-12-27

### Added
- The next word can now fix the previous one: `hasa visto` → `has visto`.
- Missing spaces between common words: `porfavor` → `por favor`, `enel` → `en el`.
- Neighbouring keys now come from the active Windows layout: AZERTY, QWERTZ, Dvorak and other Latin layouts.
- Interface in English, or in Spanish if Windows is.
- *Spanish and English*, *Spanish only* or *English only*, directly in the tray menu.
- Choice to start with Windows or not when installing. Updates keep your choice.
- CPU share, private memory and thread count in the status window.
- Changelog, roadmap and contributing guide.

### Changed
- The project is now called HelpMeType (previously corrector-teclado). Documentation is in English.
- Long unknown words need less evidence to be corrected.

### Fixed
- On non-Spanish Windows, sentences are no longer assumed to start in Spanish.
- The second word after a click is corrected using the first one as context.

### Upgrading
- Uninstall version 3.1.0 first: this version uses a new folder and does not replace it.

## [3.1.0] - 2026-12-27

First public release.

### Added
- Real-time correction for Spanish and English, driven by the physical keyboard layout.
- Chat apps, Obsidian and six browsers enabled by default, with password fields and address bars excluded.
- Single self-installing executable.
- Undo, personal dictionary and learning from manual fixes.
