using Microsoft.CognitiveServices.Speech;
using Microsoft.CognitiveServices.Speech.Audio;

namespace ClinicaDentalSonrisa.TelegramBot.Voice;

internal class VoiceService
{
    private readonly SpeechConfig _speechConfig;
    public VoiceService(
        string key,
        string region,
        string voiceName)
    {
        _speechConfig = SpeechConfig.FromSubscription(key, region);
        _speechConfig.SpeechSynthesisVoiceName = voiceName;
        _speechConfig.SetSpeechSynthesisOutputFormat(
            SpeechSynthesisOutputFormat.Ogg48Khz16BitMonoOpus
        );
    }

    public async Task<byte[]> GenerateAudioAsync(string text)
    {
        using var synthesizer = new SpeechSynthesizer(
            _speechConfig,
            AudioConfig.FromDefaultSpeakerOutput()
        );

        var result = await synthesizer.SpeakTextAsync(text);
        if (result.Reason == ResultReason.SynthesizingAudioCompleted)
            return result.AudioData;

        throw new Exception($"Error generando audio: {result.Reason}");
    }
}
