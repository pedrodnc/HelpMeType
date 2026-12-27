# Contributing

Thanks for helping. Bug reports, word lists, translations and code are all welcome, in English or Spanish.

## Report a typo it got wrong

Use the [typo form](https://github.com/pedrodnc/HelpMeType/issues/new?template=typo.yml). It asks for what you typed, what came out and what you wanted. **Remove anything private first.**

Found a security or privacy problem? Follow [SECURITY.md](SECURITY.md) instead.

## Code

| Folder | Contents |
|---|---|
| `src/Motor` | Correction engine and text mirror. No Windows calls. |
| `src/Corrector` | Keyboard hook, accessibility checks, tray icon, installer |
| `tests` | Unit and property tests |
| `tools/Evaluar` | Scores the engine on `evaluacion/*.jsonl` |
| `tools/Integracion` | Types into real windows and browsers and compares the result |
| `tools/Construir` | Rebuilds the model from the source corpora |

Identifiers and comments are in Spanish. Follow the style of the file you're editing.

1. Build and run the tests as shown in the [README](README.md#build).
2. If you touch the engine, tune with `evaluacion/dev.jsonl` only and report before and after:
   `dotnet run -c Release --project tools/Evaluar -- modelo/modelo.bin evaluacion/dev.jsonl`
3. If you touch the hook, run `tools/Integracion` on Windows. It takes over the keyboard for about a minute.
4. Add a line under a new version in `CHANGELOG.md`.

## Ground rules

- **Damaging correct text is worse than missing a typo.** A change that fixes more but damages more needs a good reason.
- Never delete text the user didn't type.
- No network access, no telemetry, no typed text on disk by default.
- Keep it light: check memory and CPU in the status window.

## Releases

Set the version in `Directory.Build.props`, add its section to `CHANGELOG.md`, and push a `vX.Y.Z` tag. GitHub Actions tests, builds and publishes it with that section as release notes.
