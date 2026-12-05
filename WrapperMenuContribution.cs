using System;
using System.Collections.Generic;
using SystemVerilogCore.Documents;
using SystemVerilogCore.Menus;
using SystemVerilogCore.Snippets;
using SystemVerilogLanguageServer.Server;

namespace SystemVerilogLanguageServerWrapper;

/// <summary>
/// Turns <see cref="WrapperSettings"/> into menu rows and runs them.
///
/// <para>
/// <b>What this class is allowed to do.</b> It registers rows into
/// <see cref="HierarchyMenuCatalog"/> / <see cref="ToolMenuCatalog"/> and answers
/// questions about those rows. It holds <b>no</b> parse result, tree or buffer:
/// the project data belongs to SystemVerilogCore (see the project's design
/// rules), and the wrapper only reads what the server hands it. That is what
/// keeps "wrapper adds features" from becoming "a second data owner".
/// </para>
///
/// <para>
/// <b>Built-in actions only.</b> A settings row names one of the server's
/// existing <see cref="HierarchyMenuCatalog.ActionKind"/> values, so the
/// extension already knows how to perform it (show text, copy a path, create a
/// file, ...). A row that needs new behaviour is registered from C# instead, by
/// adding an <see cref="HierarchyMenuCatalog.Entry"/> with
/// <c>ContributedByHost = true</c> and a handler in <see cref="Invoke"/>.
/// </para>
/// </summary>
public sealed class WrapperMenuContribution : IMenuContribution
{
    private readonly Dictionary<string, WrapperMenuEntry> menuEntries =
        new Dictionary<string, WrapperMenuEntry>(StringComparer.Ordinal);

    private readonly Dictionary<string, WrapperToolEntry> toolEntries =
        new Dictionary<string, WrapperToolEntry>(StringComparer.Ordinal);

    private readonly Action<string>? log;

    /// <summary>Creates the contribution and records the rows it will own.</summary>
    /// <param name="settings">The settings to apply.</param>
    /// <param name="log">Receives one line per skipped / accepted row.</param>
    public WrapperMenuContribution(WrapperSettings settings, Action<string>? log = null)
    {
        this.log = log;
        if (settings == null) return;

        foreach (WrapperMenuEntry entry in settings.Menu?.Entries ?? new List<WrapperMenuEntry>())
        {
            if (string.IsNullOrWhiteSpace(entry.Id))
            {
                log?.Invoke("menu: skipped a row without an id");
                continue;
            }
            menuEntries[entry.Id] = entry;
        }

        foreach (WrapperToolEntry entry in settings.Tools?.Entries ?? new List<WrapperToolEntry>())
        {
            if (string.IsNullOrWhiteSpace(entry.Id))
            {
                log?.Invoke("tools: skipped a row without an id");
                continue;
            }
            toolEntries[entry.Id] = entry;
        }
    }

    /// <summary>
    /// Registers every configured row into the catalogs, so
    /// <c>rtl/hierarchyMenu</c>, <c>rtl/toolMenu</c> and the generated
    /// <c>package.json</c> all see them.
    /// </summary>
    /// <remarks>
    /// Called once, before the message loop starts. Re-registering the same id
    /// replaces the row in place, so calling it twice (a reload) cannot
    /// accumulate duplicates.
    /// </remarks>
    public void RegisterRows()
    {
        foreach (WrapperMenuEntry configured in menuEntries.Values)
        {
            HierarchyMenuCatalog.ActionKind action = ParseAction(configured.Action);
            if (action == HierarchyMenuCatalog.ActionKind.None && !string.IsNullOrEmpty(configured.Action))
            {
                // An unknown action would produce a row that does nothing when
                // clicked. Skipping it with a log line is better than shipping a
                // dead menu entry.
                log?.Invoke("menu: unknown action '" + configured.Action + "' for row " + configured.Id);
                continue;
            }

            HierarchyMenuCatalog.Register(
                new HierarchyMenuCatalog.Entry
                {
                    Id = configured.Id,
                    Label = string.IsNullOrEmpty(configured.Label) ? configured.Id : configured.Label,
                    Detail = configured.Detail ?? string.Empty,
                    Targets = ParseTargets(configured.Targets),
                    Hosts = ParseHosts(configured.Hosts, HierarchyMenuCatalog.Hosts.Both),
                    Action = action,
                    Argument = configured.Argument,
                    Group = configured.Group ?? 50,
                    VsCodeIcon = configured.Icon,
                    // Tells the builders that this row is run by the host, not
                    // by the server: the server has no idea what it should do.
                    ContributedByHost = true,
                },
                configured.Parent);
        }

        foreach (WrapperToolEntry configured in toolEntries.Values)
        {
            ToolMenuCatalog.Register(new ToolMenuCatalog.Entry
            {
                Id = configured.Id,
                Label = string.IsNullOrEmpty(configured.Label) ? configured.Id : configured.Label,
                Detail = configured.Detail ?? string.Empty,
                Hosts = ParseHosts(configured.Hosts, HierarchyMenuCatalog.Hosts.VsCode),
                ContributedByHost = true,
            });
        }
    }

