using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using YamlDotNet.Core;
using YamlDotNet.Serialization;
using YamlDotNet.Serialization.NamingConventions;

namespace SystemVerilogLanguageServerWrapper;

/// <summary>
/// Finds and parses <c>wrapper.settings.yaml</c>.
///
/// <para>
/// <b>Search order</b> (first existing file wins):
/// </para>
/// <list type="number">
/// <item><c>--settings &lt;path&gt;</c> on the command line,</item>
/// <item>the <c>SVLSP_WRAPPER_SETTINGS</c> environment variable,</item>
/// <item>next to the wrapper executable (a per-checkout override),</item>
/// <item>
/// the per-user configuration directory
/// (<c>%APPDATA%\RtlEditor2\wrapper.settings.yaml</c> on Windows,
/// <c>~/.config/RtlEditor2/wrapper.settings.yaml</c> elsewhere).
/// </item>
/// </list>
///
/// <para>
/// <b>Why the user directory is in the list.</b> The bundled server folder
/// (<c>&lt;extension&gt;/server/</c>) is a publish output: <c>update-server</c>
/// empties it before every rebuild, so a settings file placed there is deleted
/// on the next update. A file in the user's configuration directory survives
/// updates, which is what makes it usable for a real preference rather than a
/// per-session experiment.
/// </para>
///
/// <para>
/// <b>A broken file never stops the server.</b> Every failure (unreadable file,
/// malformed YAML, unknown keys) leaves the defaults in place and reports one
/// line; the language server must start even if the settings are wrong.
/// </para>
/// </summary>
public static class WrapperSettingsLoader
{
    /// <summary>
    /// Loads the settings, falling back to defaults when nothing is found.
    /// </summary>
    /// <param name="explicitPath">A path from <c>--settings</c>, or null.</param>
    /// <param name="log">Receives one line per notable event (found / skipped / broken).</param>
    public static WrapperSettings Load(string? explicitPath, Action<string>? log = null)
    {
        string? path = ResolvePath(explicitPath, log);
        if (path == null)
        {
            log?.Invoke("no " + WrapperSettings.FileName + " found; using the server's defaults");
            return new WrapperSettings();
        }

        try
        {
            string text = File.ReadAllText(path);
            WrapperSettings settings = Parse(text);
            settings.SourcePath = path;
            log?.Invoke("settings: " + path);
            return settings;
        }
        catch (Exception ex)
        {
            // Defaults, not an exception: a typo in the settings file must not
            // be the reason the language server fails to start (the client would
            // show an empty hierarchy with no explanation).
            log?.Invoke("could not read " + path + ": " + ex.Message + " (using defaults)");
            return new WrapperSettings();
        }
    }

    /// <summary>
    /// Parses the YAML body. Throws on malformed YAML; the caller decides
    /// whether that means "use the defaults".
    /// </summary>
    /// <remarks>
    /// <c>IgnoreUnmatchedProperties</c> is deliberate, exactly as in
    /// <c>.setup.yaml</c>: a settings file written by a newer wrapper must not
    /// be rejected by an older one.
    /// </remarks>
    public static WrapperSettings Parse(string yamlText)
    {
        if (string.IsNullOrWhiteSpace(yamlText)) return new WrapperSettings();

        IDeserializer deserializer = new DeserializerBuilder()
            .WithNamingConvention(CamelCaseNamingConvention.Instance)
            .IgnoreUnmatchedProperties()
            .Build();

        WrapperSettings? parsed = deserializer.Deserialize<WrapperSettings>(yamlText);
        return parsed ?? new WrapperSettings();
    }

