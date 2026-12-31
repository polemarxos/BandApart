# Changelog

## 1.2.1

- Fixed: wrong separation on graphics cards. DirectML calculated one step of the networks wrongly, in every version so far. The loudest sign was "Strings" and "Other" full of distortion, but vocals, guitar, piano and the rest were affected too. Splitting with the processor was always right.
  - Songs that you split on a graphics card stay as they are. To get the better result: open the song, **Tools**, **Split this song again**. It comes in as a new song, and the old one stays until you delete it.

## 1.2.0

- "Other instruments" is split too, by itself. After the separation BandApart listens to what is left, finds out which instruments play there and gives each its own track: strings, saxophone, trumpet, brass, flute, clarinet, accordion, harmonica, banjo, harp and synthesizer, up to four in a song. What it does not know stays in "Other".
  - It happens with every new song on a computer with a graphics card (6 GB or more). For a song in the library: **Tools**, **Split the other instruments**. You can turn it off in the settings, and undo it for a song.
  - The first time it downloads a small model for each instrument, about 850 MB together.

## 1.1.0

- Notes: BandApart writes down what an instrument plays or a singer sings, as sheet music and as MIDI. Open the **Play** tab and press **Notes**.
  - Sheet music with key, bars, chord names and, for the vocals, the lyrics under the notes. Piano gets two staves, drums their own signs.
  - Print it, save it as PDF, or as MusicXML to correct it in MuseScore.
  - MIDI for one instrument, or for all of them in one file.
  - Listen to the notes to check them, and choose between only the clear notes and the faint ones too.
- Auto-tune, from natural to robot. For your karaoke recording it follows the notes of the song's own singer, in your octave; for any voice it can go to the nearest note that fits the song. Listen before and after, change it again or take it away: the voice as you sang it is kept, and your score still counts that one.

## 1.0.0

First version.

- Splits a song into vocals, drums, bass, guitar, piano and other instruments, on your own computer. On request also into lead and backing vocals, and into kick, snare, toms and cymbals.
- Mixer with volume, mute, solo and left/right for each instrument, loop, speed, pitch and metronome.
- Karaoke: the lyrics, your recording, and "How well did I sing?" with a score for every line. Karaoke video (MP4) without the singer or with your own voice.
- Play along: chord pictures for guitar and piano, capo suggestion, count-in, verse and chorus to click and repeat, and a chord sheet to print or save.
- Chords, tempo and key are found for you. Any chord can be corrected with a click.
- Find my key: sing for ten seconds and get the pitch that suits your voice.
- Mashup: the voice of one song over the music of another, with speed and key matched.
- Editing for one instrument or all together: cut, copy, paste, delete, silence, fades, volume, normalize, noise removal, equalizer, compressor, reverb, echo and microphone recording.
- Undo and redo buttons for everything, also for the sliders.
- Remove instruments from the vocals, for songs where piano or guitar leaks into them, with a before and after comparison.
- Lyrics written from the vocals with their times; they can be corrected and saved as LRC.
- Export to MP3, FLAC and WAV. Greek titles in old MP3 files are shown correctly.
