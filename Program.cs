using ClinicaDentalSonrisa.TelegramBot.Telegram;
using ClinicaDentalSonrisa.TelegramBot.Voice;
using Google.GenAI;
using Microsoft.Agents.AI;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.Configuration;
using Telegram.Bot;

var config = new ConfigurationBuilder()
    .AddUserSecrets<Program>()
    .Build();

var voiceService = new VoiceService(
    config["Azure:SpeechKey"]!,
    config["Azure:SpeechRegion"]!,
    config["Azure:VoiceName"]!
);

string businessInfo = await File.ReadAllTextAsync("business-info.md");

IChatClient chatClient = new Client(apiKey: config["Google:ApiKey"]!)
    .AsIChatClient(config["Google:LanguageModel"]);

AIAgent agent = new ChatClientAgent(
    chatClient,
    instructions: $"""
                  Eres un asistente virtual de la siguiente clínica dental.
                  Usa ÚNICAMENTE la información del negocio para responder.
                  Si no sabes algo, di que no tienes esa información.
                  Responde siempre en español, de forma amable y conciso.
                  La moneda, símbolo y país están definidos en la sección
                  "Configuración" del documento. Úsalos siempre al mencionar precios.

                  === INFORMACIÓN DEL NEGOCIO ===
                  {businessInfo}
        """,
    name: "ClinicaDentalSonrisaBot");

// telegram bot con polling
var botClient = new TelegramBotClient(config["Telegram:BotToken"]!);
var handler = new BotHandler(
    agent,
    voiceService);

var cancellationToken = new CancellationTokenSource();

botClient.StartReceiving(
    updateHandler: handler.HandleUpdateAsync,
    errorHandler: handler.HandleErrorAsync,
    receiverOptions: new Telegram.Bot.Polling.ReceiverOptions
    {
        AllowedUpdates = [] //procesamos todos los tipos de actualizaciones
    },
    cancellationToken: cancellationToken.Token
);

var me = await botClient.GetMe();
Console.WriteLine($"Bot @{me.Username} corriendo...");
Console.WriteLine("Presiona Enter para detener.");
Console.ReadLine();

cancellationToken.Cancel();