    /// <summary>
    /// The file that will be used, or null when none exists.
    /// </summary>
    public static string? ResolvePath(string? explicitPath, Action<string>? log = null)
    {
        if (!string.IsNullOrEmpty(explicitPath))
        {
            // An explicit path is honoured even when the file is missing: the
            // user asked for that file, so saying "not found" is better than
            // silently falling back to another one.
            if (File.Exists(explicitPath)) return explicitPath;
            log?.Invoke("--settings points at a missing file: " + explicitPath);
            return null;
        }

        string? fromEnvironment = Environment.GetEnvironmentVariable(WrapperSettings.EnvironmentVariable);
        if (!string.IsNullOrEmpty(fromEnvironment))
        {
            if (File.Exists(fromEnvironment)) return fromEnvironment;
            log?.Invoke(WrapperSettings.EnvironmentVariable + " points at a missing file: " + fromEnvironment);
        }

        foreach (string candidate in CandidatePaths())
        {
            if (File.Exists(candidate)) return candidate;
        }
        return null;
    }

    /// <summary>
    /// The implicit locations, in the order they are tried.
    /// </summary>
    public static IEnumerable<string> CandidatePaths()
    {
        // next to the executable (a per-checkout override; note that this is the
        // folder update-server empties, so it is meant for development)
        string? baseDirectory = AppContext.BaseDirectory;
        if (!string.IsNullOrEmpty(baseDirectory))
        {
            yield return Path.Combine(baseDirectory, WrapperSettings.FileName);
        }

        // per-user configuration (survives extension updates)
        string? userDirectory = UserConfigurationDirectory();
        if (!string.IsNullOrEmpty(userDirectory))
        {
            yield return Path.Combine(userDirectory, WrapperSettings.FileName);
        }
    }

    /// <summary>
    /// <c>%APPDATA%\RtlEditor2</c> on Windows, <c>$XDG_CONFIG_HOME/RtlEditor2</c>
    /// or <c>~/.config/RtlEditor2</c> elsewhere. Null when it cannot be
    /// determined (then only the executable-adjacent file is tried).
    /// </summary>
    public static string? UserConfigurationDirectory()
    {
        const string applicationFolder = "RtlEditor2";

        if (OperatingSystem.IsWindows())
        {
            string? appData = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
            return string.IsNullOrEmpty(appData)
                ? null
                : Path.Combine(appData, applicationFolder);
        }

        string? xdg = Environment.GetEnvironmentVariable("XDG_CONFIG_HOME");
        if (!string.IsNullOrEmpty(xdg)) return Path.Combine(xdg, applicationFolder);

        string? home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        return string.IsNullOrEmpty(home)
            ? null
            : Path.Combine(home, ".config", applicationFolder);
    }

