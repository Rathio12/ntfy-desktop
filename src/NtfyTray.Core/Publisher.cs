using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;

namespace NtfyTray.Core;

/// <summary>A message written in the app.</summary>
public sealed record Draft(string Topic, string Message, string? Title = null, int Priority = 3, string? Tags = null, string? Click = null);

public static class Publisher
{
    /// <summary>Null when the server took the message, otherwise what went wrong.</summary>
    public static async Task<string?> Send(HttpClient http, string server, AuthenticationHeaderValue? login, Draft draft)
    {
        try
        {
            // JSON to the server root, so titles may hold any character.
            using var request = new HttpRequestMessage(HttpMethod.Post, server)
            {
                Content = JsonContent.Create(new
                {
                    topic = draft.Topic,
                    message = draft.Message,
                    title = string.IsNullOrWhiteSpace(draft.Title) ? null : draft.Title.Trim(),
                    priority = draft.Priority,
                    tags = draft.Tags?.Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries),
                    click = string.IsNullOrWhiteSpace(draft.Click) ? null : draft.Click.Trim(),
                }),
            };
            request.Headers.Authorization = login;
            using var response = await http.SendAsync(request);
            return response.StatusCode switch
            {
                _ when response.IsSuccessStatusCode => null,
                HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden => "You are not allowed to publish to this topic",
                HttpStatusCode.TooManyRequests => "Server rate limit reached, try again later",
                var code => $"The server answered {(int)code}",
            };
        }
        catch (Exception e) when (e is HttpRequestException or TaskCanceledException)
        {
            return "The server could not be reached";
        }
    }
}