    /// <summary>
    /// The command the client should run for a contributed tool row, or null
    /// when the wrapper answers it itself.
    /// </summary>
    /// <remarks>
    /// The server's <c>rtl/toolMenu</c> result carries no command (that is a VS
    /// Code concept); the extension resolves the id through this map, which is
    /// exposed over <c>rtl/wrapperTools</c> so the client does not have to keep
    /// a copy of the settings file.
    /// </remarks>
    public IReadOnlyDictionary<string, string> ToolCommands()
    {
        Dictionary<string, string> commands = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (KeyValuePair<string, WrapperToolEntry> pair in toolEntries)
        {
            if (!string.IsNullOrEmpty(pair.Value.Command)) commands[pair.Key] = pair.Value.Command!;
        }
        return commands;
    }

    // ---------------------- IMenuContribution ----------------------

    /// <inheritdoc />
    /// <remarks>
    /// A settings row runs one of the server's own actions, so the work is
    /// delegated to <see cref="NavigateNodeMenuBuilder.Invoke"/>. The
    /// <c>ContributedByHost</c> flag is cleared on a copy of the catalog entry
    /// for that call, otherwise <see cref="NavigateNodeMenuBuilder.Invoke"/>
    /// would route straight back here and recurse.
    /// </remarks>
    public NavigateNodeMenuBuilder.InvokeResult? Invoke(
        string id,
        NavigateNodeMenuContext context,
        string? argument)
    {
        if (!menuEntries.TryGetValue(id, out WrapperMenuEntry? configured)) return null;

        HierarchyMenuCatalog.Entry? entry = HierarchyMenuCatalog.Find(id);
        if (entry == null)
        {
            return new NavigateNodeMenuBuilder.InvokeResult
            {
                Title = configured.Label ?? id,
                Message = "the menu row is no longer registered",
            };
        }

        return RunBuiltInAction(entry, context, argument);
    }

    /// <inheritdoc />
    /// <remarks>
    /// A settings row declares no runtime condition of its own, so it is always
    /// offered; the server's own per-action checks (does the node have a path,
    /// is the file parsed) still apply through
    /// <see cref="NavigateNodeMenuBuilder.Build"/>, because the row keeps its
    /// <see cref="HierarchyMenuCatalog.ActionKind"/>.
    /// </remarks>
    public string? GetDisabledReason(string id, NavigateNodeMenuContext context) => null;

    /// <inheritdoc />
    /// <remarks>
    /// A settings tool row that names a VS Code command is run by the client
    /// (the server cannot invoke VS Code commands), so the server reports
    /// nothing. A row with no command has no behaviour at all yet; it is
    /// reported as unavailable rather than offered and doing nothing.
    /// </remarks>
    public ToolMenuContributionResult? InvokeTool(
        string id,
        IVerilogSourceFile file,
        int index,
        int selectionStart,
        int selectionEnd)
    {
        if (!toolEntries.TryGetValue(id, out WrapperToolEntry? configured)) return null;

        if (!string.IsNullOrEmpty(configured.Command))
        {
            // The client runs it; there is nothing for the server to do.
            return new ToolMenuContributionResult();
        }

        return new ToolMenuContributionResult
        {
            Message = "this tool has no command configured",
        };
    }

    /// <inheritdoc />
    public string? GetToolDisabledReason(
        string id,
        IVerilogSourceFile file,
        int index,
        int selectionStart,
        int selectionEnd)
    {
        if (!toolEntries.TryGetValue(id, out WrapperToolEntry? configured)) return null;

        return string.IsNullOrEmpty(configured.Command)
            ? "this tool has no command configured"
            : null;
    }

    // ---------------------- helpers ----------------------