    /// <summary>
    /// A commented settings file to start from. Written by
    /// <c>--write-sample-settings</c> so a user does not have to read this
    /// assembly to discover the shape.
    /// </summary>
    public static string BuildSample()
    {
        StringBuilder sb = new StringBuilder();
        sb.Append("# SystemVerilogLanguageServerWrapper settings\n");
        sb.Append("#\n");
        sb.Append("# Copy this file to one of these places (the first one found is used):\n");
        sb.Append("#   --settings <path>\n");
        sb.Append("#   $" + WrapperSettings.EnvironmentVariable + " <path>\n");
        sb.Append("#   <folder of SystemVerilogLanguageServerWrapper.exe>/" + WrapperSettings.FileName + "\n");
        sb.Append("#   ").Append(UserConfigurationDirectory() ?? "%APPDATA%/RtlEditor2").Append(Path.DirectorySeparatorChar).Append(WrapperSettings.FileName).Append('\n');
        sb.Append("#\n");
        sb.Append("# Every value is optional: an empty file behaves exactly like no file.\n");
        sb.Append('\n');
        sb.Append("server:\n");
        sb.Append("  # Workspace files parsed eagerly at initialize. The default is 200;\n");
        sb.Append("  # more makes the first RTL Hierarchy render complete but delays startup.\n");
        sb.Append("  #maxEagerParseFiles: 400\n");
        sb.Append("  # Fill in the levels BELOW a clicked node in the background (default true).\n");
        sb.Append("  # The clicked level always comes back with the click; this only controls\n");
        sb.Append("  # the speculative work that makes the NEXT click free.\n");
        sb.Append("  #backgroundHierarchyWalk: true\n");
        sb.Append("  #name: SystemVerilogLanguageServer (RtlEditor2)\n");
        sb.Append('\n');
        sb.Append("menu:\n");
        sb.Append("  entries:\n");
        sb.Append("    # A row in the RTL Hierarchy node menu. It reaches the native\n");
        sb.Append("    # right-click menu only after `npm run generate-menu` rewrites\n");
        sb.Append("    # package.json (VS Code reads contributes once at load time).\n");
        sb.Append("    #- id: exampleShowFiles\n");
        sb.Append("    #  label: Show Compile Files\n");
        sb.Append("    #  detail: list the files the simulator would compile\n");
        sb.Append("    #  parent: simulation\n");
        sb.Append("    #  targets: [file, instance]\n");
        sb.Append("    #  hosts: both\n");
        sb.Append("    #  action: showText\n");
        sb.Append("    #  group: 30\n");
        sb.Append("    #  icon: \"$(list-unordered)\"\n");
        sb.Append('\n');
        sb.Append("tools:\n");
        sb.Append("  entries:\n");
        sb.Append("    # A row in the Shift+Space tool menu.\n");
        sb.Append("    #- id: exampleTool\n");
        sb.Append("    #  label: Example Tool\n");
        sb.Append("    #  detail: does something at the caret\n");
        sb.Append("    #  hosts: vscode\n");
        sb.Append("    #  command: systemverilogLsp.snippet.autoFormat\n");
        sb.Append('\n');
        sb.Append("snippets:\n");
        sb.Append("  entries:\n");
        sb.Append("    # A snippet whose text you write here. It appears in the tool\n");
        sb.Append("    # menu (Shift+Space) and is inserted through rtl/snippet.\n");
        sb.Append("    # The template is VS Code snippet syntax: ${1:name} is a tab\n");
        sb.Append("    # stop, ${1} a blank one, ${1|a,b|} a choice. The same text is\n");
        sb.Append("    # rendered for the desktop editor, so both insert the same\n");
        sb.Append("    # content.\n");
        sb.Append("    # A snippet that has to COMPUTE its text (walk the parse tree)\n");
        sb.Append("    # is added in C# instead - see WrapperExampleContribution.\n");
        sb.Append("    #- id: exampleSnippet\n");
        sb.Append("    #  label: Example Snippet\n");
        sb.Append("    #  detail: inserts a small block\n");
        sb.Append("    #  hosts: both\n");
        sb.Append("    #  template: |\n");
        sb.Append("    #    // TODO: ${1:describe}\n");
        sb.Append("    #    assign ${2:signal} = ${3:expression};\n");
        sb.Append('\n');
        sb.Append("projectSettings:\n");
        sb.Append("  # What the wrapper adds to EVERY project's parser settings. The\n");
        sb.Append("  # server's own defaults are already in place when this runs, so\n");
        sb.Append("  # leaving it out (or empty) changes nothing.\n");
        sb.Append("  annotation:\n");
        sb.Append("    # Separator between an annotation key and its value\n");
        sb.Append("    # (@sync:CLK_I). Omit to keep \":\".\n");
        sb.Append("    #keyValueDelimiter: \"=\"\n");
        sb.Append("    # Separator between annotation entries (@sync:a,b).\n");
        sb.Append("    #separator: \";\"\n");
        sb.Append("  # System tasks this simulator adds on top of the standard\n");
        sb.Append("  # catalogue. A name here is accepted with no extra parsing; a task\n");
        sb.Append("  # that needs real parsing is added in C#\n");
        sb.Append("  # (see WrapperProjectSettingsContribution).\n");
        sb.Append("  systemTasks: []\n");
        sb.Append("    # - \"$my_task\"\n");
        sb.Append('\n');
        sb.Append("examples:\n");
        sb.Append("  # Registers the worked example from WrapperExampleContribution:\n");
        sb.Append("  # one hierarchy menu row (a module summary computed from the\n");
        sb.Append("  # parse tree) and one snippet (a port list). It shows how to add\n");
        sb.Append("  # behaviour that a settings file cannot describe. Off by default,\n");
        sb.Append("  # because an otherwise empty settings file must behave exactly\n");
        sb.Append("  # like the bare server.\n");
        sb.Append("  #enabled: true\n");
        return sb.ToString();
    }
}
