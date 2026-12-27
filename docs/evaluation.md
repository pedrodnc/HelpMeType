# Evaluation

Measured on 27 December 2026, Windows 11, Ryzen 7 5800X.

## Method

- **Engine:** `evaluacion/test.jsonl`, 3,787 sentences not used for tuning. `evaluacion/generar.py` adds the typos: extra neighbouring key, doubled, changed, swapped or missing. They are synthetic, so your own rate will differ.
- **Capture:** `tools/Integracion` injects keystrokes with `SendInput` into real windows and compares the final text, character by character, with the simulation.

## Comparison

Same sentences for all:

| Engine | Spanish typos fixed | Fixed wrongly | Correct Spanish damaged | English typos fixed | Correct English damaged | Accents restored |
|---|---|---|---|---|---|---|
| Earlier prototype (AutoHotkey + Python) | 54.8 % | 2.7 % | 0.11 % | 62.1 % | 0.05 % | 4.2 % |
| SymSpell, same word list | 80.3 % | 12.9 % | 0.67 % | 76.5 % | 1.77 % | 29.0 % |
| Windows spell checker (es-ES) | 72.7 % | 24.3 % | 0.04 % | 5.6 % | 70.79 % | 45.3 % |
| **HelpMeType 3.2** | **91.1 %** | **3.1 %** | **0.14 %** | **88.3 %** | **0.00 %** | **83.6 %** |

The test machine only had the Spanish Windows spell checker, so its English columns don't measure its English quality. SymSpell and Windows used their first suggestion.

A Spanish DistilBERT (ONNX) was tried in place of the n-gram context. Choosing among the same candidates it was right 71.7 % of the time against 90.8 %, at 8 ms per word and 373 MB. That is a single test of an untuned model.

## Strictness levels

| | Prudente (cautious) | Normal | Agresivo (aggressive) |
|---|---|---|---|
| Spanish typos fixed / fixed wrongly | 89.0 / 2.2 % | 91.1 / 3.1 % | 91.6 / 3.1 % |
| Typos in technical sentences | 83.0 / 1.9 % | 87.3 / 3.1 % | 87.6 / 3.1 % |
| Accents restored | 57.0 % | 83.6 % | 88.3 % |
| Correct Spanish damaged | 0.03 % | 0.14 % | 0.50 % |

What is left up to 100 % was not touched.

## Keyboard layouts

Same method, with typos generated from each layout. The second figure is what you'd get by assuming QWERTY:

| Layout | English typos fixed | Spanish typos fixed |
|---|---|---|
| AZERTY | 90.3 % (89.4 %) | 92.5 % (89.5 %) |
| QWERTZ | 87.3 % (86.1 %) | 92.6 % (91.7 %) |
| Dvorak | 90.4 % (76.5 %) | 89.3 % (75.9 %) |

Each row uses its own set of random typos, so compare within a row, not between rows.

## Capture in real windows

Measured with version 3.1. Version 3.2 changes the engine and the layout lookup; the capture tests were not repeated.

| Target | Keystrokes | Differences |
|---|---|---|
| Win32 text box, up to 133 keys/s | 1,677 | 0 |
| Chrome, ProseMirror editor | 1,281 | 0 |
| Brave, ProseMirror editor | 710 | 0 |
| Firefox, ProseMirror editor | 710 | 1 word left uncorrected right after focus |

Brave and Firefox also pass a login-form test: user name and password stay intact even when the page moves the focus by itself, and nothing is analysed in the address bar.

**Not tested:** WhatsApp, Discord and Obsidian, nor Edge, Opera and Vivaldi.

## Alternatives considered but not tested

| Option | Why not |
|---|---|
| Hunspell alone | Used to decide which words are valid; it has no context or keyboard model |
| LanguageTool | Needs Java and a server; made to review text, not to correct as you type |
| JamSpell, KenLM | Need a C++ build. HelpMeType uses the same idea as KenLM, with its own n-gram tables |
| Windows Text Services Framework | The official route, but it loads a native DLL into every app, where a bug can crash them |
| Windows 11 autocorrect | According to published guides it only works in compatible apps |
| Espanso and similar | Replace fixed triggers; they don't infer words |
