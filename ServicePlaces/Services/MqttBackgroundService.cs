using System.Text;
using System.Text.Json;
using MQTTnet;
using MQTTnet.Client;
using ServicePlaces.Models;

namespace ServicePlaces.Services;

public class MqttBackgroundService : IHostedService, IAsyncDisposable
{
    private readonly IPlaceRepository _repository;
    private readonly AlerteRabbitMqService _alerteService;  // ✅ Ajouté
    private readonly ILogger<MqttBackgroundService> _logger;
    private readonly IConfiguration _config;
    private IMqttClient? _mqttClient;

    private const string TOPIC_FILTRE = "parking/places/#";
    private const string CLIENT_ID = "service-places-001";

    public MqttBackgroundService(
        IPlaceRepository repository,
        AlerteRabbitMqService alerteService,            // ✅ Ajouté
        ILogger<MqttBackgroundService> logger,
        IConfiguration config)
    {
        _repository = repository;
        _alerteService = alerteService;                 // ✅ Ajouté
        _logger = logger;
        _config = config;

        var factory = new MqttFactory();
        _mqttClient = factory.CreateMqttClient();
        _mqttClient.ApplicationMessageReceivedAsync += OnMessageReceivedAsync;
    }

    public async Task StartAsync(CancellationToken cancellationToken)
    {
        var brokerHost = _config["Mqtt:Host"] ?? "localhost";
        var brokerPort = _config.GetValue<int>("Mqtt:Port", 1883);
        var useTls = _config.GetValue<bool>("Mqtt:UseTls");
        var caCertPath = _config["Mqtt:CaCertPath"];

        var optionsBuilder = new MqttClientOptionsBuilder()
            .WithClientId(CLIENT_ID)
            .WithTcpServer(brokerHost, brokerPort);

        if (useTls)
        {
            optionsBuilder.WithTlsOptions(tls =>
            {
                if (!string.IsNullOrEmpty(caCertPath))
                {
                    var caCert = new System.Security.Cryptography.X509Certificates
                        .X509Certificate2(caCertPath);

                    tls.WithCertificateValidationHandler(args =>
                    {
                        var chain = new System.Security.Cryptography.X509Certificates.X509Chain();
                        chain.ChainPolicy.ExtraStore.Add(caCert);
                        chain.ChainPolicy.VerificationFlags =
                            System.Security.Cryptography.X509Certificates.X509VerificationFlags
                                .AllowUnknownCertificateAuthority;
                        chain.ChainPolicy.RevocationMode =
                            System.Security.Cryptography.X509Certificates.X509RevocationMode.NoCheck;

                        bool isValid = chain.Build(
                            new System.Security.Cryptography.X509Certificates
                                .X509Certificate2(args.Certificate));

                        if (!isValid)
                            _logger.LogWarning("[MQTT TLS] Validation du certificat échouée");

                        return isValid;
                    });
                }
            });

            _logger.LogInformation("[MQTT] Connexion TLS activée sur port {Port}", brokerPort);
        }

        var options = optionsBuilder.WithCleanSession(true).Build();

        try
        {
            await _mqttClient!.ConnectAsync(options, cancellationToken);
            _logger.LogInformation("[MQTT] Connecté au broker {Host}:{Port}", brokerHost, brokerPort);

            var subscribeOptions = new MqttClientSubscribeOptionsBuilder()
                .WithTopicFilter(f => f.WithTopic(TOPIC_FILTRE)
                    .WithQualityOfServiceLevel(MQTTnet.Protocol.MqttQualityOfServiceLevel.AtLeastOnce))
                .Build();

            await _mqttClient.SubscribeAsync(subscribeOptions, cancellationToken);
            _logger.LogInformation("[MQTT] Abonné au topic : {Topic}", TOPIC_FILTRE);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "[MQTT] Échec de connexion au broker");
        }
    }

    private Task OnMessageReceivedAsync(MqttApplicationMessageReceivedEventArgs args)
    {
        var topic = args.ApplicationMessage.Topic;
        var payload = Encoding.UTF8.GetString(args.ApplicationMessage.PayloadSegment);

        // ✅ Ajouter ce log temporaire
        _logger.LogInformation("[MQTT DEBUG] Topic: {Topic} | Payload brut: '{Payload}'",
            topic, payload);

        // ✅ Ignorer les topics qui ne sont pas des états de places
        if (!topic.EndsWith("/etat"))
        {
            _logger.LogDebug("[MQTT] Topic ignoré : {Topic}", topic);
            return Task.CompletedTask;
        }

        try
        {
            var message = JsonSerializer.Deserialize<EtatPlaceMessage>(payload,
                new JsonSerializerOptions { PropertyNameCaseInsensitive = true });

            if (message is null) return Task.CompletedTask;

            _repository.UpdateEtat(message.PlaceId, message.EstOccupee, message.Timestamp);

            _logger.LogInformation("[MQTT] Place {Id} → {Etat}",
                message.PlaceId,
                message.EstOccupee ? "OCCUPÉE" : "LIBRE");
        }
        catch (JsonException ex)
        {
            _logger.LogError(ex, "[MQTT] Erreur de parsing JSON | Payload: '{Payload}'", payload);
        }

        return Task.CompletedTask;
    }

    public async Task StopAsync(CancellationToken cancellationToken)
    {
        if (_mqttClient?.IsConnected == true)
        {
            await _mqttClient.DisconnectAsync(
                new MqttClientDisconnectOptionsBuilder().Build(),
                cancellationToken);
            _logger.LogInformation("[MQTT] Déconnecté proprement");
        }
    }

    public async ValueTask DisposeAsync()
    {
        _mqttClient?.Dispose();
        await Task.CompletedTask;
    }
}