using System;

namespace MinimalAi;

/// <summary>
/// One web assistant: the page a new tab opens, the hosts a remembered address may point at, and
/// the assistant's own usage page where it has one. This table is the whole list. Adding an
/// assistant is one line here.
/// </summary>
internal sealed record Assistant(string Id, string Name, string Home, string[] Hosts, string? Usage, string UsageNote)
{
    // The usage page is the assistant's own page, opened in a tab like any other. Minimal AI reads
    // nothing from it. Where an assistant has no address for it, the note says where to look.
    public static readonly Assistant[] All =
    {
        new("claude",  "Claude",  "https://claude.ai/",   new[] { "claude.ai" },
            "https://claude.ai/settings/usage", "Claude usage"),
        new("chatgpt", "ChatGPT", "https://chatgpt.com/", new[] { "chatgpt.com" },
            "https://chatgpt.com/codex/cloud/settings/analytics", "ChatGPT usage (Codex limits)"),
        new("grok",    "Grok",    "https://grok.com/",    new[] { "grok.com" },
            null, "Grok keeps usage in its own Settings, under Usage"),
        new("hark",    "Hark",    "https://hark.com/",    new[] { "hark.com" },
            null, "Hark has no usage page"),
        new("perplexity", "Perplexity", "https://www.perplexity.ai/", new[] { "perplexity.ai" },
            "https://www.perplexity.ai/account/usage", "Perplexity usage"),
    };

    public static Assistant? Find(string? id)
    {
        foreach (var a in All)
            if (string.Equals(a.Id, id, StringComparison.OrdinalIgnoreCase)) return a;
        return null;
    }

    /// <summary>True when the address is an https page on one of this assistant's own hosts.</summary>
    public bool Owns(string? url)
    {
        if (!Uri.TryCreate(url, UriKind.Absolute, out var uri) || uri.Scheme != Uri.UriSchemeHttps) return false;
        foreach (var host in Hosts)
            if (uri.Host.Equals(host, StringComparison.OrdinalIgnoreCase) ||
                uri.Host.EndsWith("." + host, StringComparison.OrdinalIgnoreCase)) return true;
        return false;
    }

    /// <summary>The name of the sign-in storage for one account of this assistant.</summary>
    public string ProfileName(int account) => Id + "-" + account;
}