    /// <summary>
    /// Runs one of the server's built-in actions for a contributed row, without
    /// re-entering this contribution.
    /// </summary>
    /// <remarks>
    /// <para>
    /// A settings row declares one of the server's own
    /// <see cref="HierarchyMenuCatalog.ActionKind"/> values, so the work is
    /// exactly what <see cref="NavigateNodeMenuBuilder.Invoke"/> already does for
    /// a built-in row. <c>runContributed: false</c> tells it to perform the
    /// action instead of asking the host again - which is what keeps the action
    /// implementation in one place (the same code the desktop editor runs).
    /// </para>
    /// <para>
    /// The catalog is <b>not</b> mutated for this. An earlier version temporarily
    /// re-registered the row with the contributed flag cleared and put it back
    /// afterwards; the restore was itself refused by the "a host may not replace a
    /// built-in row" guard, so the row silently lost its marker and the next menu
    /// build handed it to the server as if it were built in.
    /// </para>
    /// </remarks>
    private static NavigateNodeMenuBuilder.InvokeResult RunBuiltInAction(
        HierarchyMenuCatalog.Entry entry,
        NavigateNodeMenuContext context,
        string? argument)
        => NavigateNodeMenuBuilder.Invoke(entry.Id, context, argument, runContributed: false);

    /// <summary>
    /// Maps the settings action name onto the server's enum. An unknown or
    /// missing name yields <see cref="HierarchyMenuCatalog.ActionKind.None"/>
    /// (a grouping row), which the caller treats as "skip unless it was
    /// genuinely empty".
    /// </summary>
    internal static HierarchyMenuCatalog.ActionKind ParseAction(string? action)
    {
        if (string.IsNullOrWhiteSpace(action)) return HierarchyMenuCatalog.ActionKind.None;

        // Case-insensitive so a settings file can use "showText" or "ShowText".
        foreach (HierarchyMenuCatalog.ActionKind candidate in Enum.GetValues<HierarchyMenuCatalog.ActionKind>())
        {
            if (string.Equals(candidate.ToString(), action, StringComparison.OrdinalIgnoreCase))
            {
                return candidate;
            }
        }
        return HierarchyMenuCatalog.ActionKind.None;
    }

    /// <summary>
    /// Maps the settings node kinds onto the catalog flags. An empty or missing
    /// list means "the kinds the VS Code tree shows", because a row added by a
    /// wrapper is normally for the extension.
    /// </summary>
    internal static HierarchyMenuCatalog.AppliesTo ParseTargets(List<string>? targets)
    {
        if (targets == null || targets.Count == 0) return HierarchyMenuCatalog.AppliesTo.VsCodeNodes;

        HierarchyMenuCatalog.AppliesTo result = HierarchyMenuCatalog.AppliesTo.None;
        foreach (string target in targets)
        {
            if (string.IsNullOrWhiteSpace(target)) continue;
            if (string.Equals(target, "project", StringComparison.OrdinalIgnoreCase))
            {
                result |= HierarchyMenuCatalog.AppliesTo.Project;
            }
            else if (string.Equals(target, "folder", StringComparison.OrdinalIgnoreCase))
            {
                result |= HierarchyMenuCatalog.AppliesTo.Folder;
            }
            else if (string.Equals(target, "file", StringComparison.OrdinalIgnoreCase))
            {
                result |= HierarchyMenuCatalog.AppliesTo.File;
            }
            else if (string.Equals(target, "instance", StringComparison.OrdinalIgnoreCase))
            {
                result |= HierarchyMenuCatalog.AppliesTo.Instance;
            }
            else if (string.Equals(target, "header", StringComparison.OrdinalIgnoreCase))
            {
                result |= HierarchyMenuCatalog.AppliesTo.Header;
            }
            else if (string.Equals(target, "package", StringComparison.OrdinalIgnoreCase))
            {
                result |= HierarchyMenuCatalog.AppliesTo.Package;
            }
            else if (string.Equals(target, "all", StringComparison.OrdinalIgnoreCase))
            {
                result |= HierarchyMenuCatalog.AppliesTo.All;
            }
        }
        // An entirely unknown list would make the row unreachable; treat it as
        // "the default kinds" rather than dropping it silently.
        return result == HierarchyMenuCatalog.AppliesTo.None
            ? HierarchyMenuCatalog.AppliesTo.VsCodeNodes
            : result;
    }

    /// <summary>Maps the settings host names onto the catalog flags.</summary>
    internal static HierarchyMenuCatalog.Hosts ParseHosts(
        string? hosts,
        HierarchyMenuCatalog.Hosts fallback)
    {
        if (string.IsNullOrWhiteSpace(hosts)) return fallback;
        if (string.Equals(hosts, "desktop", StringComparison.OrdinalIgnoreCase))
        {
            return HierarchyMenuCatalog.Hosts.Desktop;
        }
        if (string.Equals(hosts, "vscode", StringComparison.OrdinalIgnoreCase))
        {
            return HierarchyMenuCatalog.Hosts.VsCode;
        }
        if (string.Equals(hosts, "both", StringComparison.OrdinalIgnoreCase))
        {
            return HierarchyMenuCatalog.Hosts.Both;
        }
        return fallback;
    }
}
