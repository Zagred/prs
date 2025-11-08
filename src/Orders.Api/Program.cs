using Azure.Messaging.ServiceBus;

var builder = WebApplication.CreateBuilder(args);

// Взимаме Service Bus connection string от user-secrets или env var:
// Ключ: ServiceBus:ConnectionString
var cs = builder.Configuration["ServiceBus:ConnectionString"];
if (string.IsNullOrWhiteSpace(cs))
{
    throw new InvalidOperationException("Missing ServiceBus:ConnectionString. Set it with 'dotnet user-secrets set'.");
}

// ServiceBus клиент и Sender към опашка "orders"
builder.Services.AddSingleton(new ServiceBusClient(cs));
builder.Services.AddSingleton(sp => sp.GetRequiredService<ServiceBusClient>().CreateSender("orders"));

builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen();

var app = builder.Build();
app.UseSwagger();
app.UseSwaggerUI();

app.MapPost("/orders", async (OrderDto order, ServiceBusSender sender) =>
{
    // Съобщението ще се обработи от worker-а
    var msg = new ServiceBusMessage(BinaryData.FromObjectAsJson(order));
    msg.MessageId = order.Id;
    msg.ApplicationProperties["replyQueue"] = "orders-responses";

    await sender.SendMessageAsync(msg);

    // 202 Accepted + URL къде да проверим резултат
    return Results.Accepted($"/responses/{order.Id}");
})
.WithName("CreateOrder")
.Produces(StatusCodes.Status202Accepted);

app.Run();

record OrderDto(string Id, string Product, int Quantity);
