using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace MinimalAi;

/// <summary>
/// What is remembered between launches: where each window was, which tabs were open in it and
/// which accounts exist. There are no settings. Sign-ins are not in this file; they live in the
/// web engine's own per-account storage beside it.
/// </summary>
internal sealed class Session
{
    public List<SavedWindow> Windows { get; set; } = new();
    public Dictionary<string, List<int>> Accounts { get; set; } = new();
    public Dictionary<string, int> NextAccount { get; set; } = new();

    // Before 0.3 there was one window, written here at the top level. It is read once, moved into
    // the list above, and no longer written.
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public double[]? Bounds { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] public bool Maximized { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] public bool OnTop { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public List<SavedTab>? Tabs { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] public int Selected { get; set; }

    public static string Folder { get; } = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "MinimalAI");

    private static string FilePath => Path.Combine(Folder, "session.json");

    public static Session Load()
    {
        Session? session = null;
        try
        {
            if (File.Exists(FilePath))
                session = JsonSerializer.Deserialize<Session>(File.ReadAllText(FilePath));
        }
        catch { /* an unreadable file means a fresh start */ }
        session ??= new Session();
        session.Mend();
        return session;
    }

    // Whatever the file held, leave every list usable and the old single window in the new place.
    private void Mend()
    {
        Windows ??= new List<SavedWindow>();
        Accounts ??= new Dictionary<string, List<int>>();
        NextAccount ??= new Dictionary<string, int>();
        Windows.RemoveAll(w => w == null);
        foreach (var w in Windows) w.Tabs ??= new List<SavedTab>();

        if (Windows.Count == 0 && (Tabs != null || Bounds != null))
        {
            Windows.Add(new SavedWindow
            {
                Bounds = Bounds, Maximized = Maximized, OnTop = OnTop,
                Tabs = Tabs ?? new List<SavedTab>(), Selected = Selected,
            });
        }
        Bounds = null; Tabs = null; Maximized = false; OnTop = false; Selected = 0;
    }

    public void Save()
    {
        try
        {
            Directory.CreateDirectory(Folder);
            string temp = FilePath + ".tmp";
            File.WriteAllText(temp, JsonSerializer.Serialize(this));
            File.Move(temp, FilePath, overwrite: true);
        }
        catch { /* losing the remembered tabs is not worth an error */ }
    }

    /// <summary>The accounts of one assistant, in the order they were added. There is always one.</summary>
    public List<int> AccountsOf(Assistant a)
    {
        if (!Accounts.TryGetValue(a.Id, out var list) || list == null)
            Accounts[a.Id] = list = new List<int>();
        if (list.Count == 0) list.Add(TakeNumber(a));
        return list;
    }

    public int AddAccount(Assistant a)
    {
        var list = AccountsOf(a);
        int number = TakeNumber(a);
        list.Add(number);
        return number;
    }

    public void RemoveAccount(Assistant a, int account)
    {
        var list = AccountsOf(a);
        list.Remove(account);
        if (list.Count == 0) list.Add(TakeNumber(a));
    }

    // Numbers are never reused, so a forgotten account's storage can never be picked up again.
    private int TakeNumber(Assistant a)
    {
        int next = NextAccount.TryGetValue(a.Id, out int n) && n > 0 ? n : 1;
        if (Accounts.TryGetValue(a.Id, out var list) && list != null)
            foreach (int used in list) next = Math.Max(next, used + 1);
        NextAccount[a.Id] = next + 1;
        return next;
    }
}

/// <summary>One window: where it was, whether it stays on top, and its tabs.</summary>
internal sealed class SavedWindow
{
    public double[]? Bounds { get; set; }          // left, top, width, height
    public bool Maximized { get; set; }
    public bool OnTop { get; set; }
    public List<SavedTab> Tabs { get; set; } = new();
    public int Selected { get; set; }
}

internal sealed class SavedTab
{
    public string Assistant { get; set; } = "";
    public int Account { get; set; }
    public string? Url { get; set; }
}
