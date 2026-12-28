using System;
using System.Threading.Tasks;
using SystemVerilogLanguageServer.Server;

namespace SystemVerilogLanguageServerWrapper;

/// <summary>
/// The executable the VS Code extension spawns.
///
/// <para>
/// <b>What it adds.</b> It reads <c>wrapper.settings.yaml</c>, applies the
/// server tuning it finds, registers the menu / tool rows the user configured,
/// and then runs the language server's own LSP loop <b>in this process</b> (see
/// <see cref="LspServerHost"/>). The protocol on stdin/stdout is unchanged, so
/// the extension's transport, the webviews and the tree provider need no
/// knowledge of it.
/// </para>
///
/// <para>
/// <b>Why in-process and not a proxy.</b> A row's availability is decided from
/// the parsed node (does this file have a parse result, is there an instance
/// path), and the <c>package.json</c> generator is a delicate text splice that
/// already lives in the server. A proxy would have to infer availability from
/// wire JSON and duplicate the splice - and a duplicate that drifts makes a
/// wrapper's rows silently absent from the native menu.
/// </para>
///
/// <para>
/// <b>Every command line the server accepts still works</b> and is forwarded to
/// the same implementation, so <c>--selftest</c>, the manifest generators and
/// <c>--port</c> keep behaving exactly as before - only now they also see the
/// rows this wrapper contributes, which is what gets them into
/// <c>package.json</c>.
/// </para>
/// </summary>
internal static class Program
{
    private static async Task<int> Main(string[] args)
    {
        // --settings is consumed here and removed before forwarding, so the
        // server's own argument parsing is untouched.
        string? settingsPath = null;
        System.Collections.Generic.List<string> forwarded = new();
        for (int i = 0; i < args.Length; i++)
        {
            if (args[i] == "--settings" && i + 1 < args.Length)
            {
                settingsPath = args[i + 1];
                i++;
                continue;
            }
            if (args[i].StartsWith("--settings=", StringComparison.Ordinal))
            {
                settingsPath = args[i].Substring("--settings=".Length);
                continue;
            }
            forwarded.Add(args[i]);
        }

        WrapperSettings settings = WrapperSettingsLoader.Load(settingsPath, Log);
        WrapperMenuContribution contribution = new(settings, Log);
        contribution.RegisterRows();

        LspServerOptions options = WrapperServerOptions.Build(settings, contribution, Log);

        // ---- generator / diagnostic commands (no message loop) --------------
        if (forwarded.Count > 0 && forwarded[0] == "--write-sample-settings")
        {
            return WriteSampleSettings(forwarded.Count > 1 ? forwarded[1] : null);
        }

        if (forwarded.Count > 0 && forwarded[0] == "--selftest")
        {
            await LspServerSelfTest.RunAsync(options);
            return LspManifestTools.Success;
        }

        if (forwarded.Count > 0
            && (forwarded[0] == "--write-hierarchy-menu-manifest"
                || forwarded[0] == "--check-hierarchy-menu-manifest"))
        {
            // <b>Generated from THIS wrapper's definition.</b> The rows are
            // already registered above (RegisterRows), and that is the whole
            // point: the file is built from what this binary provides, so the
            // repository never has to carry a wrapper-specific id diff. The
            // committed package.json is generated with no settings file, i.e. by
            // the bare server's definition.
            return LspManifestTools.RunHierarchyMenuManifest(
                forwarded.Count > 1 ? forwarded[1] : null,
                write: forwarded[0] == "--write-hierarchy-menu-manifest",
                registerHostRows: contribution.RegisterRows);
        }

        if (forwarded.Count > 0 && forwarded[0] == "--hierarchy-menu-manifest")
        {
            return LspManifestTools.RunPrintHierarchyMenuManifest();
        }

        if (forwarded.Count > 0 && forwarded[0] == "--hierarchy-menu-command-ids")
        {
            // The extension registers a command per catalog row. Asking the
            // WRAPPER is what makes the wrapper's own rows work: the client used
            // to hold a hand-written id list, so a contributed row declared a
            // command nothing had registered ("command not found" on click).
            return LspManifestTools.RunPrintHierarchyMenuCommandIds();
        }

        if (forwarded.Count > 0 && forwarded[0] == "--wrapper-tool-commands")
        {
            // The extension asks which contributed tool ids map to which VS Code
            // commands. Keeping this out of the LSP stream means the settings
            // file stays the single source: the client never keeps a copy.
            WriteToolCommands(contribution);
            return LspManifestTools.Success;
        }

        // ---- transports ----------------------------------------------------
        int port = ParsePortArgument(forwarded);
        if (port > 0)
        {
            await LspServerHost.RunTcpServerAsync(port, options);
            return LspManifestTools.Success;
        }

        await LspServerHost.RunStdioAsync(options);
        return LspManifestTools.Success;
    }


    /// <summary>
    /// Writes the sample settings file, or prints it when no path is given.
    /// </summary>
    private static int WriteSampleSettings(string? path)
    {
        string sample = WrapperSettingsLoader.BuildSample();
        if (string.IsNullOrEmpty(path))
        {
            Console.Out.Write(sample);
            return LspManifestTools.Success;
        }

        try
        {
            string? directory = System.IO.Path.GetDirectoryName(System.IO.Path.GetFullPath(path));
            if (!string.IsNullOrEmpty(directory)) System.IO.Directory.CreateDirectory(directory);
            System.IO.File.WriteAllText(path, sample);
            Console.Out.WriteLine("[ok] wrote " + path);
            return LspManifestTools.Success;
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine("[ERROR] " + ex.Message);
            return LspManifestTools.Failure;
        }
    }

    /// <summary>
    /// Prints the contributed tool id → VS Code command map as JSON.
    /// </summary>
    private static void WriteToolCommands(WrapperMenuContribution contribution)
    {
        System.Collections.Generic.Dictionary<string, string> commands =
            new(contribution.ToolCommands());
        Console.Out.Write(System.Text.Json.JsonSerializer.Serialize(
            commands,
            new System.Text.Json.JsonSerializerOptions { WriteIndented = true }));
        Console.Out.Write('\n');
    }

    /// <summary>
    /// Reads <c>--port &lt;n&gt;</c> / <c>--port=&lt;n&gt;</c>.
    /// Returns 0 for stdio (the default, used by the packaged extension).
    /// </summary>
    private static int ParsePortArgument(System.Collections.Generic.List<string> args)
    {
        for (int i = 0; i < args.Count; i++)
        {
            if (args[i] == "--port" && i + 1 < args.Count
                && int.TryParse(args[i + 1], out int separated) && separated > 0)
            {
                return separated;
            }
            if (args[i].StartsWith("--port=", StringComparison.Ordinal)
                && int.TryParse(args[i].Substring("--port=".Length), out int inline) && inline > 0)
            {
                return inline;
            }
        }
        return 0;
    }

    /// <summary>
    /// One log line to stderr. The extension captures stderr into its output
    /// channel, so a settings problem is visible without a debugger.
    /// </summary>
    private static void Log(string line)
    {
        try
        {
            Console.Error.WriteLine("[wrapper] " + line);
        }
        catch (Exception)
        {
            // A closed stderr must not take the server down.
        }
    }
}
