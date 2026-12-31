<p align="center"><img src="docs/icon.png" width="128" alt="BandApart icon"></p>

<h1 align="center">BandApart</h1>

<p align="center"><b>Splits any song into vocals, drums, bass, guitar, piano and the rest.</b><br>
Writes down the lyrics and the notes, turns it into karaoke and marks your singing. For Windows 10/11 (64-bit), in Greek and English.</p>

<p align="center">
<a href="https://github.com/polemarxos/BandApart/releases/latest"><b>Download</b></a> ·
<a href="https://polemarxos.github.io/app/bandapart/">Web page</a> ·
<a href="CHANGELOG.md">What's new</a>
</p>

![Mixer with one track for each instrument](docs/screenshots/1-mixer.png)

Everything runs on your own computer: no account, no uploads, no subscription. BandApart downloads what it needs once and then works without internet.

## Lyrics and karaoke

| | |
|---|---|
| ![Karaoke with the lyrics](docs/screenshots/2-karaoke.png) | ![How well did I sing?](docs/screenshots/3-score.png) |
| The words are coloured as they are sung | A score, line by line, next to the singer's notes |

**Lyrics**
- **Create lyrics** listens to the vocals and writes the words down, each with its time. It finds the language by itself, or you choose it: Greek, English, Spanish, Italian, French, German, Portuguese, Turkish, Russian, Japanese or Korean.
- They follow the song in large letters. Click a line to go there.
- Singing is easy to mishear, so read them through: **Edit** corrects the words and the times. **Save LRC** keeps them in a file that other music players can read too.
- The first time it downloads Whisper (about 600 MB). After that it works without internet.

**Karaoke**
1. Press **Karaoke**. The singer goes silent, the lyrics appear and the song waits at the start. If the song has no lyrics yet, they are written first.
2. Press **Start** and sing. Wear headphones, so that the microphone hears only you.
3. Stop, or sing to the end. **How well did I sing?** gives a score for the song and for every line, with your notes next to the singer's. An octave lower or higher counts as right.
4. Your recording stays in the song as a track of its own. Listen to it, sing again, or delete it.

**Auto-tune** corrects the notes of your recording that are off. It follows the notes of the song's own singer, in your octave. One slider goes from natural to the well-known robot voice. Listen before and after; the voice as you sang it is kept, and your score still counts that one.

**Karaoke video** saves an MP4 with the lyrics, without the singer or with your own voice. It also plays on a TV.

Is the song too high or too low? **My key** on the **Play** tab listens to you for ten seconds and suggests the pitch that suits your voice.

## The other instruments

What is not vocals, drums, bass, guitar or piano used to stay together in *Other*. Now BandApart listens to it, finds out what plays there, and gives each instrument its own track: strings, saxophone, trumpet, brass, flute, clarinet, accordion, harmonica, banjo, harp and synthesizer. A song can get up to four of them. What it does not know stays in *Other*.

This happens by itself with every new song if you have a graphics card with 6 GB or more. For a song that is already in the library, use **Tools**, **Split the other instruments**.

Songs that you split on a graphics card with a version before 1.2.1 came out worse than they should. Open one and use **Tools**, **Split this song again**: it comes in as a new song and the old one stays.

It works best with an instrument that stands out, such as a saxophone solo. Instruments of the same family stay together: violins, violas and cellos of an orchestra become one track, *Strings*.

## Sheet music and MIDI

![The notes of the piano as sheet music](docs/screenshots/7-notes.png)

On the **Play** tab press **Notes** and choose an instrument. BandApart listens to its track and writes down what it plays.

