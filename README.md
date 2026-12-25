<p align="center"><img src="docs/icon.png" width="128" alt="BandApart icon"></p>

# BandApart

**Splits any song into vocals, drums, bass, guitar, piano and the rest.** For Windows 10/11 (64-bit). Greek and English.

Everything runs on your own computer: no account, no uploads, no subscription. BandApart downloads what it needs once and then works without internet.

| | |
|---|---|
| ![Mixer](docs/screenshots/1-mixer.png) | ![Edit](docs/screenshots/2-edit.png) |
| ![Lyrics](docs/screenshots/3-lyrics.png) | ![Mixer, light theme](docs/screenshots/4-mixer-light.png) |

## What it does

- **Separate** – drop MP3, FLAC, WAV, M4A, OGG or video files (or a whole folder) on the window.
- **Mix** – volume, mute, solo and left/right for every instrument, with waveforms.
- **Practise** – loop a part, slow it down without changing the pitch, change the key, play with a metronome.
- **Edit** – select a part of one instrument or of all, then cut, copy, paste, delete or silence it, with undo. Effects with preview: fades, volume, normalize, noise removal, equalizer, compressor, reverb, echo. The separated originals are always kept.
- **Record** – sing or play along; the microphone goes to its own track, lined up with the song.
- **See the music** – tempo, key and chords along the song. **Simple** shows major and minor; **Full** also 7, maj7, m7, sus, 6, add9, dim, aug, power chords and other bass notes (C/E). Click a chord to change it. Chords follow when you change the pitch.
- **Play along** – the **Play** tab shows the chord of now and the next ones with pictures for guitar or piano, suggests where to put the capo, counts 1-2-3-4 before the song starts, and marks intro, verse and chorus: click one to go there, double-click to repeat it. The parts are a guess; right-click one to change it.
- **Chord sheet** – the lyrics with the chords above them, to print or to save as PDF or text.
- **Find my key** – sing for ten seconds (or choose your kind of voice) and get the pitch in which you can sing the song.
- **Split further** – lead and backing vocals, or the drums into kick, snare, toms and cymbals (**Tools** menu). Undo brings the whole track back.
- **Mashup** – the voice of one song over the music of another, with speed and key matched.
- **Karaoke** – press **Karaoke**: the singer goes, the lyrics appear (they are written down from the vocals if there are none) and the song waits at the start. Press **Start** and sing; when you stop, **How well did I sing?** shows a score, every line, and your notes next to the singer's. An octave lower or higher counts as right. Your recording becomes a track in the mixer, and can go into the **karaoke video**. Everything happens on your computer.
- **Export** – separate instruments, karaoke or your own mix, as MP3, FLAC or WAV, or a **karaoke video** (MP4) with the words coloured as they are sung.

| Key | |
|---|---|
| Space | play / pause |
| ← → | 5 seconds back / forward |
| L | loop |
| K | karaoke |
| Ctrl+Z / Ctrl+Y | undo / redo, also with the arrows at the top: edits, splits, chords, lyrics, volumes, mute, solo, speed and pitch |
| Ctrl+X / C / V / A, Delete | cut, copy, paste, select all, delete (Edit tab) |
| R | record (Edit tab) |
| 1–9 / Shift+1–9 | mute / solo an instrument |
| Mouse wheel on the waveforms | zoom (with Shift: move) |

## Models

| Model | Size | Graphics memory (estimate) | |
|---|---|---|---|
| BS-RoFormer SW | 676 MB | 8 GB | best quality |
| BS-RoFormer SW Lite | 336 MB | 4 GB | same network in shorter pieces |
| Kim Vocal 2 | 64 MB | 1 GB | small model for "Remove instruments from the vocals" (right-click a song): what leaked goes back to its own track, with a before/after comparison |
| Mel-RoFormer | 909 MB | about 6 GB | big model for the same job |
| UVR MDX-Net Karaoke 2 | 53 MB | 1 GB | splits lead and backing vocals, only when you ask |
| MDX23C DrumSep | 438 MB | about 4 GB | splits the drums, only when you ask |
| Demucs 6s | 272 MB | 2 GB, or no graphics card | fast; piano is its weak point |

BandApart picks one by your graphics card; you can choose another in the settings. It uses DirectML, so NVIDIA, AMD and Intel cards work.

No separation is perfect: two similar instruments, or two voices, usually stay together.

## Portable

Everything is in the folder of `BandApart.exe`: `tools` (models and engines), `library` (your songs) and `settings.json`. Move the folder and it all moves with it.

## Licences

BandApart is MIT. It downloads these from their own pages and checks each file's SHA-256:

- [ONNX Runtime](https://github.com/microsoft/onnxruntime) (MIT) and [DirectML](https://www.nuget.org/packages/Microsoft.AI.DirectML) (Microsoft licence)
- [FFmpeg](https://ffmpeg.org) (GPL build from [imageio-ffmpeg](https://pypi.org/project/imageio-ffmpeg/)), run as a separate program
- [Demucs](https://github.com/facebookresearch/demucs) (MIT)
- [Whisper](https://github.com/openai/whisper) (MIT) through [Whisper.net](https://github.com/sandrohanea/whisper.net) (MIT)
- [Mel-Band RoFormer vocals](https://huggingface.co/KimberleyJSN/melbandroformer) by Kimberley Jensen (open licence: MIT in most descriptions, GPL-3.0 in some)
- UVR MDX-Net Karaoke 2 from [Ultimate Vocal Remover](https://github.com/Anjok07/ultimatevocalremovergui) (MIT, with credit to UVR and its developers)
- MDX23C DrumSep by aufr33 and jarredou: **no licence is stated for the trained weights**, so use them privately
- BS-RoFormer SW, and Kim Vocal 2 from [Ultimate Vocal Remover](https://github.com/Anjok07/ultimatevocalremovergui): **the trained weights were published without a stated licence**. They are not part of BandApart. Use them privately; Demucs, which you can choose in the settings, is MIT.

It also contains [NAudio](https://github.com/naudio/NAudio) (MIT).

Separate only music you have the right to use.
