<p align="center">
  <img src="AICorrector.png" alt="AI Text Corrector logo" width="96">
</p>

<h1 align="center">AI Text Corrector</h1>

<p align="center">
  Fix, rewrite or translate the text you are writing, in any Windows application,<br>
  with one keyboard shortcut and one click.
</p>

---

AI Text Corrector is a small Windows tray application. Select text in any program (a mail
client, a browser, a chat, an editor), press the global shortcut, and the window opens with
your selection already loaded. One click sends it to the AI provider of your choice
(OpenAI, Anthropic Claude, GLM or Groq), and the corrected text can be pasted straight back
where it came from.

```text
select text  ->  press the shortcut  ->  click a correction mode  ->  paste back
```

![Main window](docs/images/main-window.png)

## Contents

- [Features](#features)
- [Requirements](#requirements)
- [Installation](#installation)
- [Updating](#updating)
- [Uninstalling](#uninstalling)
- [Getting started](#getting-started)
- [Daily use](#daily-use)
- [Settings](#settings)
- [AI providers and models](#ai-providers-and-models)
- [Configuration file](#configuration-file)
- [Where your data goes](#where-your-data-goes)
- [Troubleshooting](#troubleshooting)
- [Building from source](#building-from-source)
- [Publishing](#publishing)
- [Project structure](#project-structure)
- [License](#license)

## Features

- **Works in any application.** A global shortcut captures the selected text (the app sends
  `Ctrl+C` for you) and opens the window, which stays on top.
- **Four correction modes**, each driven by an editable prompt: strict correction, correction
  with a light rewrite, professional style, and a custom prompt.
- **Translation** of the result into a language picked from your own list. Add languages by
  typing the first letters of their name, with suggestions from about 280 languages.
- **Four AI providers**: OpenAI, Anthropic (Claude), GLM (Z.ai) and Groq. Switch from a list
  showing only the providers you have a key for.
- **Paste back**: the result is copied to the clipboard and can be pasted into the original
  application, automatically or with one click.
- **Plain text output**: no formatting is ever pasted. An optional ASCII mode strips accents and
  non-ASCII characters.
- **Dictation**: a microphone button in the source box turns your speech into text with
  [Whisper](https://github.com/openai/whisper), running **on your computer** (graphics card if
  available): nothing you say is sent over the internet. Off by default; turn it on in the
  settings.
- **Learn from your mistakes**: the *Correction* button runs a strict correction that shows each
  error in red in your text, followed by its correction in green, and explains the rule on hover.
- **Interface in your language**: English and French are built in. Any other language is
  translated once by the AI, then saved on your computer.
- **Character-level undo** in the source box: `Ctrl+Z` goes back one keystroke at a time and also
  undoes text loaded by the app.
- **Lives in the notification area** and can start with Windows.
- **Single self-installing executable**: run it to install, run a newer one to update. No
  administrator rights needed.

## Requirements

- Windows 10 or Windows 11, 64-bit.
- The [.NET 8 Desktop Runtime](https://dotnet.microsoft.com/download/dotnet/8.0) (x64). If it is
  missing, Windows shows a dialog with a download link the first time you start the app.
- An API key for at least one supported provider (see [AI providers and models](#ai-providers-and-models)).

## Installation

1. Download **`AiTextCorrector.exe`** from the
   [latest release](https://github.com/JMMaupin/AiTextCorrector/releases/latest).
2. Run it. The executable is not code-signed, so Windows SmartScreen may show
   *"Windows protected your PC"*: click **More info**, then **Run anyway**.
3. The installation window opens:

   ![Installation window](docs/images/setup.png)

   - **Install** copies the application for your Windows account only, with no administrator
     rights, to `%LOCALAPPDATA%\Programs\AiTextCorrector`. It adds an **AI Text Corrector**
     shortcut to the Start menu and an entry in *Settings > Apps > Installed apps*. Leave
     **Start with Windows** checked to have the shortcut available as soon as you log in.
   - **Run without installing** starts this copy as is; nothing is written to your computer
     apart from your settings.
4. Once installed, the app starts and a notification reminds you of the shortcut.

## Updating

Download the newer `AiTextCorrector.exe` and run it. The app detects the installed version and:

| Downloaded executable | What happens |
| --- | --- |
| Newer than the installed version | The running instance is closed, the installed executable is replaced, and the new version starts. A notification confirms the update. |
| Same version, different build | Treated as an update. |
| Same build, or older | The installed version is started; it is never downgraded. |

Your settings, prompts, languages and API keys are kept.

## Uninstalling

Open *Settings > Apps > Installed apps*, find **AI Text Corrector** and choose **Uninstall**.
You can also run:

```bat
"%LOCALAPPDATA%\Programs\AiTextCorrector\AiTextCorrector.exe" --uninstall
```

The app asks for confirmation, then whether to **also delete your settings, API keys and the
voice models of the default folder** (`%LOCALAPPDATA%\AiTextCorrector`; a models folder you chose
yourself is never touched). The
default answer is **No**: choose it if you may reinstall later, since deleting the API keys
cannot be undone. It then closes any running instance and removes its files, the Start menu
shortcut, the startup entry and the *Installed apps* entry.

## Getting started

1. Click the **gear** button at the top right of the window.
2. Open the **API keys** tab, paste the key of at least one provider, and click **Save**.
3. Pick the provider in the **Provider** list.
4. Optional: in the **Shortcut** tab, choose another global shortcut. The default is
   **`Ctrl+Shift+Space`**.

You are ready: select some text anywhere, press the shortcut, and click a correction button.

## Daily use

### Typical flow

1. Select text in any application.
2. Press the global shortcut. The window opens with the selection in the **source** box (left).
   If nothing is selected, the app uses text you copied in the last 5 seconds, if any.
3. Click a correction mode. The result appears in the **result** box (right) and, by default,
   is copied to the clipboard.
4. Click **Paste back into the app** to paste the result back into the original application, or
   enable **Paste back automatically** to do it without the extra click.

You can also type or paste text directly into the source box.

### The main window

![Main window, empty](docs/images/main-window-empty.png)

Labels below are those of the English interface; the [interface language](#language) is set in
the settings. Here is what each control does:

| Label | Action |
| --- | --- |
| **Provider** | AI provider used for the next correction or translation. |
| **Auto copy after correction** | Copy each result to the clipboard (on by default). |
| **Plain ASCII mode** | Remove accents and every non-ASCII character from the result. |
| **Paste back automatically** | Paste each result back into the original application automatically. |
| Gear button | Open the [settings](#settings). |
| Clipboard button | Load the clipboard into the source box (tooltip **Paste from clipboard**). |
| **Clear** | Clear the box above which it sits. |
| Microphone button | [Dictate](#dictation) into the source box, at the cursor. |
| Send button | Paste the source text back into the original application as it is, without correction: the quickest way to type a dictation there. |
| **Correction** | Strict correction that also shows each error in red and its correction in green in the source box, explained on hover (see [Explain](#explain-learn-from-your-mistakes)). |
| **Copy result** | Copy the result to the clipboard. |
| **Paste back into the app** | Paste the result into the application you came from. |
| **Strict correction** | Fix spelling, grammar and punctuation only, without rephrasing. |
| **Correction + rewording** | Fix, then lightly rephrase for a smoother text. |
| **Professional version** | Fix, then rewrite in a professional, concise style. |
| **Custom prompt** | Run your own custom prompt. |
| **Translate** | Translate the result into the language selected next to it. |

The three check boxes apply to the current session and are reset to their defaults at each start.

All correction prompts ask the AI to keep the text in its original language, so a French text
stays French. Every prompt can be changed in [Settings > Prompts](#prompts).

### Dictation

![Dictation, listening](docs/images/dictation.png)

Click the microphone button, speak, then click it again: the text is inserted at the cursor of the
source box, replacing the selection if there is one. The status bar shows the elapsed time while
you speak, then how long the transcription took and whether it ran on the GPU or the CPU. Hiding
the window or opening the settings while listening cancels the dictation. A recording stops by
itself after 10 minutes.

While you speak, a panel under the source box shows:

- **the microphone level**, which moves as soon as the microphone hears you. If it hears nothing
  for 3 seconds (muted, or another input device chosen in Windows), or stops sending sound
  (unplugged), the panel says so right away, instead of you finding out after a long paragraph;
- **the words recognized so far**, updated about every second: settled sentences in normal text,
  the sentence in progress greyed out, as it may still change. This is only a preview: when you
  stop, the whole recording is transcribed in one pass, as before, and that text is inserted. Each
  preview pass only handles the last few seconds, so it stays quick (about 0.2 s on a graphics
  card); on a computer without one, passes are spaced out so as not to keep the processor busy.

![Dictation inserted](docs/images/dictation-inserted.png)

The words listed in [Settings > Voice](#voice) for the spoken language are removed from every
dictation, lengthened or not: by default "euh", "heu", "hum", "hm" and "hein" in French, "uh",
"um", "uhm", "erm" and "hm" in English. Other spoken fillers ("bon", "alors", "bref", "voilà") are real words that only the
meaning of the sentence can sort out: **Correction + rewrite** or **Professional** removes them.

To type a dictation into another application: put the cursor where the text goes, press the
shortcut, dictate, then click the send button next to the microphone. The text is pasted there
as it is, without going through a correction.

Speech recognition uses [Whisper](https://github.com/openai/whisper), an open-source model by
OpenAI, run locally by [whisper.cpp](https://github.com/ggml-org/whisper.cpp). Dictation is
**off by default**: tick **Speech recognition** in [Settings > Voice](#voice) to show the
microphone button. The first time, ticking it downloads the model (1.7 GB) right away.

**Graphics card memory.** The application stays in the notification area all day, so the model
is not kept in memory permanently:

1. It is loaded when you click the microphone, **while you speak**: the time you spend talking
   hides the loading time (under a second on a recent graphics card).
2. It stays loaded for the next dictations, which are then almost instant.
3. It is freed after the delay chosen in [Settings > Voice](#voice) without dictation (5 minutes
   by default). The status bar says when it happens.

The speech engine is chosen for each computer, from what its hardware and drivers allow; the
[Voice](#voice) tab shows the graphics card found and the engine used:

| Computer | Engine | Dictation (Turbo, a few sentences) |
| --- | --- | --- |
| NVIDIA card with the [CUDA Toolkit](https://developer.nvidia.com/cuda-downloads) 12 or 13 installed | NVIDIA CUDA | about 0.2 s |
| Any graphics card whose driver provides Vulkan (NVIDIA, AMD, Intel, integrated chips included) | Vulkan | about 0.3 s on a recent card, a few seconds on an integrated chip |
| No usable graphics card | CPU (or CPU without AVX on processors from before 2013) | 10 to 20 s |

Only the engines the computer can run are downloaded, the fastest first, with the next ones kept
as fallbacks: if CUDA fails to start (driver updated, toolkit removed), Vulkan takes over, then the
processor. If CUDA is installed later, the Voice tab offers to download its engine; it is used
after restarting the application.

### Explain: learn from your mistakes

Click **Correction**, next to **Clear** in the source box:

- the corrected text appears on the right as usual;
- the source box shows your text corrected like a teacher's pen: each wrong word in red,
  followed by its correction in green;
- hover a correction to see the error, its category, the rule and a short explanation, written
  in the language of the text;
- click anywhere in the text to go back to editing it. Changing the text also removes the marks,
  since they would no longer match.

The button always runs a strict correction: rewriting modes change almost every sentence, which
would turn the whole text red. **Strict correction** gives the same correction without the marks.
With **Correction**, **Paste back automatically** is skipped so that the window stays open for
reading.

How it works: the AI returns the corrected text and the list of errors with their explanations.
The app then compares your text with the corrected one word by word to place each mark exactly,
rather than relying on positions given by the AI. Keep in mind that explanations are written by
the AI: they are usually right for spelling and agreement, but a rule can occasionally be
misnamed. If the answer cannot be used (missing or invalid list), the app falls back to a plain
correction and says so in the status bar.

![Explain mode](docs/images/explain.png)

### Translation

- Choose the target language in the list next to **Translate**, then click **Translate**.
  The text in the result box is translated, including any manual edits you made. If the
  result box is empty, the source text is translated directly.
- The translation replaces the result, and the auto copy and paste back options apply as for
  a correction.
- **+** turns the list into a search field. Type the first letters of a language name, then
  press `Enter` or click a suggestion. The search understands three names for each language:
  English (`ger` finds German), native (`deu` finds German through *Deutsch*) and the language
  of your Windows regional settings (`all` finds German through *allemand* on a French system).
  A name that is not in the catalogue, such as *Brazilian Portuguese*, is accepted as typed.
- The **trash** button removes the selected language. The last language cannot be removed.
- The list starts with English and Spanish. It and the last language used are remembered.

### Undo in the source box

- `Ctrl+Z` undoes one change at a time: one typed character, one deletion, one paste. Text
  loaded by the shortcut and the **Clear** button can be undone too.
- `Ctrl+Y` or `Ctrl+Shift+Z` redoes.

### Notification area and startup

- Closing (✕) or minimizing the window hides it in the notification area; the shortcut keeps
  working.
- Double-click the tray icon to show the window. Its menu offers **Open**,
  **Run with Windows** (start at logon) and **Quit** (quit the application).
- Starting the application a second time shows the window of the instance already running.

![Notification area menu](docs/images/tray-menu.png)

## Settings

The gear button opens the settings window. Its first five tabs are saved together with **Save**;
**Cancel** or `Esc` discards every change. If a tab contains an invalid value, **Save** brings
that tab to the front and explains the problem; nothing is written until it is fixed.

### Shortcut

![Shortcut tab](docs/images/settings-shortcut.png)

Click the field, then press the combination you want: at least one modifier (`Ctrl`, `Shift`,
`Alt` or `Win`) plus a key. The field turns green if the combination is free, or red if another
application or Windows already uses it.

### API keys

![API keys tab](docs/images/settings-api-keys.png)

One field per provider. Leave a field empty to keep the saved key, type a value to replace it,
or click **Clear** to delete it when you save (**Restore** cancels the deletion). Saved keys are
never displayed. If an environment variable overrides a key, the tab says so.

### Prompts

![Prompts tab](docs/images/settings-prompts.png)

The instruction sent to the AI by each button at the bottom of the main window: the four
correction modes and **Translate**. **Reset** restores the default text of one prompt. In the
translation prompt, `{language}` is replaced by the selected target language; if you remove it,
the target language is appended automatically.

### Language

![Language tab](docs/images/settings-language.png)

Language of the windows and messages. **English** and **French** are built in. At the first
start, the app uses French if Windows is in French, and English otherwise. The new language
applies as soon as you click **Save**, without restarting.

To use another language:

1. Click **+** next to the list, type the first letters of the language as for
   [translation](#translation), then press `Enter` or click a suggestion.
2. Check the request, then click **Translate**. The app sends the English phrases of the
   interface (about 140 short texts, never your own text) to the provider selected in the main
   window, in a few requests, and shows the progress.
3. The language is added to the list and selected. Click **Save** to switch to it. It is reused
   at every start, with no further AI call.

Each translation is saved in `%APPDATA%\AiTextCorrector\Languages\<Language>.json`, with the
English source of every phrase. A phrase the AI did not translate correctly, for example one that
lost a `{0}` placeholder, stays in English. After an update that adds or changes phrases, the tab
shows how many are missing and a **Translate missing phrases** button, which translates only
those. You can fix a phrase by editing the file while the application is closed; deleting the
file removes the language from the list.

### Voice

![Voice tab](docs/images/settings-voice.png)

Settings of the [dictation](#dictation).

- **Speech recognition**: off by default. When ticked, the microphone button appears in the source
  box. If the selected model is not on the computer yet, ticking the box downloads it
  immediately, with its progress shown in the tab; **Save** waits for the end of the download,
  and **Cancel** pauses it. Unticking it hides the button and frees the model from memory.
- **Models folder**: where the models are stored, by default
  `%LOCALAPPDATA%\AiTextCorrector\Models`, the standard Windows location for an application's
  large local data. Change it if that drive lacks space. Each model gets a subfolder named after
  it, which also holds its speech engine, for example `G:\AI Models\Whisper Large v3 Turbo`.
  Deleting that subfolder removes the model entirely. The folder sits above the checkbox and can be
  changed while speech recognition is off: choose it before ticking the box, which starts the
  download. Changing it later does not move the models already downloaded: move their subfolder
  yourself, or download them again.
- **Model**:

  | Model | Download | Use |
  | --- | --- | --- |
  | Whisper Large v3 Turbo | 1.6 GB | Fast and accurate. Recommended with a graphics card having 4 GB of memory or more. |
  | Whisper Large v3 Turbo compact | 0.6 GB | Same model, compressed: recommended otherwise. |
  | Whisper Large v3 | 3.1 GB | The most accurate, about twice as slow as Turbo. |

  The model suited to the computer is marked "recommended" in the list, and selected the first time
  speech recognition is ticked.

  **Download** fetches the model from [Hugging Face](https://huggingface.co/ggerganov/whisper.cpp)
  and the speech engines this computer can run (the
  [Whisper.net](https://github.com/sandrohanea/whisper.net) runtimes: CUDA 13 143 MB or CUDA 12
  250 MB, Vulkan 37 MB, CPU 18 MB) from [NuGet](https://www.nuget.org/). Every file is checked against its published checksum before
  it is used. A download can be cancelled and resumes where it stopped; it starts immediately,
  without waiting for **Save**.
- **Words removed from dictation**: comma-separated words or expressions removed from every
  dictation on this computer, without AI. There is one list per spoken language, since a filler
  in one language can be a real word in another ("um" means "a" in Portuguese): the field shows the list of the
  spoken language chosen above. With automatic detection, the list of the detected language
  applies, and the field is greyed out: choose a spoken language to edit its list. By default:

  | Language | Words |
  | --- | --- |
  | French | euh, heu, hum, hm, hein |
  | English | uh, um, uhm, erm, hm |
  | German | äh, ähm, öhm, hm |
  | Spanish | eh, ehm, em, hm |
  | Italian | ehm, uhm, hm |
  | Portuguese | ãh, ahn, hum, hm |
  | Dutch | eh, ehm, uh, uhm, hm |

  A word is removed
  only when whole ("eu" stays in "heure"), with its lengthened forms ("euh" also covers "euuuh",
  "hm" covers "hmmm") and the comma that follows; a word opening a sentence passes its capital to
  the next one. Avoid words that also have a meaning in writing, such as "bon" or "alors": they
  would be removed everywhere.
- **Spoken language**: French by default. **Detect automatically** suits a mix of languages, but is
  less reliable on short sentences.
- **Free the graphics card memory**: right after each dictation, after 1, 5 (default), 15 or 60
  minutes without dictation, or never.

### About

![About tab](docs/images/settings-about.png)

The author of the application, AI Text Corrector by diJMedia Jean-Marie Maupin, and a link to
this project on GitHub, opened in your browser.

## AI providers and models

| Provider | Default model | Model field in the configuration | Environment variable for the key |
| --- | --- | --- | --- |
| OpenAI | `gpt-4.1-mini` | `Model` | `OPENAI_API_KEY` |
| Anthropic (Claude) | `claude-sonnet-4-6` | `AnthropicModel` | `AITEXTCORRECTOR_ANTHROPIC_API_KEY` |
| GLM (Z.ai) | `glm-4.6` | `GlmModel` | `AITEXTCORRECTOR_GLM_API_KEY` |
| Groq | `openai/gpt-oss-120b` | `GroqModel` | `AITEXTCORRECTOR_GROQ_API_KEY` |

- The **Provider** list only shows providers that have a key.
- GLM and Groq are called through their OpenAI-compatible endpoints
  (`https://api.z.ai/api/paas/v4` and `https://api.groq.com/openai/v1`).
- To use another model, change the matching field in the [configuration file](#configuration-file).
  Groq models retired by Groq are replaced automatically at startup by their official successor.
- Anthropic answers are limited to 1,200 output tokens, roughly two pages of text.

## Configuration file

Settings are stored in `%APPDATA%\AiTextCorrector\appsettings.json`. The file is created at the
first start and rewritten when you change a setting in the app, so **edit it only while the
application is closed** (use *Quit* in the tray menu).

```json
{
  "Provider": "Groq",
  "Model": "gpt-4.1-mini",
  "AnthropicModel": "claude-sonnet-4-6",
  "GlmModel": "glm-4.6",
  "GroqModel": "openai/gpt-oss-120b",
  "TranslationLanguages": [ "English", "Spanish" ],
  "TranslationLanguage": "English",
  "UiLanguage": "French",
  "Hotkey": { "Ctrl": true, "Shift": true, "Alt": false, "Win": false, "Key": "Space" },
  "Prompts": {
    "StrictCorrection": "Fix only spelling, grammar, punctuation and agreement errors. ...",
    "CorrectionAndRewrite": "Fix spelling, grammar and punctuation, then lightly rephrase ...",
    "ProfessionalStyle": "Correct the text, then rewrite it in a professional, clear ...",
    "CustomPrompt": "Correct this text and keep it in its original language. ...",
    "Translation": "Translate this text into {language}. ..."
  }
}
```

| Field | Meaning |
| --- | --- |
| `Provider` | Active provider: `OpenAI`, `Anthropic`, `GLM` or `Groq`. |
| `Model`, `AnthropicModel`, `GlmModel`, `GroqModel` | Model used for each provider. |
| `TranslationLanguages` | Target languages offered next to **Translate**, in display order. |
| `TranslationLanguage` | Last target language used. |
| `UiLanguage` | [Interface language](#language), by its English name: `English`, `French`, or a language translated on this computer. |
| `Hotkey` | Global shortcut. `Key` is a [WPF `Key` name](https://learn.microsoft.com/dotnet/api/system.windows.input.key) such as `Space`, `K` or `F2`. |
| `Prompts` | Instruction of each button, also editable in **Settings > Prompts**. |
| `Voice` | [Dictation](#voice): `Enabled` (`false` by default), `ModelFolder`, `Model` (`large-v3-turbo`, `large-v3-turbo-q5_0` or `large-v3`), `Language` (ISO code such as `fr`, or `auto`), `RemovedWordsByLanguage` (words removed from dictation, one list per language code) and `UnloadAfterMinutes` (`0` right after each dictation, `-1` never). |

API keys are not stored in this file (see below).

## Where your data goes

- **Text**: when you click a correction or translation button, the text and the matching prompt
  are sent to the API of the selected provider, and nothing else. The application has no
  telemetry, no account and no other network access. Translating the interface into a new
  language sends only the English phrases of the interface, never your text.
- **Voice**: dictation runs entirely on your computer. The recording stays in memory and is
  discarded after the transcription; nothing is written to disk or sent over the network. The
  only network access is the one-time download of the model and engine.
- **API keys** are stored in the Windows registry of your account, under
  `HKEY_CURRENT_USER\Software\AiTextCorrector` (values `OpenAiApiKey`, `AnthropicApiKey`,
  `GlmApiKey`, `GroqApiKey`). They are **encrypted with Windows DPAPI**, tied to your Windows
  account: a copy or export of the registry does not reveal them, and they cannot be read from
  another account or another computer (you then have to enter them again). DPAPI does not protect
  them from a program running in your own session. Keys saved in plain text by version 1.5.0 or
  earlier are encrypted the first time the application starts. An environment variable listed [above](#ai-providers-and-models), when defined,
  takes precedence over the registry.
- **Settings** are in `%APPDATA%\AiTextCorrector\appsettings.json`, and interface translations in
  `%APPDATA%\AiTextCorrector\Languages`.
- **Installed files** are in `%LOCALAPPDATA%\Programs\AiTextCorrector`. The voice models and
  their engine are in `%LOCALAPPDATA%\AiTextCorrector\Models`, or in the folder chosen in
  **Settings > Voice**.

## Troubleshooting

**The shortcut does nothing.**
Another application already uses it; the status bar says so at startup. Choose another
combination in **Settings > Shortcut**, which tells you whether it is free.

**The window opens with the previous text instead of my selection.**
The app copies the selection by sending `Ctrl+C` to the active window. Slow applications are
given up to 2 seconds, and the window updates as soon as the copy arrives. If it still fails,
press `Ctrl+C` yourself before the shortcut. Windows does not let a normal application send
keystrokes to an application running as administrator: for those, copy manually, or run AI
Text Corrector as administrator too.

**"API error: ..." in the status bar.**
Check the key in **Settings > API keys** and the credit on your provider account. If the
message mentions an unknown or decommissioned model, set a current model in the
[configuration file](#configuration-file).

**A provider is missing from the list.**
It has no key. Add one in **Settings > API keys**.

**The result is cut off with Claude.**
Anthropic answers are limited to 1,200 output tokens; split very long texts.

**Windows asks to install .NET, or SmartScreen blocks the executable.**
See [Requirements](#requirements) and [Installation](#installation).

## Building from source

Prerequisites: Windows, the [.NET 8 SDK](https://dotnet.microsoft.com/download) or later, and
optionally Visual Studio 2022 or VS Code with the C# extension.

```bat
git clone https://github.com/JMMaupin/AiTextCorrector.git
cd AiTextCorrector
dotnet build AiTextCorrector.sln
dotnet run --project AiTextCorrector
```

Development builds (`dotnet build`, `dotnet run`, Visual Studio) go to `AiTextCorrector\obj\Dev`,
so that `bin` only holds the published executable. They never show the installation window: only
the published single-file executable installs itself. They use the same settings and API keys as
the installed application.

The application is a WPF (.NET 8) program using [WPF-UI](https://github.com/lepoco/wpfui) for
the Fluent design, and the official OpenAI and Anthropic .NET SDKs.

## Publishing

To build the distributable executable yourself:

```bat
dotnet publish AiTextCorrector/AiTextCorrector.csproj -c Release /p:PublishProfile=Portable
```

The result is `AiTextCorrector\bin\Publish\Portable\AiTextCorrector.exe`: a single
framework-dependent file for Windows x64 (about 16 MB) that needs the .NET 8 Desktop Runtime.
This one file is all you need to distribute; it installs and updates itself.

### Versioning

The version follows [Semantic Versioning](https://semver.org) (`MAJOR.MINOR.PATCH`); its single
source is `<Version>` in `AiTextCorrector/AiTextCorrector.csproj`.

| Increment | When |
| --- | --- |
| `+0.0.1` | Fixes and adjustments |
| `+0.1.0` | Release with new features |
| `+1.0.0` | Major change, such as a redesigned main window |

Every release attaches `AiTextCorrector.exe` under the same file name, so this link always
downloads the latest version:
`https://github.com/JMMaupin/AiTextCorrector/releases/latest/download/AiTextCorrector.exe`

## Project structure

```text
AiTextCorrector.sln
LICENSE                      MIT License
THIRD-PARTY-NOTICES.md       Licenses of the bundled open-source components
docs/images/                 Screenshots used in this README
AiTextCorrector/
  App.xaml(.cs)              Startup, single instance, install and update check
  MainWindow.xaml(.cs)       Main window, global shortcut, clipboard, actions
  MainWindow.Dictation.cs    Microphone button: recording, transcription, insertion
  AppInfo.cs                 Product name and version, read from the project file
  Controls/                  Language search box, character-level undo, annotated text
  Interop/                   Win32 calls: shortcut, keyboard input, Start menu shortcut
  Localization/              Interface texts: English reference table, built-in French,
                             AI translations saved on the computer
  Models/AppConfig.cs        Configuration model and default prompts
  Services/                  AI providers, clipboard, selection capture, configuration,
                             API key storage, language catalogue, start with Windows
  Services/Voice/            Dictation: microphone, Whisper model download and GPU lifecycle
  Settings/                  Settings window and its tabs
  Setup/                     Self-installation, update and uninstallation
  Properties/PublishProfiles/Portable.pubxml   Single-file publish profile
```

## License

AI Text Corrector is released under the [MIT License](LICENSE): you may use, copy, modify,
merge, publish, distribute, sublicense and sell it, including in closed-source products, as long
as the copyright notice and the license text are kept. It comes with no warranty.

The executable bundles open-source components that are also under the MIT License; their
notices are listed in [THIRD-PARTY-NOTICES.md](THIRD-PARTY-NOTICES.md). Both files are attached
to every release.
