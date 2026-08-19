using ClinicaDentalSonrisa.TelegramBot.Voice;
using Microsoft.Agents.AI;
using Telegram.Bot;
using Telegram.Bot.Types;
using Telegram.Bot.Types.Enums;

namespace ClinicaDentalSonrisa.TelegramBot.Telegram;

internal class BotHandler
{
    private readonly AIAgent _agent;
    private readonly VoiceService _voiceService;

    public BotHandler(
        AIAgent aIAgent,
        VoiceService voiceService)
    {
        _agent = aIAgent;
        _voiceService = voiceService;
    }

    public async Task HandleUpdateAsync(
        ITelegramBotClient telegramBotClient,
        Update update,
        CancellationToken cancellationToken)
    {
        // solo procesaremos mensajes de texto
        if (update.Type != UpdateType.Message) return;
        if (update.Message!.Text is not { } userText) return;

        var chatId = update.Message.Chat.Id;

        try
        {
            await telegramBotClient.SendChatAction(
                chatId,
                ChatAction.RecordVoice,
                cancellationToken: cancellationToken
            );

            // el agente piensa con gemini
            var response = await _agent.RunAsync(userText);
            var responseText = response.Text;

            // azure tts genera el audio en memoria
            var audioBytes = await _voiceService.GenerateAudioAsync(responseText);

            // enviamos la nota de voz a telegram
            using var audioStream = new MemoryStream(audioBytes);

            await telegramBotClient.SendVoice(
                chatId: chatId,
                voice: InputFile.FromStream(audioStream, "response.ogg"),
                cancellationToken: cancellationToken
            );
        }
        catch (Exception exception)
        {
            Console.WriteLine($"Error: {exception.Message}");

            await telegramBotClient.SendMessage(
                chatId: chatId,
                text: "Lo siento, en este momento no puedo procesar tu mensaje. " +
                    "Intenta de nuevo más tarde.",
                cancellationToken: cancellationToken
            );
        }
        
    }

    public Task HandleErrorAsync(
        ITelegramBotClient telegramBotClient,
        Exception exception,
        CancellationToken cancellationToken)
    {
        Console.WriteLine($"Error en bothandler: {exception.ToString()}");
        //TODO: guardar con sistema de logs
        return Task.CompletedTask;
    }
}
