using System.Net.Http.Json;
using Azure.Messaging.ServiceBus;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using System.Net.Http;

Host.CreateDefaultBuilder(args)
    .ConfigureServices((ctx, services) =>
    {
        var cs = ctx.Configuration["ServiceBus:ConnectionString"];
        if (string.IsNullOrWhiteSpace(cs))
            throw new InvalidOperationException("Missing ServiceBus:ConnectionString. Set it with 'dotnet user-secrets set'.");

        services.AddSingleton(new ServiceBusClient(cs));
        services.AddHostedService<OrdersProcessor>();

        services.AddHttpClient("responses", c =>
        {
            c.BaseAddress = new Uri("http://localhost:5181");
        });
    })
    .Build()
    .Run();

class OrdersProcessor : BackgroundService
{
    private readonly ServiceBusClient _client;
    private readonly IHttpClientFactory _httpFactory;
    private readonly ILogger<OrdersProcessor> _logger;

    public OrdersProcessor(ServiceBusClient client, IHttpClientFactory httpFactory, ILogger<OrdersProcessor> logger)
    {
        _client = client;
        _httpFactory = httpFactory;
        _logger = logger;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var processor = _client.CreateProcessor("orders", new ServiceBusProcessorOptions
        {
            MaxConcurrentCalls = 1,
            AutoCompleteMessages = false
        });

        processor.ProcessMessageAsync += async args =>
        {
            try
            {
                var order = args.Message.Body.ToObjectFromJson<OrderDto>();

                // Тук е “бизнес логиката” – ние само симулираме обработка
                await Task.Delay(300, stoppingToken);

                // Пращаме callback към Responses.Api
                var http = _httpFactory.CreateClient("responses");
                var status = new { Id = order.Id, Status = $"Processed {order.Product} x{order.Quantity}" };
                var resp = await http.PostAsJsonAsync("/callbacks/order-processed", status, stoppingToken);
                resp.EnsureSuccessStatusCode();

                await args.CompleteMessageAsync(args.Message, stoppingToken);
                _logger.LogInformation("Processed {Id}", order.Id);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error while processing message");
                await args.AbandonMessageAsync(args.Message, cancellationToken: stoppingToken);
            }
        };

        processor.ProcessErrorAsync += args =>
        {
            _logger.LogError(args.Exception, "Processor error");
            return Task.CompletedTask;
        };

        await processor.StartProcessingAsync(stoppingToken);

        await Task.Delay(Timeout.Infinite, stoppingToken);
    }

    private record OrderDto(string Id, string Product, int Quantity);
}
