using System;
using System.Collections.Generic;
using SystemVerilogCore.Data;
using SystemVerilogCore.Verilog;

namespace SystemVerilogLanguageServerWrapper;

/// <summary>
/// The wrapper's contribution to each project's parser settings.
///
/// <para>
/// <b>What it can do.</b> Two things the language server has no way to know: the
/// annotation delimiters this team uses, and the system tasks this simulator
/// adds on top of the standard catalogue. Both are project-wide, so they belong
/// in <see cref="VerilogProjectSettings"/> - which is the object the parser
/// actually reads.
/// </para>
///
/// <para>
/// <b>It can only ADD.</b> The hook is an action over the settings object, so the
/// standard tables are already populated when it runs; it cannot replace them by
/// omission. A settings file that mentions nothing therefore leaves the server's
/// behaviour exactly as it is - which is the contract that makes shipping the
/// wrapper safe (see <c>wrapper_architecture.md</c>).
/// </para>
/// </summary>
public static class WrapperProjectSettingsContribution
{
    /// <summary>
    /// Builds the hook for <paramref name="settings"/>, or null when the settings
    /// ask for nothing.
    /// </summary>
    /// <remarks>
    /// <b>Null rather than an empty action.</b> An empty action would still be a
    /// hook the server has to call, and the "no settings file behaves like the
    /// bare server" test compares the resulting tables - returning null keeps the
    /// no-settings path literally identical.
    /// </remarks>
    public static Action<VerilogProjectSettings, ProjectSettingsContext>? Build(
        WrapperSettings? settings)
    {
        if (settings == null) return null;

        WrapperProjectSettingsSection? section = settings.ProjectSettings;
        if (section == null) return null;

        string? keyValueDelimiter = section.Annotation?.KeyValueDelimiter;
        string? separator = section.Annotation?.Separator;
        List<string>? systemTasks = section.SystemTasks;

        bool configuresDelimiter = !string.IsNullOrEmpty(keyValueDelimiter);
        bool configuresSeparator = separator != null;
        bool addsTasks = systemTasks != null && systemTasks.Count > 0;

        if (!configuresDelimiter && !configuresSeparator && !addsTasks) return null;

        return (projectSettings, context) =>
        {
            if (configuresDelimiter)
            {
                projectSettings.AnnotationKeyValueDelimiter = keyValueDelimiter!;
            }
            if (configuresSeparator)
            {
                projectSettings.AnnotationSeparator = separator!;
            }
            if (!addsTasks) return;

            foreach (string name in systemTasks!)
            {
                if (string.IsNullOrWhiteSpace(name)) continue;

                // A null parser means "known, nothing extra to parse" - the same
                // meaning a catalogue entry has. Overwriting an existing entry is
                // deliberate: a wrapper that wants its own $display must be able
                // to say so (see LspServerOptions.ConfigureProjectSettings).
                projectSettings.SystemTaskParsers[name] = null;
            }
        };
    }
}