- **Sheet music** with key, bars and chord names; the vocals also with the lyrics. Print it or save it as PDF.
- **MIDI** for one instrument, or for all of them in one file, for any music program.
- **MusicXML**, to correct the score in [MuseScore](https://musescore.org) or another notation program.
- **Listen to the notes** plays only what was found, so that you hear what is wrong.

Expect to correct some of it. Bass and drums come out best, then piano. Notes can be missing from full guitar chords. *Other* has many mistakes, because several instruments play there together. The score is always in 4/4 and has no triplets.

## More pictures

| | |
|---|---|
| ![Chords to play along](docs/screenshots/4-play.png) | ![Editing](docs/screenshots/5-edit.png) |
| Play along with chord pictures | Edit one instrument or all of them |

## Install

1. Open the [latest release](https://github.com/polemarxos/BandApart/releases/latest).
2. Take `BandApart-Setup-….exe` (installer) or `BandApart-win-x64.zip` (portable: unzip and run `BandApart.exe`). Nothing else has to be installed.
3. Windows may say it doesn't know the program, because it is not signed: **More info › Run anyway**.

At the first song BandApart downloads a separation model (272–676 MB) that suits your graphics card. After that it tells you when there is a new version and updates itself if you say yes.

**What it needs:** Windows 10 or 11, 64-bit, and a few GB of disk space. A graphics card with 8 GB or more gives the best quality: a 4½-minute song took 43 seconds on an RTX 5070 Ti. Without one it works with the processor, more slowly.

## How to use it

1. Drop a song on the window: MP3, FLAC, WAV, M4A, OGG, a video, or a whole folder.
2. Wait for the separation. The song stays in the library, so this happens only once.
3. Press Play and choose what you want to hear.

## What it does

**Listen and mix**
- Volume, mute, solo and left/right for every instrument, with waveforms.
- Loop a part, slow it down without changing the pitch, change the key, play with a metronome.
- Split further from the **Tools** menu: lead and backing vocals, or the drums into kick, snare, toms and cymbals.
- If piano or guitar leaks into the vocals, **Remove instruments from the vocals** puts it back where it belongs. You can compare before and after.

**Play along**
- The **Play** tab shows the chord of now and the next ones, with pictures for guitar or piano, and suggests where to put the capo. It can count 1-2-3-4 before the song starts.
- Intro, verse and chorus are marked: click one to go there, double-click to repeat it.
- **Simple** shows major and minor chords; **Full** also 7, maj7, m7, sus, 6, add9, dim, aug, power chords and other bass notes (C/E). Chords follow when you change the pitch.
- **Chord sheet**: the lyrics with the chords above them, to print or to save as PDF or text.

**Edit**
- Select a part of one instrument or of all, then cut, copy, paste, delete or silence it.
- Effects with preview: fades, volume, normalize, noise removal, equalizer, compressor, reverb, echo.
- **Auto-tune** for the vocals or your recording. It needs one voice at a time, and corrects notes, not timing. The more a note has to move, the less natural it sounds.
- Record the microphone to its own track, lined up with the song.
- **Mashup**: the voice of one song over the music of another, with speed and key matched.
- Undo and redo for everything. The separated originals are always kept.

**Export**
- Separate instruments, the song without the singer, or your own mix, as MP3, FLAC or WAV.
- Karaoke video as MP4, and the lyrics as LRC.
- The notes as PDF, MIDI or MusicXML.

Chords, parts, notes, lyrics and scores are found by the computer, so they are sometimes wrong. Chords, parts and lyrics can be corrected.

## Keys

| Key | |
|---|---|
| Space | play / pause |
| ← → | 5 seconds back / forward |
| L | loop |
| K | karaoke |
| Ctrl+Z / Ctrl+Y | undo / redo |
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
| MVSep Mega 53, one model for each of 11 instruments | 78 MB each | about 6 GB | splits *Other* |
| Whisper large-v3-turbo | 574 MB | with or without a graphics card | writes the lyrics, only when you ask |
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
- The instrument models of [MVSep Mega 53](https://github.com/ZFTurbo/Music-Source-Separation-Training/releases/tag/v1.0.21) by ZFTurbo, in the [single files](https://huggingface.co/noblebarkrr/BS-Roformer-MVSep-Mega-53-stems) by noblebarkrr: **no licence is stated for the trained weights**, so use them privately
- MDX23C DrumSep by aufr33 and jarredou: **no licence is stated for the trained weights**, so use them privately
- BS-RoFormer SW, and Kim Vocal 2 from [Ultimate Vocal Remover](https://github.com/Anjok07/ultimatevocalremovergui): **the trained weights were published without a stated licence**. They are not part of BandApart. Use them privately; Demucs, which you can choose in the settings, is MIT.

It also contains (licence texts in [LICENCES.txt](LICENCES.txt)):

- [NAudio](https://github.com/naudio/NAudio) (MIT)
- [Basic Pitch](https://github.com/spotify/basic-pitch) by Spotify (Apache 2.0), the small network that hears the notes
- Outlines of music symbols from the font [Bravura](https://github.com/steinbergmedia/bravura) by Steinberg (SIL Open Font License 1.1)

Separate only music you have the right to use.
