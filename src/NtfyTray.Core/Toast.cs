using System.Text;
using System.Xml;
using System.Xml.Linq;

namespace NtfyTray.Core;

/// <summary>Builds the XML for a Windows notification.</summary>
public static class Toast
{
    public static string Build(NtfyMessage m)
    {
        var toast = new XElement("toast");

        // "protocol" activation is handled by Windows, so the link still works from the
        // notification center after this app has restarted.
        if (Display.IsWebLink(m.Click))
        {
            toast.Add(new XAttribute("activationType", "protocol"), new XAttribute("launch", m.Click!));
        }

        var binding = new XElement("binding", new XAttribute("template", "ToastGeneric"),
            new XElement("text", Clean(Display.Title(m))),
            new XElement("text", Clean(m.Message ?? "")),
            new XElement("text", new XAttribute("placement", "attribution"), Clean(m.Topic)));
        toast.Add(new XElement("visual", binding));

        var buttons = (m.Actions ?? [])
            .Where(a => a.Action == "view" && Display.IsWebLink(a.Url))
            .Select(a => Button(a.Label ?? "Open", a.Url!))
            .ToList();
        if (Display.IsWebLink(m.Attachment?.Url))
        {
            buttons.Add(Button("Open attachment", m.Attachment!.Url!));
        }

        // Priority 5 stays on screen until dismissed. Windows only honours that with a button.
        if (m.Priority >= 5)
        {
            toast.Add(new XAttribute("scenario", "reminder"));
            buttons = buttons.Take(4).ToList();
            buttons.Add(new XElement("action", new XAttribute("content", "Dismiss"),
                new XAttribute("arguments", "dismiss"), new XAttribute("activationType", "system")));
        }
        else if (m.Priority == 4)
        {
            toast.Add(new XAttribute("duration", "long"));
        }

        if (buttons.Count > 0) toast.Add(new XElement("actions", buttons.Take(5)));
        // Priority 5 is silent here because the app plays its own alarm.
        if (m.Priority <= 2 || m.Priority >= 5) toast.Add(new XElement("audio", new XAttribute("silent", "true")));

        return toast.ToString(SaveOptions.DisableFormatting);
    }

    static XElement Button(string label, string url) =>
        new("action", new XAttribute("content", Clean(label)),
            new XAttribute("arguments", url), new XAttribute("activationType", "protocol"));

    static string Clean(string text)
    {
        var result = new StringBuilder(text.Length);
        foreach (var rune in text.EnumerateRunes())
        {
            if (rune.Value > 0xFFFF || XmlConvert.IsXmlChar((char)rune.Value)) result.Append(rune.ToString());
        }
        return result.ToString();
    }
}
