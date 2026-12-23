<div align="center">

<img src="src/LiveCaptions-Translator.ico" width="128" height="128" alt="LiveCaptions-Translator Icon"/>

# LiveCaptions Translator

<a href="https://trendshift.io/repositories/14278" target="_blank"><img src="https://trendshift.io/api/badge/repositories/14278" alt="SakiRinn%2FLiveCaptions-Translator | Trendshift" style="width: 250px; height: 55px;" width="250" height="55"/></a>

### *Real-time audio/speech translation tool based on Windows LiveCaptions*

[![Master Build](https://github.com/SakiRinn/LiveCaptions-Translator/actions/workflows/dotnet-build.yml/badge.svg?branch=master)](https://github.com/SakiRinn/LiveCaptions-Translator/actions/workflows/dotnet-build.yml)
[![GitHub Release](https://img.shields.io/github/v/release/SakiRinn/LiveCaptions-Translator?label=Latest&color=yellow)](https://github.com/SakiRinn/LiveCaptions-Translator/releases/latest)
[![Windows 11](https://img.shields.io/badge/platform-Windows11-blue?logo=windows11&style=&color=1E9BFA)](https://www.microsoft.com/en-us/software-download/windows11)
[![GitHub License](https://img.shields.io/github/license/SakiRinn/LiveCaptions-Translator)](https://github.com/SakiRinn/LiveCaptions-Translator/blob/master/LICENSE)
[![GitHub Stars](https://img.shields.io/github/stars/SakiRinn/LiveCaptions-Translator)](https://github.com/SakiRinn/LiveCaptions-Translator/stargazers)

**English** | [中文](README_zh-CN.md)

</div>

## About this fork

This fork collects improvements of the translation and the usability from other forks and open pull requests of [SakiRinn/LiveCaptions-Translator](https://github.com/SakiRinn/LiveCaptions-Translator). Some were taken over as they are, most were written anew after the idea of the linked fork. Thanks to all of their authors!

**Translation**

| What | From |
| --- | --- |
| Finished sentences are never cancelled and always appear in the order in which they were spoken | [AG-0814](https://github.com/AG-0814/LiveCaptions-Translator), [hsuallan](https://github.com/hsuallan/LiveCaptions-Translator), [GoldBro233](https://github.com/GoldBro233/LiveCaptions-Translator), [SelmCheney](https://github.com/SelmCheney/LiveCaptions-Translator) |
| Sentences that LiveCaptions finishes at the same moment are all translated | [#287](https://github.com/SakiRinn/LiveCaptions-Translator/pull/287) |
| Very long sentences are split at commas and between clauses, with rules for Japanese, Chinese and English | [AG-0814](https://github.com/AG-0814/LiveCaptions-Translator) |
| The answer of a language model is shown while it is being written | [dengjie86](https://github.com/dengjie86/LiveCaptions-Translator), [Disya123](https://github.com/Disya123/LiveCaptions-Translator-AI), [GoldBro233](https://github.com/GoldBro233/LiveCaptions-Translator), [flyzhouyc](https://github.com/flyzhouyc/LiveCaptions-Translator) |
| Glossary for names and special terms, and corrections of the translation | [dengjie86](https://github.com/dengjie86/LiveCaptions-Translator), [birowsi](https://github.com/birowsi/LiveCaptions-Translator), [siqing319](https://github.com/siqing319/LiveCaptions-Translator), [Xzonn](https://github.com/Xzonn/LiveCaptionsTranslator) |
| Answers in the source language are noticed and requested again; prompts name the language ("English" instead of "en-US") | [Sky-lll27](https://github.com/Sky-lll27/LiveCaptions-Translator) |
| The context is sent in the right order, including the last finished sentence | [Disya123](https://github.com/Disya123/LiveCaptions-Translator-AI) |
| `2.5` does not end a sentence, and fillers such as "um" and "えーと" are left out | [AG-0814](https://github.com/AG-0814/LiveCaptions-Translator) |
| "Only complete sentences" mode without previews | [AG-0814](https://github.com/AG-0814/LiveCaptions-Translator), [gordonliu2008](https://github.com/gordonliu2008/LiveCaptions-Translator), [jtex3797](https://github.com/jtex3797/LiveCaptions-Translator) |
| A translation is reused when only the full stop was added | [czyczk](https://github.com/czyczk/LiveCaptions-Translator), [GoldBro233](https://github.com/GoldBro233/LiveCaptions-Translator) |
| An own prompt for every API config | [lss717](https://github.com/lss717/LiveCaptions-Translator) |
| Optional Google fallback, adjustable timeout | [birowsi](https://github.com/birowsi/LiveCaptions-Translator), [AG-0814](https://github.com/AG-0814/LiveCaptions-Translator), [penguinpanda](https://github.com/penguinpanda/LiveCaptions-Translator) |
| No more random 401 errors, thinking is turned off for more models | [#286](https://github.com/SakiRinn/LiveCaptions-Translator/pull/286), [#302](https://github.com/SakiRinn/LiveCaptions-Translator/pull/302) |
| Braces in the prompt no longer make every translation fail; `{text}` and `{language}` work as well | this fork |

**Usability**

| What | From |
| --- | --- |
| LiveCaptions is hidden without minimizing it, which can crash it since Windows 11 24H2 | [sepuhMazda](https://github.com/sepuhMazda/LiveCaptions-Translator-Private) |
| The overlay window opens again on the next start and keeps its layout and width | [Courtoisrl](https://github.com/Courtoisrl/LiveCaptions-Translator) |
| Windows stay on the second monitor | [birowsi](https://github.com/birowsi/LiveCaptions-Translator) |
| Overlay: text alignment, clears itself after some silence | [penguinpanda](https://github.com/penguinpanda/LiveCaptions-Translator), [sF3kL9aP7jTm](https://github.com/sF3kL9aP7jTm/LiveCaptions-Translator) |
| Global hotkeys: <kbd>Ctrl</kbd>+<kbd>Shift</kbd>+<kbd>F9</kbd> overlay window, <kbd>F10</kbd> click-through on/off, <kbd>F11</kbd> pause, <kbd>F12</kbd> end the sentence | [eatfio](https://github.com/eatfio/LiveCaptions-Translator), [GoldBro233](https://github.com/GoldBro233/LiveCaptions-Translator) |
| Button to end a sentence by hand, splitter between the captions, narrower main window | [#292](https://github.com/SakiRinn/LiveCaptions-Translator/pull/292), [#268](https://github.com/SakiRinn/LiveCaptions-Translator/pull/268), [#267](https://github.com/SakiRinn/LiveCaptions-Translator/pull/267) |
| "Test" button for every API, errors with the reason given by the API | [penguinpanda](https://github.com/penguinpanda/LiveCaptions-Translator) |
| Export as subtitles (SRT), CSV in chronological order | [sepuhMazda](https://github.com/sepuhMazda/LiveCaptions-Translator-Private), [SelmCheney](https://github.com/SelmCheney/LiveCaptions-Translator) |
| Minimize to the tray | [penguinpanda](https://github.com/penguinpanda/LiveCaptions-Translator), [Courtoisrl](https://github.com/Courtoisrl/LiveCaptions-Translator) |
| Settings and history are always kept next to the program | [#288](https://github.com/SakiRinn/LiveCaptions-Translator/pull/288), [Sky-lll27](https://github.com/Sky-lll27/LiveCaptions-Translator) |

**Glossary**

One entry per line in *Setting → More Settings → Glossary*. Only the terms that occur in a sentence are sent along with it.

```
スーパーチャット | スパチャ = Super Chat
stream points => Channel Points
```

`=` tells the API how to translate a term, `=>` replaces words in the finished translation.

**Rules for splitting**

The built-in rules are in [`SplitRules.cs`](src/utils/SplitRules.cs). To change them for a language, put a `split_rules.json` next to the program. The words are regular expressions.

```json
{
  "ja": {
    "SplitBefore": ["それで", "そして", "だから"],
    "SplitAfter": ["けど", "ので"],
    "Fillers": ["えーと", "あのー"],
    "SplitPunctuation": "、,",
    "MinHeadChars": 15,
    "HardSplitChars": 60
  }
}
```

**Build and test**

```
dotnet publish LiveCaptionsTranslator.csproj -c Release -r win-x64 --self-contained false -o publish
dotnet test tests/LiveCaptionsTranslator.Tests.csproj
```

## Overview

**✨ LiveCaptions Translator = Windows LiveCaptions + Translate API ✨**

This is a lightweight tool that seamlessly integrates translation APIs with Windows Live Captions, enabling real-time speech translation without requiring a Copilot+ PC.

Windows' built-in LiveCaptions is easy to use, uses few resources, and has extremely high recognition accuracy. If empowering it with the awesome translation capabilities of LLMs, you will get... possibly the best real-time translator available to date!

**🚀 Quick Start:** Download `LiveCaptionsTranslator-win-x64.exe` from the [releases of this fork](https://github.com/resirch/LiveCaptions-Translator/releases/latest) and start with a single click! (The original program is in the [releases of SakiRinn](https://github.com/SakiRinn/LiveCaptions-Translator/releases).)

<div align="center">
  <img src="images/preview.png" alt="Preview of LiveCaptions Translator" width="90%" />
  <br>
  <em style="font-size:80%">Preview of LiveCaptions Translator</em>
  <br>
</div>

## Features

- **🔄 Seamless Integration**

  Automatically invokes Windows LiveCaptions without opening separate windows. Provides a unified experience for real-time audio/speech translation.

  After your first use, Windows LiveCaptions will be hidden by default. You can show it again in the settings.

  <div align="center">
    <img src="images/show_livecaptions.png" alt="LiveCaptions Show/Hide button" width="90%" />
    <br>
    <em style="font-size:80%">LiveCaptions Show/Hide button</em>
    <br>
  </div>

  By enabling the ***Include microphone audio*** option in the setting of Windows LiveCaptions, you can achieve real-time speech translation!
  > ⚠️ **IMPORTANT:** You must change the source language in Windows LiveCaptions!

- **🎨 Modern Interface**

  Easy-to-use and clean Fluent UI aligned with modern Windows aesthetics.

  It can automatically switches between light and dark themes 🌓 based on the system setting.

- **🌐 Multiple Translation Services**

  Supports various translation engines, including 2 out-of-the-box Google Translate.

  Implemented translation engines are shown in the table below:

  <div align="center">

  | API                                                 | Type        | Hosting     |
  |-----------------------------------------------------|-------------|-------------|
  | [Ollama](https://ollama.com)                        | LLM-based   | Self-hosted |
  | OpenAI Compatible API                               | LLM-based   | Online      |
  | [OpenRouter](https://openrouter.ai)                 | LLM-based   | Online      |
  | Google Translate                                    | Traditional | Online      |
  | DeepL                                               | Traditional | Online      |
  | Youdao                                              | Traditional | Online      |
  | Baidu Translate                                     | Traditional | Online      |
  | [MTranServer](https://github.com/xxnuo/MTranServer) | Traditional | Self-hosted |
  | [LibreTranslate](https://libretranslate.com/)       | Traditional | Self-hosted |

  </div>

  It's strongly recommended using **LLM-based** translation engines, as LLMs excel at handling incomplete sentences and are adept at understanding context.

- **🪟 Overlay Window**

  Open a borderless, transparent overlay window to display subtitles, providing the most immersive experience. This is very useful for scenarios like gaming, videos, and live streams!

  You can even make it completely embedded into the screen, becoming part of it. This means it won't affect any of your operations at all! This is perfect for gamers.

  <div align="center">
    <img src="images/overlay_window.png" alt="Overlay Window" width="80%" />
    <br>
    <em style="font-size:80%">Overlay window</em>
    <br>
  </div>

  You can open the Overlay Window on the taskbar and adjust its parameters such as the window background and subtitle color, font size, and transparency. Extremely high configurability allows it to completely match your preferences!

  You can adjust the number of sentences displayed simultaneously in the *Overlay Sentences* section of the setting page.

- **⚙️ Flexible Controls**

  Supports Always-on-top window and convenient translation pause/resume, and you can copy text with a single click for quick share or saving.

- **📒 History Management**

  Records original and translated text, perfect for meetings, lectures, and important discussions.

  You can export all records as a CSV file.

  <div align="center">
    <img src="images/history.png" alt="Translation history" width="90%" />
    <br>
    <em style="font-size:80%">Translation history</em>
    <br>
  </div>

- **🎞️ Log Cards**

  Recent transcription records can be displayed as Log Cards, which helps you better grasp the context.

  You can enable it on the taskbar of the main page and change the number of cards in the *Log Cards* section of the setting page.

  <div align="center">
    <img src="images/log_cards.png" alt="Log cards" width="90%" />
    <br>
    <em style="font-size:80%">Log Cards</em>
    <br>
  </div>


## Prerequisites

<div align="center">

| Requirement                                                                                                           | Details                                     |
|-----------------------------------------------------------------------------------------------------------------------|---------------------------------------------|
| <img src="https://img.shields.io/badge/Windows-11%20(22H2+)-0078D6?style=for-the-badge&logo=windows&logoColor=white"> | With LiveCaptions support.                  |
| <img src="https://img.shields.io/badge/.NET-8.0+-512BD4?style=for-the-badge&logo=dotnet&logoColor=white">             | Recommended. Not test in previous versions. |

</div>

This tool is based on Windows LiveCaptions, which is available since **Windows 11 22H2**.

We suggest you have **.NET runtime 8.0** or higher installed. If you are not available to install one, you can download the ***with runtime*** version but its size is bigger.

<div align="center">
  <p align="center">
    <a href="https://github.com/SakiRinn/LiveCaptions-Translator/wiki">
      <img src="https://img.shields.io/badge/📚_Check_our_Wiki_for_detailed_information-2ea44f?style=for-the-badge" alt="Check our Wiki">
    </a>
  </p>
</div>

## Getting Started

> ⚠️ **IMPORTANT:** You must complete the following steps before running LiveCaptions Translator for the first time.
>
> For detailed information, see Microsoft's guide on [Using live captions](https://support.microsoft.com/en-us/windows/use-live-captions-to-better-understand-audio-b52da59c-14b8-4031-aeeb-f6a47e6055df).

### Step 1: Verify Windows LiveCaptions Availability

Confirm LiveCaptions is available on your system using any of these methods:

- Toggle **Live captions** in the quick settings
- Press **Win + Ctrl + L**
- Access via **Quick settings** > **Accessibility** > **Live captions**
- Open **Start** > **All apps** > **Accessibility** > **Live captions**
- Navigate to **Settings** > **Accessibility** > **Captions** and enable **Live captions**

### Step 2: Configure LiveCaptions

When you first start, Windows LiveCaptions will ask for your consent to process voice data on your device and prompt you to download language files to be used by on-device speech recognition.

After launching Windows LiveCaptions, click the **⚙️ gear** icon to open the setting menu, then select **Position** > **Overlaid on screen**.

> ⚠️ **VERY IMPORTANT!** Otherwise, a display bug will occur on the screen after hiding Windows LiveCaptions.

<div align="center">
  <img src="images/speech_recognition.png" alt="Items under speech recognition" width="80%" />
  <br>
  <em style="font-size:80%">Required speech recognition downloads</em>
  <br>
</div>

After configuration, close Windows LiveCaptions and launch LiveCaptions Translator to start using it! 🎉

## Project Stats

### Activity

<div align="center">
  <img src="https://img.shields.io/github/issues/SakiRinn/LiveCaptions-Translator?style=for-the-badge&label=Issues&color=yellow" alt="GitHub Issues">
  <img src="https://img.shields.io/github/issues-pr/SakiRinn/LiveCaptions-Translator?style=for-the-badge&label=Pull%20Requests&color=blue" alt="GitHub Pull Requests">
  <img src="https://img.shields.io/github/discussions/SakiRinn/LiveCaptions-Translator?style=for-the-badge&label=Discussions&color=orange" alt="GitHub Discussions">
  <img src="https://img.shields.io/github/last-commit/SakiRinn/LiveCaptions-Translator?style=for-the-badge&label=Last%20Commit&color=purple" alt="GitHub Last Commit">
</div>

### Contributors

<div align="center">
  <img src="https://img.shields.io/github/contributors/SakiRinn/LiveCaptions-Translator?style=for-the-badge&label=Contributors&color=success" alt="GitHub Contributors">
  <br>
  <a href="https://github.com/SakiRinn/LiveCaptions-Translator/graphs/contributors">
    <img src="https://contrib.rocks/image?repo=SakiRinn/LiveCaptions-Translator" />
  </a>
</div>

### Star History

[![Stargazers over time](https://starchart.cc/SakiRinn/LiveCaptions-Translator.svg?variant=adaptive)](https://starchart.cc/SakiRinn/LiveCaptions-Translator)
