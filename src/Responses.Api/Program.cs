using System.Collections.Concurrent;

var builder = WebApplication.CreateBuilder(args);

// In-memory store за статуса на поръчките
builder.Services.AddSingleton(new ConcurrentDictionary<string, string>());

builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen();

var app = builder.Build();
app.UseSwagger();
app.UseSwaggerUI();

// Endpoint за обратното повикване от worker-а
app.MapPost("/callbacks/order-processed", (CallbackDto dto, ConcurrentDictionary<string,string> store) =>
{
    store[dto.Id] = dto.Status;
    return Results.Ok();
});

// Проверка на резултата
app.MapGet("/responses/{id}", (string id, ConcurrentDictionary<string,string> store) =>
    store.TryGetValue(id, out var status)
        ? Results.Ok(new { id, status })
        : Results.NotFound());

app.Run();

record CallbackDto(string Id, string Status);
