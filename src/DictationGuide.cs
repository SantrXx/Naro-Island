using System;
using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace Naro
{
    internal sealed partial class PreferencesWindow
    {
        private StackPanel DictationGuide()
        {
            const string openAi = "https://api.openai.com/v1";
            const string local = "http://127.0.0.1:8080/inference";
            var command = Ui.Entry(@".whisper-server.exe -m .ggml-small-q5_1.bin --host 127.0.0.1 --port 8080",
                L.T("dictation.guide.command"));
            command.FontFamily = new FontFamily("Consolas");
            command.IsReadOnly = true;
            command.TextWrapping = TextWrapping.Wrap;
            return Ui.Stack(
                Ui.Heading(L.T("dictation.guide.title"), 15),
                Ui.Hint(L.T("dictation.guide.first")),
                Ui.Heading("Groq", 14),
                Ui.Hint(L.T("dictation.guide.groq")),
                Ui.Row(VoicePreset("Groq", Settings.GroqApi, Settings.GroqModel),
                    VoiceLink("dictation.guide.groq.keys", "https://console.groq.com/keys")),
                Ui.Heading("OpenAI", 14),
                Ui.Hint(L.T("dictation.guide.openai")),
                Ui.Row(VoicePreset("OpenAI", openAi, "gpt-4o-mini-transcribe"),
                    VoiceLink("dictation.guide.openai.keys", "https://platform.openai.com/api-keys")),
                Ui.Heading(L.T("dictation.guide.offline.title"), 14),
                Ui.Hint(L.T("dictation.guide.offline")),
                Ui.Row(VoicePreset("whisper.cpp", local, "small"),
                    VoiceLink("dictation.guide.whisper.download", "https://github.com/ggml-org/whisper.cpp/releases"),
                    VoiceLink("dictation.guide.models", "https://huggingface.co/ggerganov/whisper.cpp/tree/main")),
                command,
                Ui.Hint(L.T("dictation.guide.local.note")));
        }

        private Button VoicePreset(string name, string address, string modelName)
        {
            return Ui.Button(L.T("dictation.guide.use", name), () =>
            {
                api.Text = address;
                model.Text = modelName;
            });
        }

        private Button VoiceLink(string caption, string address)
        {
            return Ui.Button(L.T(caption), () =>
            {
                try
                {
                    using (Process.Start(new ProcessStartInfo(address) { UseShellExecute = true })) { }
                }
                catch (Exception error) { issue.Text = error.Message; }
            });
        }
    }
}
