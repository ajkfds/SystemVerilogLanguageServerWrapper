using System;
using SystemVerilogLanguageServer.Server;

namespace SystemVerilogLanguageServerWrapper;

/// <summary>
/// Maps <see cref="WrapperSettings"/> onto <see cref="LspServerOptions"/>.
///
/// <para>
/// <b>Why this is its own type.</b> The mapping is the whole "configure the
/// server without touching it" promise, and it has one rule that is easy to get
/// wrong: <b>an unset setting must leave the server's own default in place</b>.
/// Writing 0 for a missing number, or an empty string for a missing name, would
/// quietly change the server's behaviour - so the mapping is separated from the
/// executable and tested on its own.
/// </para>
/// </summary>
public static class WrapperServerOptions
{
    /// <summary>
    /// Builds the options, keeping the server's defaults for anything the
    /// settings do not mention.
    /// </summary>
    /// <param name="settings">The parsed settings (never null).</param>
    /// <param name="contribution">The host's menu rows, or null for none.</param>
    /// <param name="log">Receives the server's log lines (stderr by default).</param>
    public static LspServerOptions Build(
        WrapperSettings settings,
        IMenuContribution? contribution,
        Action<string>? log = null)
    {
        LspServerOptions options = new()
        {
            MenuContribution = contribution,
            // The wrapper's own forms. Registered unconditionally: they are this
            // binary's feature, not an example, and the factory answers null for
            // every name it does not own so the server's built-in forms are
            // untouched.
            FormFactory = WrapperFormContribution.CreateForm,
            // The wrapper's parser settings additions (annotation delimiters,
            // system task names). Null when the settings ask for nothing, so an
            // empty settings file leaves the server byte-identical.
            ConfigureProjectSettings = WrapperProjectSettingsContribution.Build(settings),
            Log = log,
        };
        if (settings?.Server == null) return options;

        // Only a positive value is applied: 0 / a negative number would mean
        // "parse nothing eagerly", which is never what a user intends.
        if (settings.Server.MaxEagerParseFiles is int eager && eager > 0)
        {
            options.MaxEagerParseFiles = eager;
        }

        // Null keeps the server's default (on). Only an explicit value is
        // applied, so an unset setting cannot silently disable the background
        // walk - the same rule the number above follows.
        if (settings.Server.BackgroundHierarchyWalk is bool walk)
        {
            options.BackgroundHierarchyWalk = walk;
        }

        if (!string.IsNullOrWhiteSpace(settings.Server.Name))
        {
            options.ServerName = settings.Server.Name!;
        }

        return options;
    }
}
