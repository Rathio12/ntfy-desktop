namespace NtfyTray.Core;

/// <summary>A button under a message: opens a page, or with a request set, calls a web address.</summary>
public sealed record Button(string Label, string Url, NtfyAction? Request = null, bool Clear = true)
{
    public bool IsRequest => Request is not null;
}

/// <summary>
/// Anyone who knows a topic name can publish to it. Nothing here runs without a click, only web
/// addresses are accepted, and your own login is never sent along.
/// </summary>
public static class Buttons
{
    public static List<Button> For(NtfyMessage m)
    {
        var buttons = new List<Button>();
        foreach (var action in m.Actions ?? [])
        {
            if (!Display.IsWebLink(action.Url)) continue;
            var label = string.IsNullOrWhiteSpace(action.Label) ? "Open link" : action.Label;
            if (action.Action == "view") buttons.Add(new(label, action.Url!));
            else if (action.Action == "http") buttons.Add(new(label, action.Url!, action, action.Clear));
        }
        if (Display.IsWebLink(m.Click) && buttons.All(b => b.Url != m.Click)) buttons.Add(new("Open link", m.Click!));
        if (Display.IsWebLink(m.Attachment?.Url)) buttons.Add(new("Open file", m.Attachment!.Url!));
        return buttons;
    }

    /// <summary>Makes an http action's request. Null when it was accepted.</summary>
    public static async Task<string?> Send(HttpClient http, Button button)
    {
        var action = button.Request!;
        try
        {
            using var request = new HttpRequestMessage(new HttpMethod((action.Method ?? "POST").ToUpperInvariant()), button.Url);
            if (action.Body is { } body) request.Content = new StringContent(body);
            foreach (var (name, value) in action.Headers ?? [])
            {
                if (request.Headers.TryAddWithoutValidation(name, value) || request.Content is null) continue;
                request.Content.Headers.Remove(name);
                request.Content.Headers.TryAddWithoutValidation(name, value);
            }
            using var response = await http.SendAsync(request);
            return response.IsSuccessStatusCode ? null : $"It answered {(int)response.StatusCode}";
        }
        catch (Exception e) when (e is HttpRequestException or TaskCanceledException or FormatException or InvalidOperationException)
        {
            return "The address could not be reached";
        }
    }
}
