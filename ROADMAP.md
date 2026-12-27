# Roadmap

Ideas, not promises. Pick one, open an issue to say you're on it, and go. Items marked 🟢 are good first contributions.

## Next
- 🟢 Grow the word lists in `modelo/tecnico.txt` and `modelo/coloquial.txt`.
- Report real typos it misses. They matter more than synthetic ones.
- Sign the executable, then publish it on winget.
- Test inside each supported app and document the quirks.

## Accuracy
- Use the time between keys: accidental presses tend to come very close to the intended one.
- Fix a typo and a missing space in the same word.
- Tell web code editors apart from normal text fields.

## Languages and layouts
- 🟢 Check your own layout and report wrong neighbours. The code is in `src/Corrector/Distribucion.cs`.
- Ergonomic and column-staggered keyboards, whose keys don't line up like a standard one.
- 🟢 Translate the interface: the strings are in `Program.cs` and `Instalador.cs`.
- More languages. The model builder needs a word list, a Hunspell dictionary and a text corpus, but the two-language assumption has to go first.

## Linux
The engine (`src/Motor`) has no Windows calls and should port with little work. Capturing and injecting keys does not:

| Route | For | Against |
|---|---|---|
| IBus or Fcitx5 input method | The supported way on Wayland; knows about password fields | A new front end, and the user must enable it |
| evdev + uinput | Works on X11, Wayland and consoles; keeps key order | Needs device permissions; can't see the focused app or password fields by itself |
| X11 (XRecord + XTest) | Easy prototype | Can't hold a key back, so fast typing races; no Wayland |

Suggested start: an IBus engine that calls the existing engine.

## macOS
A `CGEventTap` can hold and modify keys much like the Windows hook. It needs the Accessibility permission and a new front end.

## Out of scope
- Cloud services or telemetry.
- Neural models: it must stay light enough to forget it's running.
- Rewriting style or grammar.
