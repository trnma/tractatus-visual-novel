# Tractatus — a visual novel

A choice-based visual novel through the complete *Tractatus Logico-Philosophicus*: all 526 numbered propositions and Wittgenstein's preface.
The player character, Anton, reads the book and comments on it.

![Choosing a branch after proposition 2.1](docs/07_choice_2.1.png)

**Play:** download `Tractatus.exe` from the latest release (or build it, see below) and run it. It's a single file with nothing to install, and it runs on Windows 10/11 (needs .NET Framework 4.x, which is built into Windows). Windows SmartScreen may warn about an unsigned app: choose *More info → Run anyway*.

## How it plays

- **The book is the branching structure.** After each proposition you choose where to go next: into its remarks (2.1 → 2.11), past the whole branch, back up to what it remarks on, or open the tree and jump to any number.
- **The ladder** on the left gains a rung for every proposition you read. At 6.54 you choose whether to throw it away. Once it's gone there is no map and no way back.
- **Silence.** Proposition 7 offers no choices. To finish the game you have to do nothing at all for ten seconds.
- **Music and sound** are generated in code as the game runs (no audio files): each of the seven chapters has its own slowly changing theme, and the music fades out at proposition 7.
- Progress saves automatically to `%APPDATA%\TractatusVN\save.txt`.

| Key | Action |
|---|---|
| Space / Enter / click | next text, or take the first choice |
| 1–4 | pick a choice |
| M | tree of propositions |
| ← / Backspace | previous proposition |
| H / right-click | hide the text box |
| S / speaker icon | mute or unmute all sound |
| Esc | menu (text speed, music and sound volume, fullscreen, save & quit) |
| F11 | fullscreen |

## Building

```powershell
powershell -ExecutionPolicy Bypass -File build.ps1            # compile dist\Tractatus.exe
powershell -ExecutionPolicy Bypass -File build.ps1 -Convert   # also regenerate the text from the TeX source
dist\Tractatus.exe --render shots                             # render test screenshots of key scenes to .\shots
dist\Tractatus.exe --audio sound                              # render each chapter theme and sound effect to WAV, with levels in audio_log.txt
```

| Path | What it is |
|---|---|
| `source_text/5740-t.tex` | Project Gutenberg eBook #5740 (LaTeX source, English + German) |
| `tools/convert_tractatus.py` | turns the English part into `data/tractatus_en.txt` (no third-party packages) |
| `src/Book.cs` | loads the text and works out the proposition tree from the numbering |
| `src/TextLayout.cs` | word wrapping, italics, logic symbols, tables, pagination, typewriter reveal |
| `src/Art.cs` | the character, seven chapter backgrounds, the ladder, the redrawn figures (all drawn in code) |
| `src/Script.cs` | Anton's lines (original writing) |
| `src/Audio.cs` | the synthesizer: chapter themes, sound effects, mixer, waveOut playback |
| `src/GameForm.cs` | game flow, choices, map, ladder and silence endings, saving, input |

## Text and rights

- The proposition text is C. K. Ogden's 1922 English translation, taken unaltered from Project Gutenberg #5740. It is public domain in the US. In countries where copyright lasts the author's life plus 70 years, the translation is protected until the end of 2027 (Ogden died in 1957), so check local law before distributing the game outside the US.
- Bertrand Russell's introduction is **not** included (he died in 1970, so it is still under copyright in many countries).
- The eight figures in 5.5423, 5.6331, 6.1203 and 6.36111 are redrawn approximations. The originals exist only as PDFs.
