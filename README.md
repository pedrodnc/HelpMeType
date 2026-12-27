# HelpMeType

**Autocorrect for people who type fast on a real keyboard.** Like the one on your phone, but for Windows desktop apps. Works with your keyboard layout, offline, without AI.

![HelpMeType in English: the typed text with its typos in red, the corrected text in green, and a counter reaching 11 typos fixed in 21 words](docs/demo-en.gif)

[**Download HelpMeType.exe**](../../releases/latest) · [Changelog](CHANGELOG.md) · [Roadmap](ROADMAP.md) · [Contributing](CONTRIBUTING.md)

| You type | You get |
|---|---|
| `thge build is brokwen agaion` | the build is broken again |
| `can you chekc the lkogs plwase` | can you check the logs please |
| `lets meeet tomorroew` | lets meet tomorrow |
| `hols amifo, comno estas` | hola amigo, como estas |
| `getUserById`, `package.json`, `@jhon` | *(left alone)* |

It corrects **English and Spanish**, both at once or just one. More languages are on the [roadmap](ROADMAP.md).

<details>
<summary><b>See it in Spanish</b></summary>

![HelpMeType in Spanish: 11 typos fixed in 21 words, including missing accents and a missing space](docs/demo-es.gif)

</details>

<sub>Animations drawn from real recorded runs of version 3.2.0; not screenshots of the app.</sub>

Most spell checkers assume you don't know how to spell a word. HelpMeType assumes you do, and that your fingers hit the neighbouring key.

## Install

1. Download `HelpMeType.exe` from [Releases](../../releases/latest) and double-click it.
2. Choose whether it should **always start with Windows**, then press **Install**. **Try without installing** runs it as is.

No admin rights needed. If [.NET 10 Desktop Runtime](https://dotnet.microsoft.com/download/dotnet/10.0) is missing, Windows offers to download it. Uninstall from *Settings > Installed apps*. You can change the startup option later from the tray icon.

**The executable is not signed yet**, so SmartScreen may warn you (*More info > Run anyway*). If Smart App Control is on, Windows will block it. You can always [build it yourself](#build).

The interface is in English, or in Spanish if your Windows is.

## Use

- It corrects when you press space or Enter, with or without punctuation.
- **Ctrl+Backspace** right after a correction undoes it, and HelpMeType remembers.
- Delete a word and retype it the same way twice, and it learns the fix.
- Double-click the green **ñ** tray icon to pause. Right-click to choose **Spanish and English**, **Spanish only** or **English only**, and for strictness, startup and diagnostics.

It is enabled for ChatGPT, Claude, WhatsApp, Discord, Obsidian, Brave, Chrome, Edge, Firefox, Opera and Vivaldi. Add any other app in the settings file. **You don't need any of these apps, nor an account**: they are just the programs it watches by default. Everywhere else (IDEs, terminals, games) it doesn't even listen to the keyboard.

## Privacy

An autocorrector sees what you type, so here is exactly what it does:

- It never opens a network connection.
- It keeps only what you typed since your last click, in memory, never on disk.
- It reads nothing in password fields. In browsers it only acts once Windows confirms the field is not a password, and never in the address bar.
- `personal.json` stores the single words you reject or teach it.
- Word logging for diagnostics is off and asks before turning on.

## Keyboard layouts

QWERTY, AZERTY, QWERTZ, Dvorak or any other Latin layout: HelpMeType asks Windows which letter is on each physical key and follows you when you switch. Reading the real layout matters: with simulated Dvorak typos it fixes 90 % of English mistakes, against 77 % when assuming QWERTY.

It can't see remapping done inside the keyboard's own firmware.

## Resource usage

Measured on Windows 11 with a Ryzen 7 5800X:

| | |
|---|---|
| Private memory | 48 MB |
| Working set | about 120 MB |
| CPU, idle | 0.1 % of one core |
| CPU, startup | 2.4 s, once |
| Time per word (engine) | 0.15 ms median, 4.4 ms p99 |
| Time per word (in a real window) | 0.2 ms median, about 20 ms p99 |
| Disk | 27 MB |
| Network | none |

The tray menu shows live figures for your own machine.

## Accuracy

On 3,787 held-out sentences with synthetic typos, default strictness:

| | |
|---|---|
| English typos fixed | 88.3 % |
| Spanish typos fixed | 91.1 % |
| Missing Spanish accents restored | 83.6 % |
| Correct words damaged (English / Spanish) | 0.00 % / 0.14 % |

See [docs/evaluation.md](docs/evaluation.md) for the method and a comparison with SymSpell and the Windows spell checker.

## How it works

1. **No races.** Windows doesn't deliver the next key until the keyboard hook returns. On space, HelpMeType computes the fix, injects it, and only then lets the space through.
2. **Physical cost.** Neighbouring, doubled, extra, missing and swapped keys each have a cost. Which keys are neighbours is read from your active Windows layout. Candidates come from a weighted search over 230,000 words.
3. **Context.** Two- and three-word frequency tables choose between candidates and accents. The next word can fix the previous one.

## Known limits

- Typos that form another valid word are often missed.
- Accents that depend on meaning (`él`/`el`) are sometimes wrong.
- Right after a click, the first word is left alone if the app doesn't report the cursor position.
- Web code editors look like normal fields: pause HelpMeType there.

## Build

With the .NET 10 SDK:

```
dotnet publish src/Corrector -c Release --self-contained false -o publicado
set CORRECTOR_MODELO=%CD%\modelo\modelo.bin
dotnet test tests -c Release
```

## License

Code: [MIT](LICENSE). The language model and evaluation data derive from third parties and have [their own terms](licencias/THIRD_PARTY.md).
