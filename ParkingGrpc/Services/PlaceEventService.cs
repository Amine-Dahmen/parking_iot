using System.Collections.Concurrent;
using System.Threading.Channels;
using ParkingGrpc.Protos;

namespace ParkingGrpc.Services;

public class PlaceEventService
{
    private readonly ConcurrentDictionary<string, Channel<PlaceUpdate>> _subscribers;
    private readonly ILogger<PlaceEventService> _logger;

    public PlaceEventService(ILogger<PlaceEventService> logger)
    {
        _subscribers = new ConcurrentDictionary<string, Channel<PlaceUpdate>>();
        _logger = logger;
    }

    public Channel<PlaceUpdate> Subscribe(string subscriberId)
    {
        var channel = Channel.CreateUnbounded<PlaceUpdate>();
        _subscribers.TryAdd(subscriberId, channel);
        _logger.LogInformation("Nouveau subscriber : {SubscriberId}", subscriberId);
        return channel;
    }

    public void Unsubscribe(string subscriberId)
    {
        if (_subscribers.TryRemove(subscriberId, out var channel))
        {
            channel.Writer.Complete();
            _logger.LogInformation("Subscriber désinscrit : {SubscriberId}", subscriberId);
        }
    }

    public async Task PublishAsync(PlaceUpdate update)
    {
        _logger.LogInformation("Publication événement : {EventType} pour place {PlaceId}",
            update.EventType, update.Place.Id);
        foreach (var subscriber in _subscribers.Values)
            await subscriber.Writer.WriteAsync(update);
    }

    public int SubscriberCount => _subscribers.Count;
}