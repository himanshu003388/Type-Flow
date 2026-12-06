# Type Flow (A Light weight software for voice typing)

Type Flow is a native Windows dictation app for English and Romanized Hinglish.
## Install the setup(exe) file from the releases and use it. 
   NEED a API key Groq etc.

Hold **Ctrl + Win**, speak, and release to insert the transcript into the window where you started. Releasing any key in the shortcut ends recording, including after a quick tap. **Ctrl + Shift + Space** is the separate hands-free toggle. To change either binding, open **Keys & mic**, click its shortcut button, press your combination, release it, and select **Save changes**.

## First dictation

1. Open **Voice setup** in the dashboard. For offline speech recognition, select **On-device** and download the recommended multilingual quantized base voice pack (about 60 MB). For cloud transcription, select **Cloud provider**, choose a service, and enter its API key.
2. Save the settings, open **Overview**, and select **Test microphone**. The dashboard shows a preview. For fully on-device processing, turn off optional AI polish in **Writing style**, or configure a local Ollama server.
3. Click into an editor, hold the hotkey, and dictate a sentence. If you switch windows during transcription, you can recover the completed text from History.

## How it works

- **Speech recognition.** NAudio captures mono 16 kHz audio. Type Flow removes leading and trailing silence, then uses local Whisper through Whisper.net or a configured cloud speech endpoint.
- **English and Hinglish.** Choose **Hinglish + English** for English, Hindi, or a mixture. Offline recognition compares English and Hindi against the audio. Hindi words are written in Roman letters, including when editing is off. The optional 181 MiB **High Accuracy Quantized** voice pack offers a larger offline model. Select **English** for English-only dictation.
- **Cloud recognition.** Groq uses Whisper segment confidence and timing when available. OpenAI’s `gpt-transcribe` accepts both English and Hindi as expected languages. Custom servers can return a standard OpenAI-compatible JSON transcript with just a `text` field. Type Flow can retry uncertain speech and asks you to repeat a take when it cannot resolve the language reliably. New Groq setups use `whisper-large-v3`; you can select the faster `whisper-large-v3-turbo` in advanced voice settings. [Groq model guide](https://console.groq.com/docs/speech-to-text) · [OpenAI transcription guide](https://developers.openai.com/api/docs/guides/speech-to-text)
- **Word spellings.** The offline Hindi lookup includes 20,608 spellings from Google Research’s Dakshina dataset, alongside common conversational forms and English loanwords. Type Flow uses transliteration rules for words outside the lookup. [Dakshina data and license](src/TypeFlow.Core/Data/Dakshina-NOTICE.txt)
- **Editing.** Local rules handle filler words, spoken punctuation, lists, and corrections such as “meet at 2, actually 3.” A custom dictionary preserves preferred spellings and expands snippets. Optional model-based editing can use the active app category.
- **Windows integration.** A tray icon and a floating listening indicator accompany global hotkeys. Text insertion uses clipboard paste or Unicode typing. With clipboard restoration enabled, Type Flow uses Unicode typing when your clipboard contains images, files, or rich text. The low-end PC setting caps offline inference at two threads and releases the loaded model after transcription.
- **Storage.** API keys use Windows per-user DPAPI. Raw and cleaned transcripts, app names, and window titles are stored locally in `%LOCALAPPDATA%\Type Flow\history.json`. History can be cleared in the dashboard. Cloud transcription sends the recording to the speech provider. Remote AI polish sends transcript text and vocabulary hints to the cleanup provider.

## Install & Auto-Startup (Windows PC / Laptop)

The source installer builds for x64 Windows and needs the .NET 10 SDK. The published app uses the .NET 10 Windows Desktop Runtime (x64). Keep the published folder together.

Double-click **[Install-Type Flow.bat](Install-Type%20Flow.bat)** or run the installer in PowerShell.

```powershell
.\install.ps1
```

During installation, Type Flow installs cleanly to `%LOCALAPPDATA%\Programs\Type Flow`, adds a Start Menu shortcut, and **asks whether you want Type Flow to start automatically when your PC/laptop turns on** (`--minimized` in system tray).

Type Flow also asks on first interactive launch if startup hasn't been configured yet.

To uninstall the app and keep your local settings and history, run the following command.

```powershell
.\install.ps1 -Uninstall
```

## Build & Run

The build script runs tests, publishes `dist\Type Flow.exe`, and launches the app.

```powershell
.\build-and-run.ps1
```

You can also use the .NET 10 CLI.

```powershell
dotnet test "Type Flow.slnx" -c Release
dotnet run --project src/TypeFlow.App/TypeFlow.App.csproj
```

To publish without launching, use the following command.

```powershell
.\build-and-run.ps1 -PublishOnly
```
