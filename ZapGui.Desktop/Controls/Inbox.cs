using System;
using System.Collections.Generic;
using System.Text.Json.Serialization;
using ZapGui.Desktop.Services;

namespace ZapGui.Desktop.Controls;

public sealed record InboxEntry(DateTime Time, string Title, string Detail, bool Warning)
{
    [JsonIgnore] public string Stamp => Time.ToString("dd.MM · HH:mm");
    [JsonIgnore] public bool HasDetail => !string.IsNullOrWhiteSpace(Detail);
}

internal static class Inbox
{
    private static readonly List<InboxEntry> Events = WorkspacePrefs.Read("inbox", new List<InboxEntry>());
    internal static IReadOnlyList<InboxEntry> Items => Events;

    private static void Save()
    {
        try { WorkspacePrefs.Write("inbox", Events); }
        catch { }
    }

    internal static void Record(string title, string detail, bool warning = false)
    {
        Events.Insert(0, new(DateTime.Now, title, detail, warning));
        if (Events.Count > 60) Events.RemoveRange(60, Events.Count - 60);
        Save();
    }

    internal static void Clear()
    {
        Events.Clear();
        Save();
    }
}
