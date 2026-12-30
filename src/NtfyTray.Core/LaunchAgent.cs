using System.Xml.Linq;

namespace NtfyTray.Core;

/// <summary>The file in ~/Library/LaunchAgents that starts the app at login on macOS.</summary>
public static class LaunchAgent
{
    public const string Label = "io.github.ntfy-desktop";

    public static string Plist(string executable) =>
        """<?xml version="1.0" encoding="UTF-8"?>""" + "\n" +
        new XElement("plist", new XAttribute("version", "1.0"),
            new XElement("dict",
                new XElement("key", "Label"), new XElement("string", Label),
                new XElement("key", "ProgramArguments"),
                new XElement("array", new XElement("string", executable), new XElement("string", "--background")),
                new XElement("key", "RunAtLoad"), new XElement("true")));
}
